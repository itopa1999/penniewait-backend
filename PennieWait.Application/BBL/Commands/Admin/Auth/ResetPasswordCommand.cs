using System.ComponentModel.DataAnnotations;
using System.Net;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using PennieWait.Application.Interfaces.Identity;
using PennieWait.Application.Interfaces.Persistence;
using PennieWait.Application.Interfaces.Security;
using PennieWait.Domain.Entities;
using PennieWait.Shared.Common;
using PennieWait.Shared.Constants;
using PennieWait.Shared.Logging;
using PennieWait.Shared.Common.Results;
using static PennieWait.Application.Helpers.ExtensionHelpers;

namespace PennieWait.Application.BBL.Commands.Authentication;

public sealed class AdminResetPasswordCommand
{
    public class Command : IRequest<BaseResult>
    {
        [Required, MaxLength(100)]
        public string UserPublicId { get; init; } = string.Empty;

        [Required, MinLength(8, ErrorMessage = "Password must be at least 8 characters."), MaxLength(256)]
        public string NewPassword { get; init; } = string.Empty;

        [Required, MaxLength(128)]
        public string ResetToken { get; init; } = string.Empty;
    }

    public class Handler : IRequestHandler<Command, BaseResult>
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly IIdentityService _identityService;
        private readonly IOtpService _otpService;
        private readonly ILogger<Handler> _logger;

        public Handler(
            IUnitOfWork unitOfWork,
            IIdentityService identityService,
            IOtpService otpService,
            ILogger<Handler> logger)
        {
            _unitOfWork = unitOfWork;
            _identityService = identityService;
            _otpService = otpService;
            _logger = logger;
        }

        public async Task<BaseResult> Handle(
            Command request,
            CancellationToken cancellationToken)
        {
            using var op = OperationLogger.Start(
                _logger,
                "ResetPassword",
                ("UserPublicId", request.UserPublicId));

            if (string.IsNullOrWhiteSpace(request.UserPublicId))
            {
                op.Warning("UserPublicId is required.");
                return new BaseResult(
                    HttpStatusCode.BadRequest,
                    "UserPublicId is required.");
            }

            if (string.IsNullOrWhiteSpace(request.NewPassword))
            {
                op.Warning("New password is required.");
                return new BaseResult(
                    HttpStatusCode.BadRequest,
                    "New password is required.");
            }

            if (string.IsNullOrWhiteSpace(request.ResetToken))
            {
                return new BaseResult(
                    HttpStatusCode.Unauthorized,
                    "A valid password-reset token is required.");
            }

            if (request.NewPassword.Length < 8)
            {
                op.Warning("Password is shorter than 8 characters.");
                return new BaseResult(
                    HttpStatusCode.BadRequest,
                    "Password must be at least 8 characters.");
            }

            var user = await _unitOfWork.Query<User>()
                .AsNoTracking()
                .Where(x => x.PublicId == request.UserPublicId)
                .Select(x => new { x.UserId, x.PublicId })
                .FirstOrDefaultAsync(cancellationToken);

            if (user is null)
            {
                op.Warning($"User not found: {request.UserPublicId}");
                return new BaseResult(
                    HttpStatusCode.Unauthorized,
                    "User not found.");
            }

            var roles = await _identityService.GetRolesAsync(user.UserId, cancellationToken);

            if (!AdminAuthorization.HasAdminRole(roles))
            {
                op.Warning($"User {user.PublicId} denied admin login. Missing admin role.");
                return new BaseResult(
                    HttpStatusCode.Forbidden,
                    "Access denied. You do not have administrator privileges.");
            }

            var now = DateTimeOffset.UtcNow;
            var resetTokenHash = _otpService.Hash(
                request.ResetToken,
                OtpPurpose.PasswordResetAuthorization);

            var resetAuthorization = await _unitOfWork.Query<OtpVerification>()
                .AsNoTracking()
                .Where(x => x.UserPublicId == user.PublicId
                            && x.Purpose == OtpPurpose.PasswordResetAuthorization
                            && x.OtpCode == resetTokenHash
                            && !x.IsUsed
                            && x.ExpiresAt > now)
                .Select(x => new { x.Id })
                .FirstOrDefaultAsync(cancellationToken);

            if (resetAuthorization is null)
            {
                op.Warning($"Invalid or expired reset token for user {request.UserPublicId}.");
                return new BaseResult(
                    HttpStatusCode.Unauthorized,
                    "A valid password-reset token is required.");
            }

            await using var tx = await _unitOfWork.BeginAtomicAsync(cancellationToken);

            var consumedChallengeCount = await _unitOfWork.Query<OtpVerification>()
                .Where(x => x.Id == resetAuthorization.Id
                            && !x.IsUsed
                            && x.ExpiresAt > now)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(x => x.IsUsed, true)
                    .SetProperty(x => x.UsedAt, now),
                    cancellationToken);

            if (consumedChallengeCount != 1)
            {
                return new BaseResult(
                    HttpStatusCode.Unauthorized,
                    "A valid password-reset token is required.");
            }

            var (success, errorMessage) = await _identityService.ResetPasswordAsync(
                user.UserId,
                request.NewPassword,
                cancellationToken);

            if (!success)
            {
                op.Warning($"Password reset failed for user {request.UserPublicId}: {errorMessage}");
                return new BaseResult(HttpStatusCode.BadRequest, errorMessage);
            }

            await _unitOfWork.Query<OtpVerification>()
                .Where(x => x.UserPublicId == user.PublicId
                            && x.Purpose == OtpPurpose.PasswordResetAuthorization
                            && !x.IsUsed)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(x => x.IsUsed, true)
                    .SetProperty(x => x.UsedAt, now),
                    cancellationToken);

            await _unitOfWork.Query<RefreshToken>()
                .Where(rt => rt.UserPublicId == user.PublicId && rt.RevokedAt == null)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(rt => rt.RevokedAt, now)
                    .SetProperty(rt => rt.RevocationReason, "Password reset"),
                    cancellationToken);

            await _unitOfWork.SaveChangesAsync(cancellationToken);
            await tx.CommitAsync(cancellationToken);

            op.Success(
                $"Password reset for user {request.UserPublicId}. " +
                "Revoked all active refresh tokens.");

            return new BaseResult(
                HttpStatusCode.OK,
                "Password reset successfully.");
        }
    }
}