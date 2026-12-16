
using System.Net;
using System.Text.Json.Serialization;
using MediatR;
using Microsoft.EntityFrameworkCore;
using PennieWait.Application.Interfaces.Persistence;
using PennieWait.Application.Interfaces.Security;
using PennieWait.Domain.Entities;
using PennieWait.Domain.Enums;
using PennieWait.Shared.Common;
using PennieWait.Shared.Common.Results;
using PennieWait.Shared.Constants;

namespace PennieWait.Application.BBL.Commands.TwoFactorMethod;

public sealed class VerifyForActionCommand
{
    public sealed class Command : IRequest<BaseResult<VerifyForActionDto>>
    {
        [JsonIgnore]
        public string UserPublicId { get; set; } = string.Empty;

        public string Code { get; set; } = string.Empty;
    }

    public sealed class VerifyForActionDto
    {
        public string Method { get; set; } = string.Empty;
        public bool IsVerified { get; set; }
        public string? ChallengeKey { get; set; }
    }

    public sealed class Handler
        : IRequestHandler<Command, BaseResult<VerifyForActionDto>>
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly ITotpService _totpService;
        private readonly ISecretEncryptionService _encryptionService;
        private readonly SensitiveIdentifierHasher _hasher;
        private readonly IOtpService _otpService;

        public Handler(
            IUnitOfWork unitOfWork,
            ITotpService totpService,
            ISecretEncryptionService encryptionService,
            SensitiveIdentifierHasher hasher,
            IOtpService otpService)
        {
            _unitOfWork = unitOfWork;
            _totpService = totpService;
            _encryptionService = encryptionService;
            _hasher = hasher;
            _totpService = totpService;
        }

        public async Task<BaseResult<VerifyForActionDto>> Handle(
            Command request,
            CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(request.UserPublicId))
            {
                return new BaseResult<VerifyForActionDto>(
                    HttpStatusCode.BadRequest,
                    "UserPublicId is required.");
            }

            if (string.IsNullOrWhiteSpace(request.Code) ||
                request.Code.Length != 6 ||
                !request.Code.All(char.IsDigit))
            {
                return new BaseResult<VerifyForActionDto>(
                    HttpStatusCode.BadRequest,
                    "A valid six-digit authentication code is required.");
            }

            var selectedMethod = await _unitOfWork.Query<TwoFactorAuth>()
                .FirstOrDefaultAsync(
                    x => x.UserPublicId == request.UserPublicId &&
                         x.IsEnabled,
                    cancellationToken);

            if (selectedMethod is null)
            {
                return new BaseResult<VerifyForActionDto>(
                    HttpStatusCode.NotFound,
                    "The selected two-factor authentication method is not enabled.");
            }

            if (!selectedMethod.IsEnabled)
            {
                return new BaseResult<VerifyForActionDto>(
                    HttpStatusCode.BadRequest,
                    "Selected two factor authentication is not enabled.");
            }

            var method = selectedMethod.Method;
            var isValid = false;
            OtpVerification? otpRecord = null;

            if (method == MethodType.TOTP)
            {
                if (string.IsNullOrWhiteSpace(
                    selectedMethod.SecretKeyEncrypted))
                {
                    return new BaseResult<VerifyForActionDto>(
                        HttpStatusCode.BadRequest,
                        "TOTP configuration is invalid. Please contact support.");
                }

                var secret = _encryptionService.Decrypt(
                    selectedMethod.SecretKeyEncrypted);

                isValid = _totpService.VerifyCode(
                    secret,
                    request.Code);

            }

            else if (method == MethodType.Email ||
                     method == MethodType.SMS)
            {
                otpRecord = await _unitOfWork.Query<OtpVerification>()
                    .Where(x =>
                        x.UserPublicId == request.UserPublicId &&
                        x.Purpose == OtpPurpose.TwoFactor &&
                        !x.IsUsed)
                    .OrderByDescending(x => x.CreatedAt)
                    .FirstOrDefaultAsync(cancellationToken);

                if (otpRecord is null)
                {
                    return new BaseResult<VerifyForActionDto>(
                        HttpStatusCode.BadRequest,
                        "No verification code found. Please request a new one.");
                }

                if (otpRecord.ExpiresAt <= DateTimeOffset.UtcNow)
                {
                    return new BaseResult<VerifyForActionDto>(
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
                return new BaseResult<VerifyForActionDto>(
                    HttpStatusCode.BadRequest,
                    "This two-factor authentication method is not currently supported.");
            }

            if (!isValid)
            {
                return new BaseResult<VerifyForActionDto>(
                    HttpStatusCode.BadRequest,
                    "Invalid or expired authentication code.");
            }

            var now = DateTimeOffset.UtcNow;
            var expiresAt = now.AddMinutes(2);
            var challengeKey = Guid.NewGuid().ToString("D");

            selectedMethod.ChallengeKey = _hasher.Hash(
                challengeKey,
                SecuritySaltPurpose.TotpVerification.ToString());

            selectedMethod.VerifiedAt = now;
            selectedMethod.ChallengeExpiresAt = expiresAt;
            selectedMethod.LastVerifiedAt = now;

            await _unitOfWork.SaveChangesAsync(cancellationToken);

            return new BaseResult<VerifyForActionDto>(
                HttpStatusCode.OK,
                "verification successful.",
                new VerifyForActionDto
                {
                    Method = method.ToString(),
                    IsVerified = true,
                    ChallengeKey = challengeKey,
                });
        }
    }
}
