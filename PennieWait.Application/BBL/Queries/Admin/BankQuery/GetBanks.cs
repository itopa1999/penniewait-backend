using System.ComponentModel.DataAnnotations;
using System.Net;
using MediatR;
using Microsoft.EntityFrameworkCore;
using PennieWait.Application.Interfaces.Persistence;
using PennieWait.Domain.Entities;
using PennieWait.Shared.Common.Results;

namespace PennieWait.Application.BBL.Queries.Admin.BankQuery;

public sealed class GetBanks
{
    public sealed class Query : IRequest<BaseResult<BasePaginationResponse<GetBanksDto>>>
    {
        [Range(1, int.MaxValue)]
        public int Page { get; init; } = 1;

        [Range(1, 100)]
        public int PageSize { get; init; } = 20;

        [MaxLength(100)]
        public string? Search { get; init; }

        public bool? IsActive { get; init; }
    }

    public sealed class Handler : IRequestHandler<Query, BaseResult<BasePaginationResponse<GetBanksDto>>>
    {
        private readonly IUnitOfWork _unitOfWork;

        public Handler(IUnitOfWork unitOfWork)
        {
            _unitOfWork = unitOfWork;
        }

        public async Task<BaseResult<BasePaginationResponse<GetBanksDto>>> Handle(
            Query request,
            CancellationToken cancellationToken)
        {
            var query = _unitOfWork.Query<Bank>()
                .AsNoTracking()
                .IgnoreQueryFilters()
                .AsQueryable();

            if (request.IsActive.HasValue)
                query = query.Where(b => b.IsActive == request.IsActive.Value);

            if (!string.IsNullOrWhiteSpace(request.Search))
            {
                var search = request.Search.Trim();
                query = query.Where(b =>
                    b.Name.Contains(search) ||
                    b.Slug.Contains(search) ||
                    b.Code.Contains(search));
            }

            var totalCount = await query.CountAsync(cancellationToken);

            var rows = await query
                .OrderBy(b => b.Name)
                .Skip((request.Page - 1) * request.PageSize)
                .Take(request.PageSize)
                .Select(b => new GetBanksDto
                {
                    Id = b.Id,
                    Name = b.Name,
                    Code = b.Code,
                    Ussd = b.Ussd,
                    Logo = b.Logo,
                    IsActive = b.IsActive,
                })
                .ToListAsync(cancellationToken);

            var response = new BasePaginationResponse<GetBanksDto>
            {
                Items = rows,
                TotalCount = totalCount,
                Page = request.Page,
                PageSize = request.PageSize,
                TotalPages = request.PageSize > 0
                    ? (int)Math.Ceiling((double)totalCount / request.PageSize)
                    : 0
            };

            return new BaseResult<BasePaginationResponse<GetBanksDto>>(
                HttpStatusCode.OK,
                "Banks retrieved successfully.",
                response);
        }
    }
}

public sealed class GetBanksDto
{
    public long Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public string Code { get; init; } = string.Empty;
    public string? Ussd { get; init; }
    public string? Logo { get; init; }
    public bool IsActive { get; init; }
}