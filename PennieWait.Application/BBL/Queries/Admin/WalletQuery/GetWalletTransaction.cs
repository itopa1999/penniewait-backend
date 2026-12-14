using System.ComponentModel.DataAnnotations;
using System.Net;
using MediatR;
using Microsoft.EntityFrameworkCore;
using PennieWait.Application.Interfaces.Persistence;
using PennieWait.Domain.Entities;
using PennieWait.Domain.Enums;
using PennieWait.Shared.Common.Results;

namespace PennieWait.Application.BBL.Queries.Admin.WalletQuery;

public sealed class GetWalletTransaction
{
    public sealed class Query : IRequest<BaseResult<BasePaginationResponse<WalletTransactionDto>>>
    {
        [Required]
        public long WalletId { get; init; }

        [Range(1, int.MaxValue)]
        public int Page { get; init; } = 1;

        [Range(1, 100)]
        public int PageSize { get; init; } = 20;
        
        public string? Reference { get; init; }

        public TransactionType? Type { get; init; }

        public TransactionStatus? Status { get; init; }
    }

    public sealed record WalletMoneyDto(decimal Amount, string Currency);

    public sealed record WalletTransactionDto
    {
        public string Id { get; init; } = string.Empty;
        public long? WalletId { get; init; }
        public string? Title { get; init; }

        public WalletMoneyDto Amount { get; init; } = new(0, "NGN");

        public string Type { get; init; } = string.Empty;
        public string Status { get; init; } = string.Empty;

        public string? FailureReason { get; init; }
        public string? Reference { get; init; }
        public DateTimeOffset? CompletedAt { get; init; }

        public DateTimeOffset CreatedAt { get; init; }
    }

    public sealed class Handler : IRequestHandler<Query, BaseResult<BasePaginationResponse<WalletTransactionDto>>>
    {
        private readonly IUnitOfWork _unitOfWork;

        public Handler(IUnitOfWork unitOfWork)
        {
            _unitOfWork = unitOfWork;
        }

        public async Task<BaseResult<BasePaginationResponse<WalletTransactionDto>>> Handle(
            Query request,
            CancellationToken cancellationToken)
        {
            bool walletExists = await _unitOfWork.Query<Wallet>()
                .AsNoTracking()
                .IgnoreQueryFilters()
                .AnyAsync(w => w.Id == request.WalletId, cancellationToken);

            if (!walletExists)
            {
                return new BaseResult<BasePaginationResponse<WalletTransactionDto>>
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

            var baseQuery = _unitOfWork.Query<Transaction>()
                .AsNoTracking()
                .IgnoreQueryFilters()
                .Where(t => t.WalletId == request.WalletId);

            if (!string.IsNullOrWhiteSpace(request.Reference))
            {
                var referenceTerm = request.Reference.Trim().ToLower();
                baseQuery = baseQuery.Where(t => t.Reference != null && t.Reference.ToLower().Contains(referenceTerm));
            }

            if (request.Type.HasValue)
            {
                baseQuery = baseQuery.Where(t => t.Type == request.Type.Value);
            }

            if (request.Status.HasValue)
            {
                baseQuery = baseQuery.Where(t => t.Status == request.Status.Value);
            }

            var totalCount = await baseQuery.CountAsync(cancellationToken);

            var transactions = await baseQuery
                .OrderByDescending(t => t.CreatedAt)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(t => new WalletTransactionDto
                {
                    Id = t.Id.ToString(),
                    WalletId = t.WalletId,
                    Title = t.Title,
                    Reference = t.Reference,
                    Type = t.Type.ToString(),
                    Status = t.Status.ToString(),
                    FailureReason = t.FailureReason,
                    CompletedAt = t.CompletedAt,
                    Amount = new WalletMoneyDto(t.Amount.ToDecimal(), t.Amount.Currency),
                    CreatedAt = t.CreatedAt
                })
                .ToListAsync(cancellationToken);

            var totalPages = totalCount == 0
                ? 0
                : (int)Math.Ceiling(totalCount / (double)pageSize);

            return new BaseResult<BasePaginationResponse<WalletTransactionDto>>
            (
                HttpStatusCode.OK,
                "Wallet transactions retrieved successfully.",
                new BasePaginationResponse<WalletTransactionDto>
                {
                    Page = page,
                    PageSize = pageSize,
                    TotalCount = totalCount,
                    TotalPages = totalPages,
                    Items = transactions,
                }
            );
        }
    }
}