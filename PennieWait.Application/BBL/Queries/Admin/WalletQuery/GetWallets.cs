using System.ComponentModel.DataAnnotations;
using System.Net;
using MediatR;
using Microsoft.EntityFrameworkCore;
using PennieWait.Application.Interfaces.Persistence;
using PennieWait.Domain.Entities;
using PennieWait.Domain.Enums;
using PennieWait.Shared.Common.Results;

namespace PennieWait.Application.BBL.Queries.Admin.WalletQuery;

public sealed class GetWallets
{
    public sealed class Query : IRequest<BaseResult<BasePaginationResponse<GetWalletsDto>>>
    {
        [Range(1, int.MaxValue)]
        public int Page { get; init; } = 1;

        [Range(1, 100)]
        public int PageSize { get; init; } = 20;

        public string? Search { get; init; }

        public WalletStatus? Status { get; init; }
        public WalletType? Type { get; init; }
    }

    public sealed record UserWalletMoneyDto(decimal Amount, string Currency);

    public sealed class GetWalletsDto
    {
        public string Id { get; init; } = string.Empty;
        public string Name { get; init; } = string.Empty;
        public string Type { get; init; } = string.Empty;
        public string Status { get; init; } = string.Empty;
        public string PayoutDestination { get; init; } = string.Empty;
        public UserWalletMoneyDto LockedAmount { get; init; } = new(0, "NGN");
        public UserWalletMoneyDto AvailableAmount { get; init; } = new(0, "NGN");
        public string UserPublicId { get; init; } = string.Empty;
        public string UserFullName { get; init; } = string.Empty;
    }

    public sealed class Handler : IRequestHandler<Query, BaseResult<BasePaginationResponse<GetWalletsDto>>>
    {
        private readonly IUnitOfWork _unitOfWork;
        public Handler(IUnitOfWork unitOfWork)
        {
            _unitOfWork = unitOfWork;
        }

        public async Task<BaseResult<BasePaginationResponse<GetWalletsDto>>> Handle(
            Query request,
            CancellationToken cancellationToken)
        {

            var page = request.Page < 1 ? 1 : request.Page;
            var pageSize = request.PageSize switch
            {
                < 1 => 20,
                > 100 => 100,
                _ => request.PageSize,
            };

            var baseQuery = _unitOfWork.Query<Wallet>()
                .AsNoTracking()
                .Include(w => w.User)
                .IgnoreQueryFilters();

            if (!string.IsNullOrWhiteSpace(request.Search))
            {
                var term = request.Search.Trim().ToLower();
                baseQuery = baseQuery.Where(w => w.Name.ToLower().Contains(term));
            }

            if (request.Status.HasValue)
            {
                baseQuery = baseQuery.Where(w => w.Status == request.Status.Value);
            }

            if (request.Type.HasValue)
            {
                baseQuery = baseQuery.Where(w => w.Type == request.Type.Value);
            }

            var totalCount = await baseQuery.CountAsync(cancellationToken);

            var wallets = await baseQuery
                .OrderByDescending(w => w.CreatedAt)
                .ThenBy(w => w.Id)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(w => new GetWalletsDto
                {
                    Id = w.Id.ToString(),
                    Name = w.Name,
                    Type = w.Type.ToString(),
                    Status = w.Status.ToString(),
                    PayoutDestination = w.PayoutDestination.ToString(),
                    LockedAmount = new UserWalletMoneyDto(w.LockedAmount.ToDecimal(), w.LockedAmount.Currency),
                    AvailableAmount = new UserWalletMoneyDto(w.AvailableAmount.ToDecimal(), w.AvailableAmount.Currency),
                    UserPublicId = w.UserPublicId,
                    UserFullName = w.User != null
                        ? $"{w.User.FirstName} {w.User.LastName}".Trim()
                        : string.Empty,
                })
                .ToListAsync(cancellationToken);

            var totalPages = totalCount == 0
                ? 0
                : (int)Math.Ceiling(totalCount / (double)pageSize);

            return new BaseResult<BasePaginationResponse<GetWalletsDto>>
            (
                HttpStatusCode.OK,
                "User wallets retrieved successfully.",
                new BasePaginationResponse<GetWalletsDto>
                {
                    Page = page,
                    PageSize = pageSize,
                    TotalCount = totalCount,
                    TotalPages = totalPages,
                    Items = wallets,
                }
            );
        }

    }

}

