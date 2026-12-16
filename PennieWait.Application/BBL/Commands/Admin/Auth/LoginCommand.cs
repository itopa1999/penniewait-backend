
using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Text.Json.Serialization;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using PennieWait.Application.Interfaces.Identity;
using PennieWait.Application.Interfaces.Persistence;
using PennieWait.Application.Interfaces.Security;
using PennieWait.Application.Interfaces.Notification;
using PennieWait.Application.Extensions;
using PennieWait.Domain.Entities;
using PennieWait.Domain.Enums;
using PennieWait.Shared.Common;
using PennieWait.Shared.Common.Results;
using PennieWait.Shared.Constants;
using PennieWait.Shared.Logging;
using static PennieWait.Application.Helpers.ExtensionHelpers;

namespace PennieWait.Application.BBL.Commands.Admin.Auth;

public sealed class AdminLoginCommand
{
    public sealed class Command : IRequest<BaseResult<LoginResponseDto>>
    {
        [Required, MaxLength(254)]
        [JsonPropertyName("emailOrPhone")]
        public string Identifier { get; init; } = string.Empty;

        [Required, MinLength(8), MaxLength(256)]
        public string Password { get; init; } = string.Empty;
    }

    public sealed class LoginResponseDto
    {
        public string UserPublicId { get; set; } = string.Empty;
        public string FullName { get; set; } = string.Empty;
        public string? AccessToken { get; set; }
        public string? RefreshToken { get; set; }
        public DateTimeOffset? AccessTokenExpiresAt { get; set; }
        public bool RequiresTwoFactor { get; set; }
        public MethodType? TwoFactorMethod { get; set; }
        public string? ChallengeKey { get; set; }
    }

    public sealed class Handler : IRequestHandler<Command, BaseResult<LoginResponseDto>>
    {
        private readonly IIdentityService _identityService;
        private readonly IUnitOfWork _unitOfWork;
        private readonly IJwtTokenGenerator _jwtTokenGenerator;
        private readonly IRefreshTokenService _refreshTokenService;
        private readonly IOtpService _otpService;
        private readonly INotificationQueue _notificationQueue;
        private readonly SensitiveIdentifierHasher _hasher;
        private readonly ILogger<Handler> _logger;

        public Handler(
            IIdentityService identityService,
            IUnitOfWork unitOfWork,
            IJwtTokenGenerator jwtTokenGenerator,
            IRefreshTokenService refreshTokenService,
            IOtpService otpService,
            INotificationQueue notificationQueue,
            SensitiveIdentifierHasher hasher,
            ILogger<Handler> logger)
        {
            _identityService = identityService;
            _unitOfWork = unitOfWork;
            _jwtTokenGenerator = jwtTokenGenerator;
            _refreshTokenService = refreshTokenService;
            _otpService = otpService;
            _notificationQueue = notificationQueue;
            _hasher = hasher;
            _logger = logger;
        }

        public async Task<BaseResult<LoginResponseDto>> Handle(
            Command request,
            CancellationToken cancellationToken)
        {
            using var op = OperationLogger.Start(
                _logger,
                "AdminLogin",
                ("Identifier", request.Identifier));

            var normalizedEmail = request.Identifier.Trim().ToLowerInvariant();
            var normalizedPhoneNumber = Normalize(request.Identifier);

            var user = await _unitOfWork.Query<User>()
                .Where(x =>
                    x.Email == normalizedEmail ||
                    x.PhoneNumber == normalizedPhoneNumber)
                .FirstOrDefaultAsync(cancellationToken);

            if (user is null)
            {
                op.Warning("User not found.");

                return new BaseResult<LoginResponseDto>(
                    HttpStatusCode.Unauthorized,
                    "Invalid email or password.");
            }

            var permissions = user.GetUserPermissions();

            if (!permissions.CanLogin)
            {
                op.Warning(
                    $"Admin login blocked for user {user.PublicId}. " +
                    $"Status: {permissions.StatusLabel}.");

                return new BaseResult<LoginResponseDto>(
                    HttpStatusCode.Forbidden,
                    permissions.StatusDescription);
            }

            if (!user.EmailConfirmed || !user.PhoneNumberConfirmed)
            {
                op.Warning($"Account not verified for user {user.PublicId}.");

                return new BaseResult<LoginResponseDto>(
                    HttpStatusCode.BadRequest,
                    "Please verify your account before logging in.");
            }

            if (await _identityService.IsLockedOutAsync(
                    user.UserId,
                    cancellationToken))
            {
                var lockoutEnd = await _identityService.GetLockoutEndAsync(
                    user.UserId,
                    cancellationToken);

                var timeText = lockoutEnd.HasValue
                    ? $"Try again in {Math.Ceiling((lockoutEnd.Value - DateTimeOffset.UtcNow).TotalMinutes)} minute(s)."
                    : "Please try again later.";

                op.Warning($"Account locked for user {user.PublicId}.");

                return new BaseResult<LoginResponseDto>(
                    HttpStatusCode.Locked,
                    $"Too many failed login attempts. {timeText}");
            }

            var passwordIsValid = await _identityService.CheckPasswordAsync(
                user.UserId,
                request.Password,
                cancellationToken);

            if (!passwordIsValid)
            {
                await _identityService.RecordFailedAccessAsync(
                    user.UserId,
                    cancellationToken);

                op.Warning($"Invalid password for user {user.PublicId}.");

                return new BaseResult<LoginResponseDto>(
                    HttpStatusCode.BadRequest,
                    "Invalid email or password.");
            }

            await _identityService.ResetFailedAccessAsync(
                user.UserId,
                cancellationToken);

            var roles = await _identityService.GetRolesAsync(
                user.UserId,
                cancellationToken);

            if (!AdminAuthorization.HasAdminRole(roles))
            {
                op.Warning(
                    $"User {user.PublicId} denied admin login. Missing admin role.");

                return new BaseResult<LoginResponseDto>(
                    HttpStatusCode.Forbidden,
                    "Access denied. You do not have administrator privileges.");
            }

            var twoFactor = await _unitOfWork.Query<TwoFactorAuth>()
                .Where(x =>
                    x.UserPublicId == user.PublicId &&
                    x.IsEnabled)
                .FirstOrDefaultAsync(cancellationToken);

            if (twoFactor is not null)
            {
                if (twoFactor.Method != MethodType.TOTP)
                {
                    var existingOtps = await _unitOfWork.Query<OtpVerification>()
                        .Where(x =>
                            x.UserPublicId == user.PublicId &&
                            x.Purpose == OtpPurpose.TwoFactor &&
                            !x.IsUsed)
                        .ToListAsync(cancellationToken);

                    foreach (var existingOtp in existingOtps)
                    {
                        existingOtp.IsUsed = true;
                        _unitOfWork.Update(existingOtp);
                    }

                    var otpCode = _otpService.GenerateSaltedOtp(
                        SecuritySaltPurpose.OTPVerification.ToString());

                    var otp = new OtpVerification
                    {
                        UserPublicId = user.PublicId,
                        OtpCode = otpCode.HashedOtp,
                        Purpose = OtpPurpose.TwoFactor,
                        ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(2),
                        IsUsed = false
                    };

                    await _unitOfWork.AddAsync(
                        otp,
                        cancellationToken);

                    _notificationQueue.QueueOtpDelivery(
                        user.FirstName,
                        user.Email,
                        user.PhoneNumber,
                        otpCode.RawOtp,
                        OtpPurpose.TwoFactor);
                }

                var challengeKey = Guid.NewGuid().ToString("N");
                var now = DateTimeOffset.UtcNow;

                twoFactor.ChallengeKey = _hasher.Hash(
                    challengeKey,
                    SecuritySaltPurpose.TotpVerification.ToString());

                twoFactor.ChallengeExpiresAt = now.AddMinutes(5);
                twoFactor.VerifiedAt = null;

                _unitOfWork.Update(twoFactor);

                await _unitOfWork.SaveChangesAsync(cancellationToken);

                return new BaseResult<LoginResponseDto>(
                    HttpStatusCode.OK,
                    "Password verified. Two-factor authentication is required.",
                    new LoginResponseDto
                    {
                        UserPublicId = user.PublicId,
                        FullName = user.FullName,
                        RequiresTwoFactor = true,
                        TwoFactorMethod = twoFactor.Method,
                        ChallengeKey = challengeKey
                    });
            }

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

            var (refreshToken, refreshTokenEntity) =
                await _refreshTokenService.CreateAsync(
                    user.PublicId,
                    cancellationToken);

            await _unitOfWork.AddAsync(
                refreshTokenEntity,
                cancellationToken);

            await _unitOfWork.SaveChangesAsync(cancellationToken);

            op.Success(
                $"Admin user {user.PublicId} logged in successfully.");

            return new BaseResult<LoginResponseDto>(
                HttpStatusCode.OK,
                "Login successful.",
                new LoginResponseDto
                {
                    UserPublicId = user.PublicId,
                    FullName = user.FullName,
                    AccessToken = accessToken,
                    RefreshToken = refreshToken,
                    AccessTokenExpiresAt = DateTimeOffset.UtcNow.AddMinutes(
                        _jwtTokenGenerator.AccessTokenExpiryMinutes)
                });
        }
    }
}
