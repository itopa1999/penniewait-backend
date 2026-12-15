using System.ComponentModel.DataAnnotations;
using System.Net;
using MediatR;
using Microsoft.EntityFrameworkCore;
using PennieWait.Application.Interfaces.Persistence;
using PennieWait.Domain.Entities;
using PennieWait.Domain.Enums;
using PennieWait.Shared.Common.Results;

namespace PennieWait.Application.BBL.Queries.Admin.WalletCategoryQuery;

public sealed class GetCategory
{
    public sealed class Query : IRequest<BaseResult<BasePaginationResponse<WalletCategoryDto>>>
    {
        [Range(1, int.MaxValue)]
        public int Page { get; init; } = 1;
        [Range(1, 100)]
        public int PageSize { get; init; } = 20;
        public WalletType? WalletType { get; init; }
    }

    public sealed class WalletCategoryDto
    {
        public long Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string? Icon { get; set; }
        public string WalletType { get; set; } = string.Empty;
    }

    public sealed class Handler : IRequestHandler<Query, BaseResult<BasePaginationResponse<WalletCategoryDto>>>
    {
        private readonly IUnitOfWork _unitOfWork;

        public Handler(IUnitOfWork unitOfWork)
        {
            _unitOfWork = unitOfWork;
        }

        public async Task<BaseResult<BasePaginationResponse<WalletCategoryDto>>> Handle(
            Query request,
            CancellationToken cancellationToken)
        {
            var query = _unitOfWork.Query<WalletCategory>()
                .AsNoTracking()
                .IgnoreQueryFilters()
                .AsQueryable();

            if (request.WalletType.HasValue)
                query = query.Where(t => t.WalletType == request.WalletType.Value);

            var totalCount = await query.CountAsync(cancellationToken);

            var rows = await query
                .OrderBy(b => b.Name)
                .Skip((request.Page - 1) * request.PageSize)
                .Take(request.PageSize)
                .Select(b => new WalletCategoryDto
                {
                    Id = b.Id,
                    Name = b.Name,
                    Icon = b.Icon,
                    WalletType = b.WalletType.ToString()
                })
                .ToListAsync(cancellationToken);

            var response = new BasePaginationResponse<WalletCategoryDto>
            {
                Items = rows,
                TotalCount = totalCount,
                Page = request.Page,
                PageSize = request.PageSize,
                TotalPages = request.PageSize > 0
                    ? (int)Math.Ceiling((double)totalCount / request.PageSize)
                    : 0
            };

            return new BaseResult<BasePaginationResponse<WalletCategoryDto>>(
                HttpStatusCode.OK,
                "Categories retrieved successfully.",
                response);
        }
    }
}
