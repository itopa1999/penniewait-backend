
using System.Net;
using System.Text.Json.Serialization;
using MediatR;
using Microsoft.EntityFrameworkCore;
using PennieWait.Application.Interfaces.Persistence;
using PennieWait.Application.Interfaces.Security;
using PennieWait.Domain.Entities;
using PennieWait.Domain.Enums;
using PennieWait.Shared.Common.Results;

namespace PennieWait.Application.BBL.Commands.TwoFactorMethod;

public sealed class VerifyTotpForActionCommand
{
    public sealed class Command : IRequest<BaseResult<VerifyTotpForActionDto>>
    {
        [JsonIgnore]
        public string UserPublicId { get; set; } = string.Empty;

        public string Code { get; set; } = string.Empty;
    }

    public sealed class VerifyTotpForActionDto
    {
        public string Method { get; set; } = string.Empty;
        public bool IsVerified { get; set; }
        public string? ChallengeKey { get; set; }
        public DateTimeOffset? VerifiedAt { get; set; }
        public DateTimeOffset? ExpiresAt { get; set; }
    }

    public sealed class Handler
        : IRequestHandler<Command, BaseResult<VerifyTotpForActionDto>>
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly ITotpService _totpService;
        private readonly ISecretEncryptionService _encryptionService;
        private readonly SensitiveIdentifierHasher _hasher;

        public Handler(
            IUnitOfWork unitOfWork,
            ITotpService totpService,
            ISecretEncryptionService encryptionService,
            SensitiveIdentifierHasher hasher)
        {
            _unitOfWork = unitOfWork;
            _totpService = totpService;
            _encryptionService = encryptionService;
            _hasher = hasher;
        }

        public async Task<BaseResult<VerifyTotpForActionDto>> Handle(
            Command request,
            CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(request.UserPublicId))
            {
                return new BaseResult<VerifyTotpForActionDto>(
                    HttpStatusCode.BadRequest,
                    "UserPublicId is required.");
            }

            if (string.IsNullOrWhiteSpace(request.Code) ||
                request.Code.Length != 6 ||
                !request.Code.All(char.IsDigit))
            {
                return new BaseResult<VerifyTotpForActionDto>(
                    HttpStatusCode.BadRequest,
                    "A valid six-digit authentication code is required.");
            }

            var totpMethod = await _unitOfWork.Query<TwoFactorAuth>()
                .FirstOrDefaultAsync(
                    x => x.UserPublicId == request.UserPublicId &&
                         x.Method == MethodType.TOTP,
                    cancellationToken);

            if (totpMethod is null ||
                string.IsNullOrWhiteSpace(totpMethod.SecretKeyEncrypted))
            {
                return new BaseResult<VerifyTotpForActionDto>(
                    HttpStatusCode.NotFound,
                    "TOTP authentication has not been configured.");
            }

            if (!totpMethod.IsEnabled)
            {
                return new BaseResult<VerifyTotpForActionDto>(
                    HttpStatusCode.BadRequest,
                    "TOTP authentication is not enabled.");
            }

            var secret = _encryptionService.Decrypt(
                totpMethod.SecretKeyEncrypted);

            var isValid = _totpService.VerifyCode(
                secret,
                request.Code);

            if (!isValid)
            {
                return new BaseResult<VerifyTotpForActionDto>(
                    HttpStatusCode.BadRequest,
                    "Invalid or expired authentication code.");
            }

            var now = DateTimeOffset.UtcNow;
            var expiresAt = now.AddMinutes(2);
            var challengeKey = Guid.NewGuid().ToString("D");

            totpMethod.ChallengeKey = _hasher.Hash(
                challengeKey,
                "TOTP_ACTION_CHALLENGE");

            totpMethod.VerifiedAt = now;
            totpMethod.ChallengeExpiresAt = expiresAt;
            totpMethod.LastVerifiedAt = now;

            await _unitOfWork.SaveChangesAsync(cancellationToken);

            return new BaseResult<VerifyTotpForActionDto>(
                HttpStatusCode.OK,
                "TOTP verification successful.",
                new VerifyTotpForActionDto
                {
                    Method = MethodType.TOTP.ToString(),
                    IsVerified = true,
                    ChallengeKey = challengeKey,
                    VerifiedAt = now,
                    ExpiresAt = expiresAt
                });
        }
    }
}
