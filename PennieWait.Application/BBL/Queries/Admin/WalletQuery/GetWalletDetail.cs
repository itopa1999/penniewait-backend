using System.ComponentModel.DataAnnotations;
using System.Net;
using MediatR;
using Microsoft.EntityFrameworkCore;
using PennieWait.Application.Interfaces.Persistence;
using PennieWait.Domain.Entities;
using PennieWait.Domain.Enums;
using PennieWait.Shared.Common.Results;

namespace PennieWait.Application.BBL.Queries.Admin.WalletQuery;

public sealed class GetWalletDetail
{
    public sealed class Query : IRequest<BaseResult<WalletDetailDto>>
    {
        [Required]
        public long WalletId { get; init; }
        public WalletType WalletType { get; init; } = WalletType.Scheduled;
    }

    public sealed class Handler : IRequestHandler<Query, BaseResult<WalletDetailDto>>
    {
        private readonly IUnitOfWork _unitOfWork;

        public Handler(IUnitOfWork unitOfWork)
        {
            _unitOfWork = unitOfWork;
        }

        public async Task<BaseResult<WalletDetailDto>> Handle(
            Query request,
            CancellationToken cancellationToken)
        {
            var wallet = await _unitOfWork.Query<Wallet>()
                .AsNoTracking()
                .IgnoreQueryFilters()
                .Include(w => w.Category)
                .Include(w => w.BankAccount)
                .Include(w => w.User)
                .FirstOrDefaultAsync(w =>
                    w.Id == request.WalletId &&
                    w.Type == request.WalletType,
                    cancellationToken);

            if (wallet == null)
            {
                return new BaseResult<WalletDetailDto>(
                    HttpStatusCode.NotFound,
                    "Wallet not found.");
            }

            var dto = new WalletDetailDto
            {
                UserPublicId = wallet.UserPublicId,
                UserFirstName = wallet.User?.FirstName ?? string.Empty,
                UserLastName = wallet.User?.LastName ?? string.Empty,
                UserEmail = wallet.User?.Email ?? string.Empty,
                UserPhoneNumber = wallet.User?.PhoneNumber ?? string.Empty,

                Id = wallet.Id,
                Name = wallet.Name,
                Description = wallet.Description,
                Type = wallet.Type.ToString(),
                Status = wallet.Status.ToString(),
                PayoutDestination = wallet.PayoutDestination.ToString(),

                RestartCount = wallet.Type == WalletType.Scheduled
                    ? wallet.RestartCount
                    : null,

                TargetAmount = new MoneyDto(wallet.TargetAmount.ToDecimal(), wallet.TargetAmount.Currency),
                LockedAmount = new MoneyDto(wallet.LockedAmount.ToDecimal(), wallet.LockedAmount.Currency),
                AvailableAmount = new MoneyDto(wallet.AvailableAmount.ToDecimal(), wallet.AvailableAmount.Currency),
                TotalReleasedAmount = new MoneyDto(wallet.TotalReleasedAmount.ToDecimal(), wallet.TotalReleasedAmount.Currency),
                TotalWithdrawnAmount = new MoneyDto(wallet.TotalWithdrawnAmount.ToDecimal(), wallet.TotalWithdrawnAmount.Currency),
                FundedAmount = new MoneyDto(wallet.FundedAmount.ToDecimal(), wallet.FundedAmount.Currency),
                ResetAmount = new MoneyDto(wallet.ResetAmount.ToDecimal(), wallet.ResetAmount.Currency),

                CompletedAt = wallet.CompletedAt,
                ClosedAt = wallet.ClosedAt,
                CreatedAt = wallet.CreatedAt,
                ModifiedAt = wallet.ModifiedAt,
                IsDeleted = wallet.IsDeleted,
                DeletedAt = wallet.DeletedAt,
                CreatedBy = wallet.CreatedBy,
                ModifiedBy = wallet.ModifiedBy,
                DeletedBy = wallet.DeletedBy,

                CategoryId = wallet.CategoryId,
                BankAccountId = wallet.BankAccountId,

                Category = wallet.Category != null
                    ? new WalletCategoryDto
                    {
                        Id = wallet.Category.Id,
                        Name = wallet.Category.Name,
                        Icon = wallet.Category.Icon,
                        WalletType = wallet.Category.WalletType.ToString(),
                    }
                    : null,

                BankAccount = wallet.BankAccount != null
                    ? new BankAccountDto
                    {
                        Id = wallet.BankAccount.Id,
                        AccountNumber = wallet.BankAccount.AccountNumber,
                        AccountName = wallet.BankAccount.AccountName,
                        BankName = wallet.BankAccount.BankName,
                        BankImageUrl = wallet.BankAccount.BankImageUrl,
                    }
                    : null,

                UtilityType = wallet.Type == WalletType.Scheduled
                    ? wallet.UtilityType?.ToString()
                    : null,
                UtilityConfigJson = wallet.Type == WalletType.Scheduled
                    ? wallet.UtilityConfigJson
                    : null,
            };

            return new BaseResult<WalletDetailDto>(
                HttpStatusCode.OK,
                "Wallet detail retrieved successfully.",
                dto);
        }
    }

    public sealed record MoneyDto(decimal Amount, string Currency);

    public sealed class WalletDetailDto
    {
        public string UserPublicId { get; init; } = string.Empty;
        public string UserFirstName { get; init; } = string.Empty;
        public string UserLastName { get; init; } = string.Empty;
        public string UserEmail { get; init; } = string.Empty;
        public string UserPhoneNumber { get; init; } = string.Empty;

        public long Id { get; init; }
        public string Name { get; init; } = string.Empty;
        public string? Description { get; init; }

        public string Type { get; init; } = string.Empty;
        public string Status { get; init; } = string.Empty;
        public string PayoutDestination { get; init; } = string.Empty;
        public int? RestartCount { get; init; }

        public MoneyDto TargetAmount { get; init; } = new(0, "NGN");
        public MoneyDto LockedAmount { get; init; } = new(0, "NGN");
        public MoneyDto AvailableAmount { get; init; } = new(0, "NGN");
        public MoneyDto TotalReleasedAmount { get; init; } = new(0, "NGN");
        public MoneyDto TotalWithdrawnAmount { get; init; } = new(0, "NGN");
        public MoneyDto FundedAmount { get; init; } = new(0, "NGN");
        public MoneyDto ResetAmount { get; init; } = new(0, "NGN");

        public DateTimeOffset? CompletedAt { get; init; }
        public DateTimeOffset? ClosedAt { get; init; }

        public DateTimeOffset CreatedAt { get; init; }
        public DateTimeOffset? ModifiedAt { get; init; }
        public bool IsDeleted { get; init; }
        public DateTimeOffset? DeletedAt { get; init; }
        public string? CreatedBy { get; init; }
        public string? ModifiedBy { get; init; }
        public string? DeletedBy { get; init; }

        public long CategoryId { get; init; }
        public long? BankAccountId { get; init; }

        public string? UtilityType { get; init; }
        public string? UtilityConfigJson { get; init; }

        public WalletCategoryDto? Category { get; init; }
        public BankAccountDto? BankAccount { get; init; }
    }

    public sealed class WalletCategoryDto
    {
        public long Id { get; init; }
        public string Name { get; init; } = string.Empty;
        public string? Icon { get; init; }
        public string WalletType { get; init; } = string.Empty;
    }

    public sealed class BankAccountDto
    {
        public long Id { get; init; }
        public string AccountNumber { get; init; } = string.Empty;
        public string AccountName { get; init; } = string.Empty;
        public string BankName { get; init; } = string.Empty;
        public string BankImageUrl { get; init; } = string.Empty;
    }
}