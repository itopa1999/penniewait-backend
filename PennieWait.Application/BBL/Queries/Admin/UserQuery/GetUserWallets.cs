using System.ComponentModel.DataAnnotations;
using System.Net;
using MediatR;
using Microsoft.EntityFrameworkCore;
using PennieWait.Application.Interfaces.Persistence;
using PennieWait.Domain.Entities;
using PennieWait.Domain.Enums;
using PennieWait.Shared.Common.Results;

namespace PennieWait.Application.BBL.Queries.Admin.UserQuery;

public sealed class GetUserWallets
{
    public sealed class Query : IRequest<BaseResult<BasePaginationResponse<UserWalletDto>>>
    {
        [Required]
        public string UserId { get; init; } = string.Empty;

        [Range(1, int.MaxValue)]
        public int Page { get; init; } = 1;

        [Range(1, 100)]
        public int PageSize { get; init; } = 20;

        public string? Search { get; init; }

        public WalletStatus? Status { get; init; }

        public DateTimeOffset? CreatedFrom { get; init; }

        public DateTimeOffset? CreatedTo { get; init; }
    }

    public sealed class Handler : IRequestHandler<Query, BaseResult<BasePaginationResponse<UserWalletDto>>>
    {
        private readonly IUnitOfWork _unitOfWork;

        public Handler(IUnitOfWork unitOfWork)
        {
            _unitOfWork = unitOfWork;
        }

        public async Task<BaseResult<BasePaginationResponse<UserWalletDto>>> Handle(
            Query request,
            CancellationToken cancellationToken)
        {
            bool userExists = await _unitOfWork.Query<User>()
                .AsNoTracking()
                .IgnoreQueryFilters()
                .AnyAsync(u => u.PublicId == request.UserId, cancellationToken);

            if (!userExists)
            {
                return new BaseResult<BasePaginationResponse<UserWalletDto>>
                (
                    HttpStatusCode.NotFound,
                    "User not found.",
                    null
                );
            }

            if (request.CreatedFrom.HasValue
                && request.CreatedTo.HasValue
                && request.CreatedFrom.Value > request.CreatedTo.Value)
            {
                return new BaseResult<BasePaginationResponse<UserWalletDto>>
                (
                    HttpStatusCode.BadRequest,
                    "CreatedFrom must be earlier than or equal to CreatedTo.",
                    null
                );
            }

            var page = request.Page < 1 ? 1 : request.Page;
            var pageSize = request.PageSize switch
            {
                < 1 => 20,
                > 100 => 100,
                _ => request.PageSize,
            };

            var baseQuery = _unitOfWork.Query<Wallet>()
                .AsNoTracking()
                .IgnoreQueryFilters()
                .Where(w => w.UserPublicId == request.UserId);

            if (!string.IsNullOrWhiteSpace(request.Search))
            {
                var term = request.Search.Trim().ToLower();
                var searchPattern = $"%{term}%";

                baseQuery = baseQuery.Where(w =>
                    EF.Functions.Like(w.Name, searchPattern) ||
                    (w.Description != null && EF.Functions.Like(w.Description, searchPattern)) ||
                    (w.User != null && (
                        (w.User.FirstName != null && EF.Functions.Like(w.User.FirstName, searchPattern)) ||
                        (w.User.LastName != null && EF.Functions.Like(w.User.LastName, searchPattern)) ||
                        (w.User.OtherNames != null && EF.Functions.Like(w.User.OtherNames, searchPattern)) ||
                        (w.User.Email != null && EF.Functions.Like(w.User.Email, searchPattern))
                    ))
                );
            }

            if (request.Status.HasValue)
            {
                baseQuery = baseQuery.Where(w => w.Status == request.Status.Value);
            }

            if (request.CreatedFrom.HasValue)
            {
                baseQuery = baseQuery.Where(w => w.CreatedAt >= request.CreatedFrom.Value);
            }

            if (request.CreatedTo.HasValue)
            {
                baseQuery = baseQuery.Where(w => w.CreatedAt <= request.CreatedTo.Value);
            }

            var totalCount = await baseQuery.CountAsync(cancellationToken);

            var wallets = await baseQuery
                .OrderByDescending(w => w.CreatedAt)
                .ThenBy(w => w.Id)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(w => new UserWalletDto
                {
                    Id = w.Id.ToString(),
                    Name = w.Name,
                    Description = w.Description,
                    Type = w.Type.ToString(),
                    Status = w.Status.ToString(),
                    PayoutDestination = w.PayoutDestination.ToString(),

                    LockedAmount = new UserWalletMoneyDto(w.LockedAmount.ToDecimal(), w.LockedAmount.Currency),
                    AvailableAmount = new UserWalletMoneyDto(w.AvailableAmount.ToDecimal(), w.AvailableAmount.Currency),

                    CreatedAt = w.CreatedAt,
                })
                .ToListAsync(cancellationToken);

            var totalPages = totalCount == 0
                ? 0
                : (int)Math.Ceiling(totalCount / (double)pageSize);

            return new BaseResult<BasePaginationResponse<UserWalletDto>>
            (
                HttpStatusCode.OK,
                "User wallets retrieved successfully.",
                new BasePaginationResponse<UserWalletDto>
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

public sealed record UserWalletMoneyDto(decimal Amount, string Currency);

public sealed record UserWalletDto
{
    public string Id { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string? Description { get; init; }
    public string Type { get; init; } = string.Empty;
    public string Status { get; init; } = string.Empty;
    public string PayoutDestination { get; init; } = string.Empty;

    public UserWalletMoneyDto LockedAmount { get; init; } = new(0, "NGN");
    public UserWalletMoneyDto AvailableAmount { get; init; } = new(0, "NGN");

    public DateTimeOffset CreatedAt { get; init; }
}