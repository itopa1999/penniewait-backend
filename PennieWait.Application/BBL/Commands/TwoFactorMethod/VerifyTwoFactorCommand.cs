
using System.Net;
using System.Text.Json.Serialization;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using PennieWait.Application.Interfaces.Persistence;
using PennieWait.Application.Interfaces.Security;
using PennieWait.Domain.Entities;
using PennieWait.Domain.Enums;
using PennieWait.Shared.Common;
using PennieWait.Shared.Common.Results;
using PennieWait.Shared.Constants;
using PennieWait.Shared.Logging;

namespace PennieWait.Application.BBL.Commands.TwoFactorMethod;

public sealed class VerifyTwoFactorCommand
{
    public sealed class Command : IRequest<BaseResult<VerifyTwoFactorDto>>
    {
        [JsonIgnore]
        public string UserPublicId { get; set; } = string.Empty;

        public string Code { get; set; } = string.Empty;
        public MethodType Method { get; set; } = MethodType.TOTP;
    }

    public sealed class VerifyTwoFactorDto
    {
        public string Method { get; set; } = string.Empty;
        public bool IsEnabled { get; set; }
        public DateTimeOffset? EnabledAt { get; set; }
    }

    public sealed class Handler
        : IRequestHandler<Command, BaseResult<VerifyTwoFactorDto>>
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly ITotpService _totpService;
        private readonly IOtpService _otpService;
        private readonly ISecretEncryptionService _encryptionService;
        private readonly ILogger<Handler> _logger;

        public Handler(
            IUnitOfWork unitOfWork,
            ITotpService totpService,
            IOtpService otpService,
            ISecretEncryptionService encryptionService,
            ILogger<Handler> logger)
        {
            _unitOfWork = unitOfWork;
            _totpService = totpService;
            _otpService = otpService;
            _encryptionService = encryptionService;
            _logger = logger;
        }

        public async Task<BaseResult<VerifyTwoFactorDto>> Handle(
            Command request,
            CancellationToken cancellationToken)
        {
            using var op = OperationLogger.Start(
                _logger,
                "VerifyTwoFactor",
                ("UserId", request.UserPublicId));

            if (string.IsNullOrWhiteSpace(request.UserPublicId))
            {
                return new BaseResult<VerifyTwoFactorDto>(
                    HttpStatusCode.BadRequest,
                    "UserPublicId is required.");
            }

            if (string.IsNullOrWhiteSpace(request.Code) ||
                request.Code.Length != 6 ||
                !request.Code.All(char.IsDigit))
            {
                return new BaseResult<VerifyTwoFactorDto>(
                    HttpStatusCode.BadRequest,
                    "A valid six-digit authentication code is required.");
            }

            if (!Enum.IsDefined(typeof(MethodType), request.Method))
            {
                return new BaseResult<VerifyTwoFactorDto>(
                    HttpStatusCode.BadRequest,
                    "Unsupported two-factor authentication method.");
            }

            var methods = await _unitOfWork.Query<TwoFactorAuth>()
                .Where(x => x.UserPublicId == request.UserPublicId)
                .ToListAsync(cancellationToken);

            var selectedMethod = methods.FirstOrDefault(
                x => x.Method == request.Method);

            if (selectedMethod is null)
            {
                return new BaseResult<VerifyTwoFactorDto>(
                    HttpStatusCode.NotFound,
                    $"{request.Method} setup was not found. Please initiate setup first.");
            }

            if (selectedMethod.IsEnabled)
            {
                return new BaseResult<VerifyTwoFactorDto>(
                    HttpStatusCode.Conflict,
                    $"{request.Method} authentication is already enabled.");
            }

            OtpVerification? otpRecord = null;
            var isValid = false;

            if (request.Method == MethodType.TOTP)
            {
                if (string.IsNullOrWhiteSpace(selectedMethod.SecretKeyEncrypted))
                {
                    return new BaseResult<VerifyTwoFactorDto>(
                        HttpStatusCode.NotFound,
                        "TOTP setup was not found. Please initiate setup first.");
                }

                var secret = _encryptionService.Decrypt(
                    selectedMethod.SecretKeyEncrypted);
                isValid = _totpService.VerifyCode(secret, request.Code);
            }
            else
            {
                otpRecord = await _unitOfWork.Query<OtpVerification>()
                    .Where(x => x.UserPublicId == request.UserPublicId &&
                                x.Purpose == OtpPurpose.TwoFactor &&
                                !x.IsUsed)
                    .OrderByDescending(x => x.CreatedAt)
                    .FirstOrDefaultAsync(cancellationToken);

                if (otpRecord is null)
                {
                    return new BaseResult<VerifyTwoFactorDto>(
                        HttpStatusCode.BadRequest,
                        "No verification code found. Please request a new one.");
                }

                if (otpRecord.ExpiresAt < DateTimeOffset.UtcNow)
                {
                    return new BaseResult<VerifyTwoFactorDto>(
                        HttpStatusCode.BadRequest,
                        "Verification code has expired. Please request a new one.");
                }

                var hashedOtp = _otpService.Hash(
                    request.Code,
                    SecuritySaltPurpose.OTPVerification.ToString());

                isValid = string.Equals(
                    otpRecord.OtpCode,
                    hashedOtp,
                    StringComparison.OrdinalIgnoreCase);
            }

            if (!isValid)
            {
                return new BaseResult<VerifyTwoFactorDto>(
                    HttpStatusCode.BadRequest,
                    "Invalid or expired authentication code.");
            }

            var now = DateTimeOffset.UtcNow;

            selectedMethod.IsEnabled = true;
            selectedMethod.EnabledAt = now;
            selectedMethod.LastVerifiedAt = now;

            if (otpRecord is not null)
            {
                otpRecord.IsUsed = true;
                otpRecord.UsedAt = now;
                _unitOfWork.Update(otpRecord);
            }

            foreach (var method in methods)
            {
                if (method.Method == request.Method)
                    continue;

                method.IsEnabled = false;
                method.EnabledAt = null;
            }

            await _unitOfWork.SaveChangesAsync(cancellationToken);

            op.Success($"{request.Method} authentication successfully enabled.");

            return new BaseResult<VerifyTwoFactorDto>(
                HttpStatusCode.OK,
                $"{request.Method} authentication successfully enabled.",
                new VerifyTwoFactorDto
                {
                    Method = request.Method.ToString(),
                    IsEnabled = selectedMethod.IsEnabled,
                    EnabledAt = selectedMethod.EnabledAt
                });
        }
    }
}
