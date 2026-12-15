
using System.Net;
using System.Text.Json.Serialization;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using PennieWait.Application.Interfaces.Persistence;
using PennieWait.Application.Interfaces.Security;
using PennieWait.Domain.Entities;
using PennieWait.Domain.Enums;
using PennieWait.Shared.Common.Results;
using PennieWait.Shared.Logging;

namespace PennieWait.Application.BBL.Commands.TwoFactorMethod;

public sealed class VerifyTotpCommand
{
    public sealed class Command : IRequest<BaseResult<VerifyTotpDto>>
    {
        [JsonIgnore]
        public string UserPublicId { get; set; } = string.Empty;

        public string Code { get; set; } = string.Empty;
    }

    public sealed class VerifyTotpDto
    {
        public string Method { get; set; } = string.Empty;
        public bool IsEnabled { get; set; }
        public DateTimeOffset? EnabledAt { get; set; }
    }

    public sealed class Handler
        : IRequestHandler<Command, BaseResult<VerifyTotpDto>>
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly ITotpService _totpService;
        private readonly ISecretEncryptionService _encryptionService;
        private readonly ILogger<Handler> _logger;

        public Handler(
            IUnitOfWork unitOfWork,
            ITotpService totpService,
            ISecretEncryptionService encryptionService,
            ILogger<Handler> logger)
        {
            _unitOfWork = unitOfWork;
            _totpService = totpService;
            _encryptionService = encryptionService;
            _logger = logger;
        }

        public async Task<BaseResult<VerifyTotpDto>> Handle(
            Command request,
            CancellationToken cancellationToken)
        {
            using var op = OperationLogger.Start(
                _logger,
                "VerifyTotp",
                ("UserId", request.UserPublicId));

            if (string.IsNullOrWhiteSpace(request.UserPublicId))
            {
                return new BaseResult<VerifyTotpDto>(
                    HttpStatusCode.BadRequest,
                    "UserPublicId is required.");
            }

            if (string.IsNullOrWhiteSpace(request.Code) ||
                request.Code.Length != 6 ||
                !request.Code.All(char.IsDigit))
            {
                return new BaseResult<VerifyTotpDto>(
                    HttpStatusCode.BadRequest,
                    "A valid six-digit authentication code is required.");
            }

            var methods = await _unitOfWork.Query<TwoFactorAuth>()
                .Where(x => x.UserPublicId == request.UserPublicId)
                .ToListAsync(cancellationToken);

            var totpMethod = methods.FirstOrDefault(
                x => x.Method == MethodType.TOTP);

            if (totpMethod is null ||
                string.IsNullOrWhiteSpace(totpMethod.SecretKeyEncrypted))
            {
                return new BaseResult<VerifyTotpDto>(
                    HttpStatusCode.NotFound,
                    "TOTP setup was not found. Please initiate setup first.");
            }

            if (totpMethod.IsEnabled)
            {
                return new BaseResult<VerifyTotpDto>(
                    HttpStatusCode.Conflict,
                    "TOTP authentication is already enabled.");
            }

            string secret;

            secret = _encryptionService.Decrypt(
                totpMethod.SecretKeyEncrypted);
            
            var isValid = _totpService.VerifyCode(
                secret,
                request.Code);

            if (!isValid)
            {
                return new BaseResult<VerifyTotpDto>(
                    HttpStatusCode.BadRequest,
                    "Invalid or expired authentication code.");
            }

            var now = DateTimeOffset.UtcNow;

            totpMethod.IsEnabled = true;
            totpMethod.EnabledAt = now;
            totpMethod.LastVerifiedAt = now;

            foreach (var method in methods)
            {
                if (method.Method == MethodType.TOTP)
                    continue;

                method.IsEnabled = false;
                method.EnabledAt = null;
            }

            await _unitOfWork.SaveChangesAsync(cancellationToken);

            op.Success("TOTP authentication successfully enabled.");

            return new BaseResult<VerifyTotpDto>(
                HttpStatusCode.OK,
                "TOTP authentication successfully enabled.",
                new VerifyTotpDto
                {
                    Method = MethodType.TOTP.ToString(),
                    IsEnabled = totpMethod.IsEnabled,
                    EnabledAt = totpMethod.EnabledAt
                });
        }
    }
}
