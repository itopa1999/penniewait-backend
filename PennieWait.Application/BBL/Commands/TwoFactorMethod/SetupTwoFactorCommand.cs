
using System.Net;
using System.Text.Json.Serialization;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using PennieWait.Application.Interfaces.Identity;
using PennieWait.Application.Interfaces.Notification;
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

public sealed class SetupTwoFactorCommand
{
    public sealed class Command : IRequest<BaseResult<SetupTwoFactorDto>>
    {
        [JsonIgnore]
        public string UserPublicId { get; set; } = string.Empty;

        public MethodType Method { get; set; } = MethodType.TOTP;
    }

    public sealed class SetupTwoFactorDto
    {
        public string Method { get; set; } = string.Empty;
        public string? Secret { get; set; }
        public string? OtpAuthUri { get; set; }
        public bool IsEnabled { get; set; }
        public bool RequiresVerification { get; set; }
    }

    public sealed class Handler
        : IRequestHandler<Command, BaseResult<SetupTwoFactorDto>>
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly ITotpService _totpService;
        private readonly IOtpService _otpService;
        private readonly INotificationQueue _notificationQueue;
        private readonly ISecretEncryptionService _encryptionService;
        private readonly IIdentityService _identityService;
        private readonly ILogger<Handler> _logger;

        public Handler(
            ITotpService totpService,
            IUnitOfWork unitOfWork,
            IOtpService otpService,
            INotificationQueue notificationQueue,
            ISecretEncryptionService encryptionService,
            IIdentityService identityService,
            ILogger<Handler> logger)
        {
            _totpService = totpService;
            _unitOfWork = unitOfWork;
            _otpService = otpService;
            _notificationQueue = notificationQueue;
            _encryptionService = encryptionService;
            _identityService = identityService;
            _logger = logger;
        }

        public async Task<BaseResult<SetupTwoFactorDto>> Handle(
            Command request,
            CancellationToken cancellationToken)
        {
            using var op = OperationLogger.Start(
                _logger,
                "SetupTwoFactorAuth",
                ("UserId", request.UserPublicId));

            if (string.IsNullOrWhiteSpace(request.UserPublicId))
            {
                return new BaseResult<SetupTwoFactorDto>(
                    HttpStatusCode.BadRequest,
                    "UserPublicId is required.");
            }

            if (!Enum.IsDefined(typeof(MethodType), request.Method))
            {
                return new BaseResult<SetupTwoFactorDto>(
                    HttpStatusCode.BadRequest,
                    "Unsupported two-factor authentication method.");
            }

            var user = await _unitOfWork.Query<User>()
                .FirstOrDefaultAsync(
                    x => x.PublicId == request.UserPublicId,
                    cancellationToken);

            if (user is null)
            {
                return new BaseResult<SetupTwoFactorDto>(
                    HttpStatusCode.Unauthorized,
                    "User not found.");
            }

            var roles = await _identityService.GetRolesAsync(user.UserId, cancellationToken);

            if (AdminAuthorization.HasAdminRole(roles))
            {
                if (request.Method != MethodType.TOTP)
                {
                    return new BaseResult<SetupTwoFactorDto>(
                    HttpStatusCode.BadRequest,
                    "Admin must use TOTP");
                }

            }

            if (request.Method != MethodType.TOTP &&
                string.IsNullOrWhiteSpace(user.Email))
            {
                return new BaseResult<SetupTwoFactorDto>(
                    HttpStatusCode.BadRequest,
                    "An email address is required to set up two-factor authentication.");
            }

            var existingMethods = await _unitOfWork.Query<TwoFactorAuth>()
                .Where(x => x.UserPublicId == request.UserPublicId)
                .ToListAsync(cancellationToken);

            var selectedMethod = existingMethods
                .FirstOrDefault(x => x.Method == request.Method);

            if (selectedMethod?.IsEnabled == true)
            {
                return new BaseResult<SetupTwoFactorDto>(
                    HttpStatusCode.Conflict,
                    $"{request.Method} authentication is already enabled.");
            }

            string? secret = null;
            string? otpAuthUri = null;
            string? encryptedSecret = null;

            if (request.Method == MethodType.TOTP)
            {
                secret = _totpService.GenerateSecret();
                encryptedSecret = _encryptionService.Encrypt(secret);

                otpAuthUri = _totpService.GenerateOtpAuthUri(
                    request.UserPublicId,
                    secret);
            }

            if (selectedMethod is null)
            {
                selectedMethod = new TwoFactorAuth
                {
                    UserPublicId = request.UserPublicId,
                    Method = request.Method,
                    SecretKeyEncrypted = encryptedSecret ?? string.Empty,
                    IsEnabled = false,
                    EnabledAt = null,
                    LastVerifiedAt = null
                };

                await _unitOfWork.AddAsync(selectedMethod);
            }
            else
            {
                if (request.Method == MethodType.TOTP)
                {
                    selectedMethod.SecretKeyEncrypted = encryptedSecret!;
                }

                selectedMethod.IsEnabled = false;
                selectedMethod.EnabledAt = null;
                selectedMethod.LastVerifiedAt = null;
            }

            if (request.Method == MethodType.TOTP)
            {
                await _unitOfWork.SaveChangesAsync(cancellationToken);
            }
            else
            {
                await using var tx = await _unitOfWork.BeginAtomicAsync(cancellationToken);

                var existingOtps = await _unitOfWork.Query<OtpVerification>()
                    .Where(x => x.UserPublicId == request.UserPublicId &&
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
                    UserPublicId = request.UserPublicId,
                    OtpCode = otpCode.HashedOtp,
                    Purpose = OtpPurpose.TwoFactor,
                    ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(2),
                    IsUsed = false,
                };

                await _unitOfWork.AddAsync(otp, cancellationToken);
                await _unitOfWork.SaveChangesAsync(cancellationToken);
                await tx.CommitAsync(cancellationToken);

                _notificationQueue.QueueOtpDelivery(
                    user.FirstName,
                    user.Email,
                    user.PhoneNumber,
                    otpCode.RawOtp,
                    OtpPurpose.TwoFactor);
            }

            op.Success(
                $"Two-factor method setup initiated. Method: {request.Method}");

            return new BaseResult<SetupTwoFactorDto>(
                HttpStatusCode.OK,
                $"{request.Method} setup initiated. Verification is required.",
                new SetupTwoFactorDto
                {
                    Method = request.Method.ToString(),
                    Secret = secret,
                    OtpAuthUri = otpAuthUri,
                    IsEnabled = false,
                    RequiresVerification = true
                });
        }
    }
}
