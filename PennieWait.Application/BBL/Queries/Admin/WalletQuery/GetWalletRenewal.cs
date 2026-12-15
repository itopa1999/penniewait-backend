using System.ComponentModel.DataAnnotations;
using System.Net;
using MediatR;
using Microsoft.EntityFrameworkCore;
using PennieWait.Application.Interfaces.Persistence;
using PennieWait.Domain.Entities;
using PennieWait.Domain.Enums;
using PennieWait.Shared.Common.Results;

namespace PennieWait.Application.BBL.Queries.Admin.WalletQuery;

public sealed class GetWalletRenewal
{
    public sealed class Query : IRequest<BaseResult<WalletRenewalDto>>
    {
        [Required]
        public long WalletId { get; init; }
    }

    public sealed class WalletRenewalDto
    {
        public long WalletId { get; init; }
        public bool HasPolicy { get; init; }
        public RenewalPolicyDto? Policy { get; init; }
        public RenewalSummaryDto Summary { get; init; } = new();
        public List<RenewalEventDto> Events { get; init; } = new();
    }

    public sealed class RenewalPolicyDto
    {
        public long Id { get; init; }
        public bool IsEnabled { get; init; }
        public string Status { get; init; } = string.Empty;
        public string TriggerType { get; init; } = string.Empty;
        public decimal TriggerAmount { get; init; }
        public string Currency { get; init; } = string.Empty;
        public string RefillAmountType { get; init; } = string.Empty;
        public decimal RefillAmount { get; init; }
        public decimal MinMainBalance { get; init; }
        public int? MaxRenewals { get; init; }
        public int RenewalsCount { get; init; }
        public bool RefillUntilMainBalanceExhausted { get; init; }
        public DateTimeOffset CreatedAt { get; init; }
        public DateTimeOffset? UpdatedAt { get; init; }
    }

    public sealed class RenewalSummaryDto
    {
        public int TotalEvents { get; init; }
        public int SucceededCount { get; init; }
        public int FailedCount { get; init; }
        public int SkippedCount { get; init; }
        public decimal TotalRefilledAmount { get; init; }
        public DateTimeOffset? LastRenewalAt { get; init; }
        public string LastRenewalDisplay { get; init; } = string.Empty;
    }

    public sealed class RenewalEventDto
    {
        public long Id { get; init; }
        public DateTimeOffset OccurredAt { get; init; }
        public string OccurredAtDisplay { get; init; } = string.Empty;
        public string Result { get; init; } = string.Empty;
        public string? Reason { get; init; }
        public decimal Amount { get; init; }
        public string Currency { get; init; } = string.Empty;
        public long? TransactionId { get; init; }
    }

    public sealed class Handler : IRequestHandler<Query, BaseResult<WalletRenewalDto>>
    {
        private readonly IUnitOfWork _unitOfWork;

        public Handler(IUnitOfWork unitOfWork)
        {
            _unitOfWork = unitOfWork;
        }

        public async Task<BaseResult<WalletRenewalDto>> Handle(
            Query request,
            CancellationToken cancellationToken)
        {
            if (request.WalletId <= 0)
            {
                return new BaseResult<WalletRenewalDto>(
                    HttpStatusCode.BadRequest,
                    "Invalid wallet ID.");
            }

            var walletExists = await _unitOfWork.Query<Wallet>()
                .AsNoTracking()
                .IgnoreQueryFilters()
                .AnyAsync(w => w.Id == request.WalletId && w.Type == WalletType.Scheduled, cancellationToken);

            if (!walletExists)
            {
                return new BaseResult<WalletRenewalDto>(
                    HttpStatusCode.NotFound,
                    "Wallet not found.");
            }

            var policy = await _unitOfWork.Query<RenewalPolicy>()
                .AsNoTracking()
                .Where(p => p.WalletId == request.WalletId)
                .Select(p => new
                {
                    p.Id,
                    p.IsEnabled,
                    p.Status,
                    p.TriggerType,
                    p.TriggerAmount,
                    p.RefillAmountType,
                    p.RefillAmount,
                    p.MinMainBalance,
                    p.MaxRenewals,
                    p.RenewalsCount,
                    p.RefillUntilMainBalanceExhausted,
                    p.CreatedAt,
                    p.ModifiedAt
                })
                .FirstOrDefaultAsync(cancellationToken);

            var eventRows = await _unitOfWork.Query<RenewalEvent>()
                .AsNoTracking()
                .Where(e => e.WalletId == request.WalletId)
                .OrderByDescending(e => e.OccurredAt)
                .Select(e => new
                {
                    e.Id,
                    e.OccurredAt,
                    e.Result,
                    e.Reason,
                    e.Amount,
                    e.TransactionId
                })
                .ToListAsync(cancellationToken);

            var events = eventRows
                .Select(e => new RenewalEventDto
                {
                    Id = e.Id,
                    OccurredAt = e.OccurredAt,
                    OccurredAtDisplay = FormatDateDisplay(e.OccurredAt),
                    Result = e.Result.ToString(),
                    Reason = e.Reason,
                    Amount = e.Amount.ToDecimal(),
                    Currency = e.Amount.Currency,
                    TransactionId = e.TransactionId
                })
                .ToList();

            var succeeded = events.Count(e => e.Result == RenewalResult.Succeeded.ToString());
            var failed = events.Count(e => e.Result == RenewalResult.Failed.ToString());
            var skipped = events.Count(e => e.Result == RenewalResult.Skipped.ToString());

            var totalRefilled = events
                .Where(e => e.Result == RenewalResult.Succeeded.ToString())
                .Sum(e => e.Amount);

            var lastSuccessful = events
                .Where(e => e.Result == RenewalResult.Succeeded.ToString())
                .OrderByDescending(e => e.OccurredAt)
                .FirstOrDefault();

            var response = new WalletRenewalDto
            {
                WalletId = request.WalletId,
                HasPolicy = policy != null,
                Policy = policy == null
                    ? null
                    : new RenewalPolicyDto
                    {
                        Id = policy.Id,
                        IsEnabled = policy.IsEnabled,
                        Status = policy.Status.ToString(),
                        TriggerType = policy.TriggerType.ToString(),
                        TriggerAmount = policy.TriggerAmount.ToDecimal(),
                        Currency = policy.TriggerAmount.Currency,
                        RefillAmountType = policy.RefillAmountType.ToString(),
                        RefillAmount = policy.RefillAmount.ToDecimal(),
                        MinMainBalance = policy.MinMainBalance.ToDecimal(),
                        MaxRenewals = policy.MaxRenewals,
                        RenewalsCount = policy.RenewalsCount,
                        RefillUntilMainBalanceExhausted = policy.RefillUntilMainBalanceExhausted,
                        CreatedAt = policy.CreatedAt,
                        UpdatedAt = policy.ModifiedAt
                    },
                Summary = new RenewalSummaryDto
                {
                    TotalEvents = events.Count,
                    SucceededCount = succeeded,
                    FailedCount = failed,
                    SkippedCount = skipped,
                    TotalRefilledAmount = totalRefilled,
                    LastRenewalAt = lastSuccessful?.OccurredAt,
                    LastRenewalDisplay = lastSuccessful != null
                        ? FormatDateDisplay(lastSuccessful.OccurredAt)
                        : "No renewals yet"
                },
                Events = events
            };

            return new BaseResult<WalletRenewalDto>(
                HttpStatusCode.OK,
                "Wallet renewal details retrieved successfully.",
                response);
        }

        private static string FormatDateDisplay(DateTimeOffset date)
        {
            return date.ToString("MMM d, yyyy h:mm tt");
        }
    }
}