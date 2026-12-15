using System.ComponentModel.DataAnnotations;
using System.Net;
using MediatR;
using Microsoft.EntityFrameworkCore;
using PennieWait.Application.Interfaces.Persistence;
using PennieWait.Domain.Entities;
using PennieWait.Domain.Enums;
using PennieWait.Shared.Common.Results;

namespace PennieWait.Application.BBL.Queries.Admin.WalletTemplateQuery;

public sealed class GetWalletTemplates
{
    public sealed class Query : IRequest<BaseResult<BasePaginationResponse<WalletTemplateDto>>>
    {
        [Range(1, int.MaxValue)]
        public int Page { get; init; } = 1;

        [Range(1, 100)]
        public int PageSize { get; init; } = 20;

        [MaxLength(100)]
        public string? Search { get; init; }

        public WalletType? WalletType { get; init; }
    }

    public sealed class WalletTemplateDto
    {
        public long Id { get; init; }
        public string Name { get; init; } = string.Empty;
        public string Description { get; init; } = string.Empty;
        public long CategoryId { get; init; }
        public string? CategoryName { get; init; }
        public string WalletType { get; init; } = string.Empty;
    }

    public sealed class Handler : IRequestHandler<Query, BaseResult<BasePaginationResponse<WalletTemplateDto>>>
    {
        private readonly IUnitOfWork _unitOfWork;

        public Handler(IUnitOfWork unitOfWork)
        {
            _unitOfWork = unitOfWork;
        }

        public async Task<BaseResult<BasePaginationResponse<WalletTemplateDto>>> Handle(
            Query request,
            CancellationToken cancellationToken)
        {
            var query = _unitOfWork.Query<WalletTemplate>()
                .AsNoTracking()
                .IgnoreQueryFilters()
                .AsQueryable();

            if (request.WalletType.HasValue)
                query = query.Where(t => t.WalletType == request.WalletType.Value);

            if (!string.IsNullOrWhiteSpace(request.Search))
            {
                var search = request.Search.Trim();
                query = query.Where(t =>
                    t.Name.Contains(search) ||
                    t.Description.Contains(search) ||
                    t.IconName.Contains(search));
            }

            var totalCount = await query.CountAsync(cancellationToken);

            var rows = await query
                .OrderBy(t => t.SortOrder)
                .ThenBy(t => t.Name)
                .Skip((request.Page - 1) * request.PageSize)
                .Take(request.PageSize)
                .Select(t => new
                {
                    t.Id,
                    t.Name,
                    t.Description,
                    t.CategoryId,
                    CategoryName = t.Category == null ? null : t.Category.Name,
                    t.WalletType
                })
                .ToListAsync(cancellationToken);

            var items = rows
                .Select(t => new WalletTemplateDto
                {
                    Id = t.Id,
                    Name = t.Name,
                    Description = t.Description,
                    CategoryId = t.CategoryId,
                    CategoryName = t.CategoryName,
                    WalletType = t.WalletType?.ToString(),
                })
                .ToList();

            var response = new BasePaginationResponse<WalletTemplateDto>
            {
                Items = items,
                TotalCount = totalCount,
                Page = request.Page,
                PageSize = request.PageSize,
                TotalPages = request.PageSize > 0
                    ? (int)Math.Ceiling((double)totalCount / request.PageSize)
                    : 0
            };

            return new BaseResult<BasePaginationResponse<WalletTemplateDto>>(
                HttpStatusCode.OK,
                "Wallet templates retrieved successfully.",
                response);
        }
    }
}