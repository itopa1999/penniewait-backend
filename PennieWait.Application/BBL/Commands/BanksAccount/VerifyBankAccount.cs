using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Text.Json.Serialization;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using PennieWait.Application.Interfaces.Payment;
using PennieWait.Application.Interfaces.Persistence;
using PennieWait.Domain.Entities;
using PennieWait.Shared.Logging;
using PennieWait.Shared.Common.Results;
using PennieWait.Application.Extensions;
using PennieWait.Domain.Enums;
namespace PennieWait.Application.BBL.Commands.BanksAccount;

public sealed class VerifyBankAccount
{
    public sealed class Command : IRequest<BaseResult<VerifyBankAccountDto>>
    {
        [JsonIgnore]
        public string UserPublicId { get; set; } = string.Empty;

        [Required, RegularExpression(@"^\d{10}$", ErrorMessage = "Account number must be exactly 10 digits.")]
        public string AccountNumber { get; init; } = string.Empty;

        [Required, MaxLength(20), RegularExpression(@"^[a-zA-Z0-9]+$")]
        public string BankCode { get; init; } = string.Empty;
    }

    public sealed class VerifyBankAccountDto
    {
        public string AccountNumber { get; set; } = string.Empty;
        public string AccountName { get; set; } = string.Empty;
        public string BankInstitution { get; set; } = string.Empty;
        public string BankCode { get; init; } = string.Empty;
        public bool   IsOnboarding    { get; set; }

    }

    public sealed class Handler : IRequestHandler<Command, BaseResult<VerifyBankAccountDto>>
    {
        private readonly IPaystackService _paystackService;
        private readonly IUnitOfWork _unitOfWork;
        private readonly ILogger<Handler> _logger;

        public Handler(
            IPaystackService paystackService,
            IUnitOfWork unitOfWork,
            ILogger<Handler> logger)
        {
            _paystackService = paystackService;
            _unitOfWork = unitOfWork;
            _logger = logger;
        }

        public async Task<BaseResult<VerifyBankAccountDto>> Handle(
            Command request,
            CancellationToken cancellationToken)
        {
            using var op = OperationLogger.Start(
                _logger,
                "VerifyBankAccount",
                ("UserPublicId", request.UserPublicId),
                ("BankCode", request.BankCode));

            if (string.IsNullOrWhiteSpace(request.UserPublicId))
            {
                op.Warning("User identity is required.");
                return new BaseResult<VerifyBankAccountDto>(
                    HttpStatusCode.BadRequest,
                    "User identity is required.");
            }

            var user = await _unitOfWork.Query<User>()
                .FirstOrDefaultAsync(x => x.PublicId == request.UserPublicId, cancellationToken);

            if (user is null)
                return new BaseResult<VerifyBankAccountDto>(HttpStatusCode.Unauthorized, "User not found.");

            var currentStage = user.OnboardingStage;
            var isOnboarding = currentStage == OnboardingStage.Verify;
            var isAddBank    = currentStage == OnboardingStage.Completed;

            if (isAddBank)
            {
              
                var permissions = user.GetUserPermissions();

                if (!permissions.CanPerformSensitiveOperations)
                {
                    op.Warning(
                        $"Sensitive-operation gate blocked VerifyBankAccount for user {request.UserPublicId}. " +
                        $"Status: {permissions.StatusLabel}, Reason: {permissions.RestrictionReason}");

                    var userMessage = string.IsNullOrWhiteSpace(permissions.StatusDescription)
                        ? "Your account is currently restricted from performing this operation. Please contact support."
                        : permissions.StatusDescription;

                    return new BaseResult<VerifyBankAccountDto>(
                        HttpStatusCode.Locked,
                        userMessage);
                }
            }

            if (string.IsNullOrWhiteSpace(request.AccountNumber))
            {
                op.Warning("Account number is required.");
                return new BaseResult<VerifyBankAccountDto>(
                    HttpStatusCode.BadRequest,
                    "Account number is required.");
            }

            if (string.IsNullOrWhiteSpace(request.BankCode))
            {
                op.Warning("Bank code is required.");
                return new BaseResult<VerifyBankAccountDto>(
                    HttpStatusCode.BadRequest,
                    "Bank code is required.");
            }

            var bankCode = request.BankCode.Trim();
            var accountNumber = request.AccountNumber.Trim();

            var bank = await _unitOfWork.Query<Bank>()
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    x => x.Code == bankCode && x.IsActive,
                    cancellationToken);

            if (bank is null)
            {
                op.Warning($"Invalid bank code: {bankCode}");
                return new BaseResult<VerifyBankAccountDto>(
                    HttpStatusCode.BadRequest,
                    "Invalid bank selected.");
            }

            ResolveBankAccountResult account;
            try
            {
                account = await _paystackService.ResolveBankAccountAsync(
                    accountNumber,
                    bankCode,
                    cancellationToken);
            }
            catch (Exception ex)
            {
                op.Error($"Paystack resolve threw for {accountNumber} at {bankCode}: {ex.Message}");
                return new BaseResult<VerifyBankAccountDto>(
                    HttpStatusCode.BadGateway,
                    "Unable to verify bank account. Please try again.");
            }

            if (account is null ||
                !account.CallSucceeded ||
                string.IsNullOrWhiteSpace(account.AccountName) ||
                string.IsNullOrWhiteSpace(account.AccountNumber))
            {
                op.Warning(
                    $"Provider could not resolve account: {accountNumber} at {bankCode}. Reason: {account?.Message ?? "unknown"}");
                return new BaseResult<VerifyBankAccountDto>(
                    HttpStatusCode.BadRequest,
                    "Unable to verify bank account. Please check the account details.");
            }

            var hasUserNames =
                !string.IsNullOrWhiteSpace(user.FirstName) ||
                !string.IsNullOrWhiteSpace(user.LastName) ||
                !string.IsNullOrWhiteSpace(user.OtherNames);

            if (hasUserNames &&
                !NameMatchesUser(account.AccountName, user.FirstName, user.LastName, user.OtherNames))
            {
                op.Warning(
                    $"Account name mismatch for user {request.UserPublicId}. " +
                    $"ResolvedName: {account.AccountName}, " +
                    $"UserNames: {user.FirstName} {user.LastName} {user.OtherNames}");

                return new BaseResult<VerifyBankAccountDto>(
                    HttpStatusCode.BadRequest,
                    "This bank account does not match your name. " +
                    "Please use an account registered in your own name.");
            }

            if (!hasUserNames)
            {
                op.Warning(
                    $"User {request.UserPublicId} has no names on profile; " +
                    "skipping account name match check.");
            }

            op.Success(
                $"Bank account verified. Account: {account.AccountNumber}, Bank: {bank.Name}.");

            return new BaseResult<VerifyBankAccountDto>(
                HttpStatusCode.OK,
                "Verified successfully",
                new VerifyBankAccountDto
                {
                    AccountNumber = account.AccountNumber,
                    AccountName = account.AccountName,
                    BankInstitution = bank.Name,
                    BankCode = bank.Code,
                    IsOnboarding = isOnboarding,
                });
        }

        private static bool NameMatchesUser(
            string accountName,
            string? firstName,
            string? lastName,
            string? otherNames)
        {
            if (string.IsNullOrWhiteSpace(accountName))
                return false;

            var accountTokens = Tokenize(accountName);
            if (accountTokens.Count == 0)
                return false;

            var userTokens = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var token in Tokenize(firstName)) userTokens.Add(token);
            foreach (var token in Tokenize(lastName))  userTokens.Add(token);
            foreach (var token in Tokenize(otherNames)) userTokens.Add(token);

            if (userTokens.Count == 0)
                return false;

            return userTokens.Any(t => accountTokens.Contains(t));
        }

        private static HashSet<string> Tokenize(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            var tokens = value
                .Trim()
                .ToUpperInvariant()
                .Split(new[] { ' ', '-', '.', ',', '\t' },
                       StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

            return new HashSet<string>(tokens, StringComparer.OrdinalIgnoreCase);
        }
    }
}