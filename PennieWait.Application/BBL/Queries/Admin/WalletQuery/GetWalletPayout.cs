using System.ComponentModel.DataAnnotations;
using System.Net;
using MediatR;
using Microsoft.EntityFrameworkCore;
using PennieWait.Application.Interfaces.Persistence;
using PennieWait.Domain.Entities;
using PennieWait.Domain.Enums;
using PennieWait.Shared.Common.Results;

namespace PennieWait.Application.BBL.Queries.Admin.WalletQuery;

public sealed class GetWalletPayout
{
    public sealed class Query : IRequest<BaseResult<BasePaginationResponse<WalletPayoutDto>>>
    {
        [Required]
        public long WalletId { get; init; }

        [Range(1, int.MaxValue)]
        public int Page { get; init; } = 1;

        [Range(1, 100)]
        public int PageSize { get; init; } = 20;

        public PayoutStatus? Status { get; init; }
        public string? Reference { get; init; }
        public PayoutDestination? Destination { get; init; }
    }

    public sealed record WalletMoneyDto(decimal Amount, string Currency);

    public sealed record WalletPayoutDto
    {
        public string Id { get; init; } = string.Empty;
        public string UserPublicId { get; init; } = string.Empty;
        public long WalletId { get; init; }
        public long? BankAccountId { get; init; }

        public string Destination { get; init; } = string.Empty;
        public string Status { get; init; } = string.Empty;

        public WalletMoneyDto Amount { get; init; } = new(0, "NGN");
        public WalletMoneyDto Fee { get; init; } = new(0, "NGN");
        public WalletMoneyDto NetAmount { get; init; } = new(0, "NGN");

        public string Reference { get; init; } = string.Empty;
        public string? Provider { get; init; }
        public string? ProviderReference { get; init; }

        public DateTimeOffset? InitiatedAt { get; init; }
        public DateTimeOffset? CompletedAt { get; init; }
        public DateTimeOffset? FailedAt { get; init; }
        public DateTimeOffset? MainCreditedAt { get; init; }

        public int FailedAttempts { get; init; }
        public string? FailureReason { get; init; }

        public DateTimeOffset CreatedAt { get; init; }
    }

    public sealed class Handler : IRequestHandler<Query, BaseResult<BasePaginationResponse<WalletPayoutDto>>>
    {
        private readonly IUnitOfWork _unitOfWork;

        public Handler(IUnitOfWork unitOfWork)
        {
            _unitOfWork = unitOfWork;
        }

        public async Task<BaseResult<BasePaginationResponse<WalletPayoutDto>>> Handle(
            Query request,
            CancellationToken cancellationToken)
        {
            bool walletExists = await _unitOfWork.Query<Wallet>()
                .AsNoTracking()
                .IgnoreQueryFilters()
                .AnyAsync(w => w.Id == request.WalletId, cancellationToken);

            if (!walletExists)
            {
                return new BaseResult<BasePaginationResponse<WalletPayoutDto>>
                (
                    HttpStatusCode.NotFound,
                    "Wallet not found.",
                    null
                );
            }

            var page = request.Page < 1 ? 1 : request.Page;
            var pageSize = request.PageSize switch
            {
                < 1 => 20,
                > 100 => 100,
                _ => request.PageSize
            };

            var baseQuery = _unitOfWork.Query<Payout>()
                .AsNoTracking()
                .IgnoreQueryFilters()
                .Where(p => p.WalletId == request.WalletId);

            if (!string.IsNullOrWhiteSpace(request.Reference))
            {
                var referenceTerm = request.Reference.Trim().ToLower();
                baseQuery = baseQuery.Where(p => p.Reference != null && p.Reference.ToLower().Contains(referenceTerm));
            }

            if (request.Status.HasValue)
            {
                baseQuery = baseQuery.Where(p => p.Status == request.Status.Value);
            }

            if (request.Destination.HasValue)
            {
                baseQuery = baseQuery.Where(p => p.Destination == request.Destination.Value);
            }

            var totalCount = await baseQuery.CountAsync(cancellationToken);

            var payouts = await baseQuery
                .OrderByDescending(p => p.CreatedAt)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(p => new WalletPayoutDto
                {
                    Id = p.Id.ToString(),
                    UserPublicId = p.UserPublicId,
                    WalletId = p.WalletId,
                    BankAccountId = p.BankAccountId,
                    Destination = p.Destination.ToString(),
                    Status = p.Status.ToString(),
                    Amount = new WalletMoneyDto(p.Amount.ToDecimal(), p.Amount.Currency),
                    Fee = new WalletMoneyDto(p.Fee.ToDecimal(), p.Fee.Currency),
                    NetAmount = new WalletMoneyDto(p.NetAmount.ToDecimal(), p.NetAmount.Currency),
                    Reference = p.Reference,
                    Provider = p.Provider,
                    ProviderReference = p.ProviderReference,
                    InitiatedAt = p.InitiatedAt,
                    CompletedAt = p.CompletedAt,
                    FailedAt = p.FailedAt,
                    MainCreditedAt = p.MainCreditedAt,
                    FailedAttempts = p.FailedAttempts,
                    FailureReason = p.FailureReason,
                    CreatedAt = p.CreatedAt
                })
                .ToListAsync(cancellationToken);

            var totalPages = totalCount == 0
                ? 0
                : (int)Math.Ceiling(totalCount / (double)pageSize);

            return new BaseResult<BasePaginationResponse<WalletPayoutDto>>
            (
                HttpStatusCode.OK,
                "Wallet payouts retrieved successfully.",
                new BasePaginationResponse<WalletPayoutDto>
                {
                    Page = page,
                    PageSize = pageSize,
                    TotalCount = totalCount,
                    TotalPages = totalPages,
                    Items = payouts,
                }
            );
        }
    }
}