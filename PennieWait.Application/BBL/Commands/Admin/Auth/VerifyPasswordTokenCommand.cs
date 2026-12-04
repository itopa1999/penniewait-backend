using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Security.Cryptography;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using PennieWait.Application.Interfaces.Identity;
using PennieWait.Application.Interfaces.Persistence;
using PennieWait.Domain.Entities;
using PennieWait.Shared.Constants;
using PennieWait.Shared.Logging;
using PennieWait.Shared.Common.Results;
using PennieWait.Shared.Common;
using PennieWait.Application.Interfaces.Security;
using static PennieWait.Application.Helpers.ExtensionHelpers;

namespace PennieWait.Application.BBL.Commands.Authentication;

public sealed class AdminVerifyPasswordTokenCommand
{
    public class Command : IRequest<BaseResult<VerifyPasswordTokenResponseDto>>
    {
        [Required, MaxLength(100)]
        public string UserPublicId { get; init; } = string.Empty;

        [Required, RegularExpression(@"^\d{6}$", ErrorMessage = "Verification code must be exactly 6 digits.")]
        public string Token { get; init; } = string.Empty;
    }

    public class VerifyPasswordTokenResponseDto
    {
        public string UserPublicId { get; set; } = string.Empty;
        public bool IsVerified { get; set; }
        public string ResetToken { get; set; } = string.Empty;
        public DateTimeOffset ResetTokenExpiresAt { get; set; }
    }

    public class Handler : IRequestHandler<Command, BaseResult<VerifyPasswordTokenResponseDto>>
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

        public async Task<BaseResult<VerifyPasswordTokenResponseDto>> Handle(
            Command request,
            CancellationToken cancellationToken)
        {
            using var op = OperationLogger.Start(
                _logger,
                "VerifyPasswordToken",
                ("UserPublicId", request.UserPublicId));

            if (string.IsNullOrWhiteSpace(request.UserPublicId))
            {
                op.Warning("UserPublicId is required.");
                return new BaseResult<VerifyPasswordTokenResponseDto>(
                    HttpStatusCode.BadRequest,
                    "UserPublicId is required.");
            }

            if (string.IsNullOrWhiteSpace(request.Token))
            {
                op.Warning("Token is required.");
                return new BaseResult<VerifyPasswordTokenResponseDto>(
                    HttpStatusCode.BadRequest,
                    "Token is required.");
            }

            if (request.Token.Length != 6)
            {
                op.Warning($"Invalid token length: {request.Token.Length}.");
                return new BaseResult<VerifyPasswordTokenResponseDto>(
                    HttpStatusCode.BadRequest,
                    "Token must be exactly 6 characters.");
            }

            var user = await _unitOfWork.Query<User>()
                .AsNoTracking()
                .Where(x => x.PublicId == request.UserPublicId)
                .Select(x => new { x.UserId, x.PublicId })
                .FirstOrDefaultAsync(cancellationToken);

            if (user is null)
            {
                op.Warning($"User not found: {request.UserPublicId}");
                return new BaseResult<VerifyPasswordTokenResponseDto>(
                    HttpStatusCode.Unauthorized,
                    "User not found.");
            }

            var roles = await _identityService.GetRolesAsync(user.UserId, cancellationToken);

            if (!AdminAuthorization.HasAdminRole(roles))
            {
                op.Warning($"User {user.PublicId} denied admin login. Missing admin role.");
                return new BaseResult<VerifyPasswordTokenResponseDto>(
                    HttpStatusCode.Forbidden,
                    "Access denied. You do not have administrator privileges.");
            }

            var otpVerification = await _unitOfWork.Query<OtpVerification>()
                .Where(x => x.UserPublicId == user.PublicId
                            && x.Purpose == OtpPurpose.PasswordReset.ToString()
                            && !x.IsUsed)
                .OrderByDescending(x => x.CreatedAt)
                .FirstOrDefaultAsync(cancellationToken);

            if (otpVerification is null)
            {
                op.Warning($"No valid OTP found for user {request.UserPublicId}.");
                return new BaseResult<VerifyPasswordTokenResponseDto>(
                    HttpStatusCode.BadRequest,
                    "Invalid OTP. Please request a new one.");
            }

            var hashedToken = _otpService.Hash(request.Token, SecuritySaltPurpose.OTPVerification.ToString());

            if (!string.Equals(otpVerification.OtpCode, hashedToken, StringComparison.OrdinalIgnoreCase))
            {
                op.Warning($"Invalid OTP code for user {request.UserPublicId}.");
                return new BaseResult<VerifyPasswordTokenResponseDto>(
                    HttpStatusCode.BadRequest,
                    "Invalid OTP code.");
            }

            var now = DateTimeOffset.UtcNow;
            if (otpVerification.ExpiresAt <= now)
            {
                op.Warning($"OTP expired for user {request.UserPublicId}.");
                return new BaseResult<VerifyPasswordTokenResponseDto>(
                    HttpStatusCode.BadRequest,
                    "OTP has expired. Please request a new one.");
            }

            var resetToken = CreateResetToken();
            var resetTokenExpiresAt = now.AddMinutes(10);

            await using var tx = await _unitOfWork.BeginAtomicAsync(cancellationToken);

            var consumedOtpCount = await _unitOfWork.Query<OtpVerification>()
                .Where(x => x.Id == otpVerification.Id && !x.IsUsed && x.ExpiresAt > now)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(x => x.IsUsed, true)
                    .SetProperty(x => x.UsedAt, now),
                    cancellationToken);

            if (consumedOtpCount != 1)
            {
                op.Warning($"OTP was already consumed for user {request.UserPublicId}.");
                return new BaseResult<VerifyPasswordTokenResponseDto>(
                    HttpStatusCode.BadRequest,
                    "Invalid OTP. Please request a new one.");
            }

            await _unitOfWork.AddAsync(new OtpVerification
            {
                UserPublicId = user.PublicId,
                OtpCode = _otpService.Hash(
                    resetToken,
                    OtpPurpose.PasswordResetAuthorization),
                Purpose = OtpPurpose.PasswordResetAuthorization,
                ExpiresAt = resetTokenExpiresAt,
                IsUsed = false,
            }, cancellationToken);

            await _unitOfWork.SaveChangesAsync(cancellationToken);
            await tx.CommitAsync(cancellationToken);

            op.Success($"Password reset OTP verified for user {request.UserPublicId}.");

            return new BaseResult<VerifyPasswordTokenResponseDto>(
                HttpStatusCode.OK,
                "OTP verified successfully. You can now reset your password.",
                new VerifyPasswordTokenResponseDto
                {
                    UserPublicId = user.PublicId,
                    IsVerified = true,
                    ResetToken = resetToken,
                    ResetTokenExpiresAt = resetTokenExpiresAt,
                });
        }

        private static string CreateResetToken()
        {
            return Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
                .TrimEnd('=')
                .Replace('+', '-')
                .Replace('/', '_');
        }
    }
}