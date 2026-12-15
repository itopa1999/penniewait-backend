using System.ComponentModel.DataAnnotations;
using System.Net;
using MediatR;
using Microsoft.EntityFrameworkCore;
using PennieWait.Application.Interfaces.Persistence;
using PennieWait.Domain.Entities;
using PennieWait.Domain.Enums;
using PennieWait.Shared.Common.Results;

namespace PennieWait.Application.BBL.Queries.Admin.TransactionQuery;

public sealed class GetTransactions
{
    public sealed class Query : IRequest<BaseResult<BasePaginationResponse<GetTransactionsDto>>>
    {
        [Range(1, int.MaxValue)]
        public int Page { get; init; } = 1;

        [Range(1, 100)]
        public int PageSize { get; init; } = 20;

        public TransactionType? Type { get; set; }

        public TransactionStatus? Status { get; set; }

        public PaymentProvider? Provider { get; set; }

        public DateTimeOffset? FromDate { get; set; }

        public DateTimeOffset? ToDate { get; set; }

        [MaxLength(100)]
        public string? Search { get; set; }
    }

    public sealed class Handler : IRequestHandler<Query, BaseResult<BasePaginationResponse<GetTransactionsDto>>>
    {
        private readonly IUnitOfWork _unitOfWork;

        public Handler(IUnitOfWork unitOfWork)
        {
            _unitOfWork = unitOfWork;
        }

        public async Task<BaseResult<BasePaginationResponse<GetTransactionsDto>>> Handle(
            Query request,
            CancellationToken cancellationToken)
        {
            var query = _unitOfWork.Query<Transaction>()
                .AsNoTracking()
                .IgnoreQueryFilters()
                .AsQueryable();

            if (request.Type.HasValue)
                query = query.Where(t => t.Type == request.Type.Value);

            if (request.Status.HasValue)
                query = query.Where(t => t.Status == request.Status.Value);

            if (request.Provider.HasValue)
                query = query.Where(t => t.Provider == request.Provider.Value);

            if (request.FromDate.HasValue)
                query = query.Where(t => t.CreatedAt >= request.FromDate.Value);

            if (request.ToDate.HasValue)
                query = query.Where(t => t.CreatedAt <= request.ToDate.Value);

            if (!string.IsNullOrWhiteSpace(request.Search))
            {
                var search = request.Search.Trim();
                query = query.Where(t =>
                    (t.Reference != null && t.Reference.Contains(search)) ||
                    (t.Title != null && t.Title.Contains(search)) ||
                    t.UserPublicId.Contains(search));
            }

            var totalCount = await query.CountAsync(cancellationToken);

            var rows = await query
                .OrderByDescending(t => t.CreatedAt)
                .Skip((request.Page - 1) * request.PageSize)
                .Take(request.PageSize)
                .Select(t => new GetTransactionsDto
                {
                    Id = t.Id,
                    Title = t.Title,
                    Provider = t.Provider.HasValue
                        ? t.Provider.Value.ToString()
                        : null,
                    Amount = t.Amount.ToDecimal(),
                    Currency = t.Amount.Currency,
                    Type = t.Type.ToString(),
                    Status = t.Status.ToString(),
                    Reference = t.Reference,
                })
                .ToListAsync(cancellationToken);

            var response = new BasePaginationResponse<GetTransactionsDto>
            {
                Items = rows,
                TotalCount = totalCount,
                Page = request.Page,
                PageSize = request.PageSize,
                TotalPages = request.PageSize > 0
                    ? (int)Math.Ceiling((double)totalCount / request.PageSize)
                    : 0
            };

            return new BaseResult<BasePaginationResponse<GetTransactionsDto>>(
                HttpStatusCode.OK,
                "Transactions retrieved successfully.",
                response);
        }
    }
}

public sealed class GetTransactionsDto
{
    public long Id { get; init; }
    public string? Title { get; init; }
    public string? Provider { get; init; }
    public decimal Amount { get; init; }
    public string Currency { get; init; } = string.Empty;
    public string Type { get; init; } = string.Empty;
    public string Status { get; init; } = string.Empty;
    public string? Reference { get; init; }

}