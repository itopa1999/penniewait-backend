using System.ComponentModel.DataAnnotations;
using System.Net;
using MediatR;
using Microsoft.EntityFrameworkCore;
using PennieWait.Application.Interfaces.Persistence;
using PennieWait.Domain.Entities;
using PennieWait.Domain.Enums;
using PennieWait.Shared.Common.Results;

namespace PennieWait.Application.BBL.Queries.Admin.UserQuery;

public sealed class GetUsers
{
    public sealed class Query : IRequest<BaseResult<BasePaginationResponse<UserListItemDto>>>
    {
        [Range(1, int.MaxValue)]
        public int Page { get; init; } = 1;

        [Range(1, 100)]
        public int PageSize { get; init; } = 20;

        public string? Search { get; init; }

        public UserAccountStatus? Status { get; init; }

        public OnboardingStage? OnboardingStage { get; init; }
    }

    public sealed class UserListItemDto
    {
        public long Id { get; init; }
        public string PublicId { get; init; } = string.Empty;
        public string FirstName { get; init; } = string.Empty;
        public string? OtherNames { get; init; }
        public string LastName { get; init; } = string.Empty;
        public string FullName { get; init; } = string.Empty;
        public string? Email { get; init; }
        public string? PhoneNumber { get; init; }
        public string UserAccountStatus { get; init; } = string.Empty;
        public string? OnboardingStage { get; init; }
        public DateTimeOffset CreatedAt { get; init; }
    }

    public sealed class Handler
        : IRequestHandler<Query, BaseResult<BasePaginationResponse<UserListItemDto>>>
    {
        private readonly IUnitOfWork _unitOfWork;

        public Handler(IUnitOfWork unitOfWork)
        {
            _unitOfWork = unitOfWork;
        }

        public async Task<BaseResult<BasePaginationResponse<UserListItemDto>>> Handle(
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

            var query = _unitOfWork.Query<User>()
                .AsNoTracking()
                .IgnoreQueryFilters();

            if (!string.IsNullOrWhiteSpace(request.Search))
            {
                var term = request.Search.Trim().ToLower();

                query = query.Where(u =>
                    (u.FirstName != null && u.FirstName.ToLower().Contains(term)) ||
                    (u.LastName != null && u.LastName.ToLower().Contains(term)) ||
                    (u.OtherNames != null && u.OtherNames.ToLower().Contains(term)) ||
                    (u.Email != null && u.Email.ToLower().Contains(term)) ||
                    (u.PhoneNumber != null && u.PhoneNumber.ToLower().Contains(term)) ||
                    (u.PublicId != null && u.PublicId.ToLower().Contains(term))
                );
            }

            if (request.OnboardingStage.HasValue)
            {
                query = query.Where(u => u.OnboardingStage == request.OnboardingStage.Value);
            }

            if (request.Status.HasValue)
            {
                query = query.Where(u => u.AccountStatus == request.Status.Value);
            }

            var totalCount = await query.CountAsync(cancellationToken);

            var rawUsers = await query
                .OrderByDescending(u => u.CreatedAt)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(u => new
                {
                    u.Id,
                    u.PublicId,
                    u.FirstName,
                    u.OtherNames,
                    u.LastName,
                    u.Email,
                    u.PhoneNumber,
                    u.AccountStatus,
                    u.OnboardingStage,
                    u.CreatedAt
                })
                .ToListAsync(cancellationToken);

            var userListItems = rawUsers.Select(u => new UserListItemDto
            {
                Id = u.Id,
                PublicId = u.PublicId,
                FullName = string.Join(
                    " ",
                    new[] { u.FirstName, u.OtherNames, u.LastName }
                        .Where(value => !string.IsNullOrWhiteSpace(value))),
                FirstName = u.FirstName ?? string.Empty,
                LastName = u.LastName ?? string.Empty,
                OtherNames = u.OtherNames,
                Email = u.Email,
                PhoneNumber = u.PhoneNumber,
                UserAccountStatus = u.AccountStatus.ToString(),
                OnboardingStage = u.OnboardingStage.ToString(),
                CreatedAt = u.CreatedAt,
            }).ToList();

            var totalPages = totalCount == 0
                ? 0
                : (int)Math.Ceiling(totalCount / (double)pageSize);

            return new BaseResult<BasePaginationResponse<UserListItemDto>>(
                HttpStatusCode.OK,
                "Users retrieved successfully.",
                new BasePaginationResponse<UserListItemDto>
                {
                    Page = page,
                    PageSize = pageSize,
                    TotalCount = totalCount,
                    TotalPages = totalPages,
                    Items = userListItems,
                });
        }
    }
}