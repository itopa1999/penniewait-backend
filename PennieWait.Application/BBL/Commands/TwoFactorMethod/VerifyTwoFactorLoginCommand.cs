
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using PennieWait.Application.Extensions;
using PennieWait.Application.Helpers;
using PennieWait.Application.Interfaces.Identity;
using PennieWait.Application.Interfaces.Persistence;
using PennieWait.Application.Interfaces.Security;
using PennieWait.Domain.Entities;
using PennieWait.Domain.Enums;
using PennieWait.Shared.Common;
using PennieWait.Shared.Common.Results;
using PennieWait.Shared.Constants;
using PennieWait.Shared.Logging;
using static PennieWait.Application.Helpers.ExtensionHelpers;

namespace PennieWait.Application.BBL.Commands.TwoFactorMethod;

public sealed class VerifyTwoFactorLoginCommand
{
    public sealed class Command : IRequest<BaseResult<VerifyTwoFactorLoginDto>>
    {
        public string UserPublicId { get; set; } = string.Empty;

        public string ChallengeKey { get; set; } = string.Empty;

        public string Code { get; set; } = string.Empty;

        public MethodType Method { get; set; } = MethodType.TOTP;
    }

    public sealed class VerifyTwoFactorLoginDto
    {
        public string UserPublicId { get; set; } = string.Empty;
        public string FullName { get; set; } = string.Empty;
        public string AccessToken { get; set; } = string.Empty;
        public string RefreshToken { get; set; } = string.Empty;
        public DateTimeOffset AccessTokenExpiresAt { get; set; }
    }

    public sealed class Handler
        : IRequestHandler<Command, BaseResult<VerifyTwoFactorLoginDto>>
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly ITotpService _totpService;
        private readonly IOtpService _otpService;
        private readonly ISecretEncryptionService _encryptionService;
        private readonly IIdentityService _identityService;
        private readonly IJwtTokenGenerator _jwtTokenGenerator;
        private readonly IRefreshTokenService _refreshTokenService;
        private readonly SensitiveIdentifierHasher _hasher;
        private readonly ILogger<Handler> _logger;

        public Handler(
            IUnitOfWork unitOfWork,
            ITotpService totpService,
            IOtpService otpService,
            ISecretEncryptionService encryptionService,
            IIdentityService identityService,
            IJwtTokenGenerator jwtTokenGenerator,
            IRefreshTokenService refreshTokenService,
            SensitiveIdentifierHasher hasher,
            ILogger<Handler> logger)
        {
            _unitOfWork = unitOfWork;
            _totpService = totpService;
            _otpService = otpService;
            _encryptionService = encryptionService;
            _identityService = identityService;
            _jwtTokenGenerator = jwtTokenGenerator;
            _refreshTokenService = refreshTokenService;
            _hasher = hasher;
            _logger = logger;
        }

        public async Task<BaseResult<VerifyTwoFactorLoginDto>> Handle(
            Command request,
            CancellationToken cancellationToken)
        {
            using var op = OperationLogger.Start(
                _logger,
                "VerifyTwoFactorLogin",
                ("UserPublicId", request.UserPublicId),
                ("Method", request.Method));

            if (string.IsNullOrWhiteSpace(request.UserPublicId))
            {
                return new BaseResult<VerifyTwoFactorLoginDto>(
                    HttpStatusCode.BadRequest,
                    "User identity is required.");
            }

            if (string.IsNullOrWhiteSpace(request.ChallengeKey))
            {
                return new BaseResult<VerifyTwoFactorLoginDto>(
                    HttpStatusCode.BadRequest,
                    "Authentication challenge is required.");
            }

            if (string.IsNullOrWhiteSpace(request.Code) ||
                request.Code.Length != 6 ||
                !request.Code.All(char.IsDigit))
            {
                return new BaseResult<VerifyTwoFactorLoginDto>(
                    HttpStatusCode.BadRequest,
                    "A valid six-digit authentication code is required.");
            }

            if (!Enum.IsDefined(typeof(MethodType), request.Method))
            {
                return new BaseResult<VerifyTwoFactorLoginDto>(
                    HttpStatusCode.BadRequest,
                    "Unsupported two-factor authentication method.");
            }

            var user = await _unitOfWork.Query<User>()
                .FirstOrDefaultAsync(
                    x => x.PublicId == request.UserPublicId,
                    cancellationToken);

            if (user is null)
            {
                return new BaseResult<VerifyTwoFactorLoginDto>(
                    HttpStatusCode.Unauthorized,
                    "Invalid authentication request.");
            }

            var permissions = user.GetUserPermissions();

            if (!permissions.CanLogin)
            {
                return new BaseResult<VerifyTwoFactorLoginDto>(
                    HttpStatusCode.Forbidden,
                    permissions.StatusDescription);
            }

            var roles = await _identityService.GetRolesAsync(
                user.UserId,
                cancellationToken);

            if (!AdminAuthorization.HasAdminRole(roles))
            {
                return new BaseResult<VerifyTwoFactorLoginDto>(
                    HttpStatusCode.Forbidden,
                    "Access denied. You do not have administrator privileges.");
            }

            var selectedMethod = await _unitOfWork.Query<TwoFactorAuth>()
                .FirstOrDefaultAsync(
                    x => x.UserPublicId == user.PublicId &&
                         x.Method == request.Method &&
                         x.IsEnabled,
                    cancellationToken);

            if (selectedMethod is null)
            {
                return new BaseResult<VerifyTwoFactorLoginDto>(
                    HttpStatusCode.NotFound,
                    "The selected two-factor authentication method is not enabled.");
            }

            // Validate the login challenge.
            if (string.IsNullOrWhiteSpace(selectedMethod.ChallengeKey) ||
                !selectedMethod.ChallengeExpiresAt.HasValue ||
                selectedMethod.ChallengeExpiresAt.Value <= DateTimeOffset.UtcNow)
            {
                return new BaseResult<VerifyTwoFactorLoginDto>(
                    HttpStatusCode.Unauthorized,
                    "Authentication challenge is invalid or has expired. Please log in again.");
            }

            var hashedChallengeKey = _hasher.Hash(
                request.ChallengeKey,
                SecuritySaltPurpose.TotpVerification.ToString());

            var storedChallengeBytes = Encoding.UTF8.GetBytes(
                selectedMethod.ChallengeKey);

            var suppliedChallengeBytes = Encoding.UTF8.GetBytes(
                hashedChallengeKey);

            if (storedChallengeBytes.Length != suppliedChallengeBytes.Length ||
                !CryptographicOperations.FixedTimeEquals(
                    storedChallengeBytes,
                    suppliedChallengeBytes))
            {
                return new BaseResult<VerifyTwoFactorLoginDto>(
                    HttpStatusCode.Unauthorized,
                    "Invalid authentication challenge.");
            }

            var isValid = false;
            OtpVerification? otpRecord = null;

            if (request.Method == MethodType.TOTP)
            {
                if (string.IsNullOrWhiteSpace(
                    selectedMethod.SecretKeyEncrypted))
                {
                    return new BaseResult<VerifyTwoFactorLoginDto>(
                        HttpStatusCode.BadRequest,
                        "TOTP configuration is invalid. Please contact support.");
                }

                var secret = _encryptionService.Decrypt(
                    selectedMethod.SecretKeyEncrypted);

                isValid = _totpService.VerifyCode(
                    secret,
                    request.Code);
            }
            else if (request.Method == MethodType.Email ||
                     request.Method == MethodType.SMS)
            {
                otpRecord = await _unitOfWork.Query<OtpVerification>()
                    .Where(x =>
                        x.UserPublicId == user.PublicId &&
                        x.Purpose == OtpPurpose.TwoFactor &&
                        !x.IsUsed)
                    .OrderByDescending(x => x.CreatedAt)
                    .FirstOrDefaultAsync(cancellationToken);

                if (otpRecord is null)
                {
                    return new BaseResult<VerifyTwoFactorLoginDto>(
                        HttpStatusCode.BadRequest,
                        "No verification code found. Please request a new one.");
                }

                if (otpRecord.ExpiresAt <= DateTimeOffset.UtcNow)
                {
                    return new BaseResult<VerifyTwoFactorLoginDto>(
                        HttpStatusCode.BadRequest,
                        "Verification code has expired. Please request a new one.");
                }

                var hashedOtp = _otpService.Hash(
                    request.Code,
                    SecuritySaltPurpose.OTPVerification.ToString());

                isValid = string.Equals(
                    otpRecord.OtpCode,
                    hashedOtp,
                    StringComparison.Ordinal);
            }
            else
            {
                return new BaseResult<VerifyTwoFactorLoginDto>(
                    HttpStatusCode.BadRequest,
                    "This two-factor authentication method is not currently supported.");
            }

            if (!isValid)
            {
                op.Warning(
                    $"Invalid {request.Method} login verification for {user.PublicId}.");

                return new BaseResult<VerifyTwoFactorLoginDto>(
                    HttpStatusCode.Unauthorized,
                    "Invalid or expired authentication code.");
            }

            var now = DateTimeOffset.UtcNow;

            selectedMethod.LastVerifiedAt = now;

            // Consume the challenge to prevent reuse.
            selectedMethod.ChallengeKey = null;
            selectedMethod.ChallengeExpiresAt = null;
            selectedMethod.VerifiedAt = now;

            _unitOfWork.Update(selectedMethod);

            if (otpRecord is not null)
            {
                otpRecord.IsUsed = true;
                otpRecord.UsedAt = now;

                _unitOfWork.Update(otpRecord);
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
                $"Admin {user.PublicId} successfully completed two-factor login.");

            return new BaseResult<VerifyTwoFactorLoginDto>(
                HttpStatusCode.OK,
                "Login successful.",
                new VerifyTwoFactorLoginDto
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
