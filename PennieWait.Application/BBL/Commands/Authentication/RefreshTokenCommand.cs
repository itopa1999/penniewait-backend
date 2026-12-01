using System.ComponentModel.DataAnnotations;
using System.Net;
using MediatR;
using Microsoft.Extensions.Logging;
using PennieWait.Application.Interfaces.Identity;
using PennieWait.Application.Interfaces.Persistence;
using PennieWait.Application.Interfaces.Security;
using PennieWait.Shared.Constants;
using PennieWait.Shared.Logging;
using PennieWait.Shared.Common.Results;
using PennieWait.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using PennieWait.Application.Extensions;
namespace PennieWait.Application.BBL.Commands.Authentication;

public sealed class RefreshTokenCommand
{
    public class Command : IRequest<BaseResult<RefreshTokenResponseDto>>
    {
        [MaxLength(4096)]
        public string RefreshToken { get; set; } = string.Empty;

    }

    public class RefreshTokenResponseDto
    {
        public string UserPublicId { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string Phone { get; set; } = string.Empty;
        public string FullName { get; set; } = string.Empty;
        public string? ProfilePicture { get; set; } = string.Empty;
        public decimal Balance { get; set; }
        public string? AccessToken { get; set; }
        public string? RefreshToken { get; set; }
        public string Platform { get; set; } = Platforms.Mobile;
        public DateTimeOffset? AccessTokenExpiresAt { get; set; }
    }

    public class Handler : IRequestHandler<Command, BaseResult<RefreshTokenResponseDto>>
    {
        private readonly IIdentityService _identityService;
        private readonly IUnitOfWork _unitOfWork;
        private readonly IJwtTokenGenerator _jwtTokenGenerator;
        private readonly IRefreshTokenService _refreshTokenService;
        private readonly ILogger<Handler> _logger;

        public Handler(
            IIdentityService identityService,
            IUnitOfWork unitOfWork,
            IJwtTokenGenerator jwtTokenGenerator,
            IRefreshTokenService refreshTokenService,
            ILogger<Handler> logger)
        {
            _identityService = identityService;
            _unitOfWork = unitOfWork;
            _jwtTokenGenerator = jwtTokenGenerator;
            _refreshTokenService = refreshTokenService;
            _logger = logger;
        }

        public async Task<BaseResult<RefreshTokenResponseDto>> Handle(
            Command request,
            CancellationToken cancellationToken)
        {
            using var op = OperationLogger.Start(
                _logger,
                "RefreshToken",
                ("TokenPrefix", RedactToken(request.RefreshToken)));

            var refreshToken = await _refreshTokenService.ValidateAsync(
                request.RefreshToken,
                cancellationToken);

            if (refreshToken is null)
            {
                op.Warning("Invalid refresh token provided.");
                return new BaseResult<RefreshTokenResponseDto>(
                    HttpStatusCode.Unauthorized,
                    "Invalid refresh token.");
            }

            if (refreshToken.IsExpired)
            {
                op.Warning($"Refresh token expired for user {refreshToken.UserPublicId}.");
                return new BaseResult<RefreshTokenResponseDto>(
                    HttpStatusCode.Unauthorized,
                    "Refresh token has expired.");
            }

            if (refreshToken.IsRevoked)
            {
                op.Warning($"Refresh token already revoked for user {refreshToken.UserPublicId}.");
                return new BaseResult<RefreshTokenResponseDto>(
                    HttpStatusCode.Unauthorized,
                    "Refresh token has been revoked.");
            }

            var user = await _unitOfWork.Query<User>()
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.PublicId == refreshToken.UserPublicId, cancellationToken);

            if (user is null)
            {
                op.Warning(
                    $"User not found for refresh token: {refreshToken.UserPublicId}.");
                return new BaseResult<RefreshTokenResponseDto>(
                    HttpStatusCode.Unauthorized,
                    "Session is no longer valid.");
            }

            var permissions = user.GetUserPermissions();
            if (!permissions.CanLogin)
            {
                op.Warning(
                    $"Refresh blocked for user {user.PublicId}. " +
                    $"Status: {permissions.StatusLabel}.");
                return new BaseResult<RefreshTokenResponseDto>(
                    HttpStatusCode.Forbidden,
                    permissions.StatusDescription);
            }

            if (await _identityService.IsLockedOutAsync(user.UserId, cancellationToken))
            {
                op.Warning($"Refresh blocked for locked user {user.PublicId}.");
                return new BaseResult<RefreshTokenResponseDto>(
                    HttpStatusCode.Locked,
                    "Account is temporarily locked.");
            }

            var roles = await _identityService.GetRolesAsync(user.UserId, cancellationToken);

            var accessToken = _jwtTokenGenerator.GenerateToken(
                user.Id,
                user.PublicId,
                user.FirstName,
                user.OtherNames,
                user.LastName,
                user.Email,
                user.PhoneNumber,
                user.Balance.ToDecimal(),
                user.FullName,
                roles);

            var (newToken, newRefreshTokenEntity) =
                await _refreshTokenService.CreateAsync(
                    user.PublicId,
                    cancellationToken);

            var now = DateTimeOffset.UtcNow;
            await using var tx = await _unitOfWork.BeginAtomicAsync(cancellationToken);

            var revokedTokenCount = await _unitOfWork.Query<RefreshToken>()
                .Where(x => x.Id == refreshToken.Id
                            && x.RevokedAt == null
                            && x.ExpiresAt > now)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(x => x.RevokedAt, now)
                    .SetProperty(x => x.RevocationReason, "Token refreshed")
                    .SetProperty(x => x.ReplacedByTokenHash, newRefreshTokenEntity.TokenHash),
                    cancellationToken);

            if (revokedTokenCount != 1)
            {
                op.Warning($"Concurrent or replayed refresh token use for user {user.PublicId}.");
                return new BaseResult<RefreshTokenResponseDto>(
                    HttpStatusCode.Unauthorized,
                    "Refresh token is no longer valid.");
            }

            await _unitOfWork.AddAsync(newRefreshTokenEntity, cancellationToken);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            await tx.CommitAsync(cancellationToken);

            op.Success($"Token refreshed for user {refreshToken.UserPublicId}.");

            return new BaseResult<RefreshTokenResponseDto>(
                HttpStatusCode.OK,
                "Token refreshed successfully.",
                new RefreshTokenResponseDto
                {
                    UserPublicId = user.PublicId,
                    Email = user.Email ?? string.Empty,
                    Phone = user.PhoneNumber ?? string.Empty,
                    FullName = user.FullName,
                    ProfilePicture = user.ProfilePicture,
                    Balance = user.Balance.ToDecimal(),
                    AccessToken = accessToken,
                    RefreshToken = newToken,
                    AccessTokenExpiresAt = DateTimeOffset.UtcNow.AddMinutes(
                        _jwtTokenGenerator.AccessTokenExpiryMinutes),
                });
        }

        private static string RedactToken(string token)
        {
            if (string.IsNullOrEmpty(token))
            {
                return "(empty)";
            }

            return token.Length <= 8
                ? "(short)"
                : token[..8] + "…";
        }
    }
}