using System.ComponentModel.DataAnnotations;
using System.Net;
using MediatR;
using Microsoft.EntityFrameworkCore;
using PennieWait.Application.Interfaces.Persistence;
using PennieWait.Domain.Entities;
using PennieWait.Shared.Common.Results;

namespace PennieWait.Application.BBL.Queries.Admin.WalletCategoryQuery;

public sealed class GetCategoryDetail
{
    public sealed class Query : IRequest<BaseResult<GetCategoryDetailDto>>
    {
        [Required]
        public long CategoryId { get; init; }
    }

    public sealed class GetCategoryDetailDto
    {
        public long Id { get; init; }
        public string Name { get; init; } = string.Empty;
        public string? Icon { get; init; }
        public string WalletType { get; init; } = string.Empty;

        public DateTimeOffset CreatedAt { get; init; }
        public DateTimeOffset? ModifiedAt { get; init; }
        public bool IsDeleted { get; init; }
        public DateTimeOffset? DeletedAt { get; init; }
        public string? CreatedBy { get; init; }
        public string? ModifiedBy { get; init; }
        public string? DeletedBy { get; init; }

        public int TotalWallets { get; init; }
        public List<CategoryWalletDto> Wallets { get; init; } = new();
    }

    public sealed class CategoryWalletDto
    {
        public long Id { get; init; }
        public string Name { get; init; } = string.Empty;
        public string? Description { get; init; }
    }

    public sealed class Handler : IRequestHandler<Query, BaseResult<GetCategoryDetailDto>>
    {
        private const int MAX_WALLETS = 20;

        private readonly IUnitOfWork _unitOfWork;

        public Handler(IUnitOfWork unitOfWork)
        {
            _unitOfWork = unitOfWork;
        }

        public async Task<BaseResult<GetCategoryDetailDto>> Handle(
            Query request,
            CancellationToken cancellationToken)
        {
            if (request.CategoryId <= 0)
            {
                return new BaseResult<GetCategoryDetailDto>(
                    HttpStatusCode.BadRequest,
                    "Invalid category ID.");
            }

            var category = await _unitOfWork.Query<WalletCategory>()
                .AsNoTracking()
                .IgnoreQueryFilters()
                .Where(c => c.Id == request.CategoryId)
                .Select(c => new
                {
                    c.Id,
                    c.Name,
                    c.Icon,
                    c.WalletType,
                    c.CreatedAt,
                    c.ModifiedAt,
                    c.IsDeleted,
                    c.DeletedAt,
                    c.CreatedBy,
                    c.ModifiedBy,
                    c.DeletedBy
                })
                .FirstOrDefaultAsync(cancellationToken);

            if (category == null)
            {
                return new BaseResult<GetCategoryDetailDto>(
                    HttpStatusCode.NotFound,
                    "Wallet category not found.");
            }

            var totalWallets = await _unitOfWork.Query<Wallet>()
                .AsNoTracking()
                .IgnoreQueryFilters()
                .Where(w => w.CategoryId == category.Id)
                .CountAsync(cancellationToken);

            var wallets = await _unitOfWork.Query<Wallet>()
                .AsNoTracking()
                .IgnoreQueryFilters()
                .Where(w => w.CategoryId == category.Id)
                .OrderByDescending(w => w.CreatedAt)
                .Take(MAX_WALLETS)
                .Select(w => new CategoryWalletDto
                {
                    Id = w.Id,
                    Name = w.Name,
                    Description = w.Description
                })
                .ToListAsync(cancellationToken);

            var dto = new GetCategoryDetailDto
            {
                Id = category.Id,
                Name = category.Name,
                Icon = category.Icon,
                WalletType = category.WalletType.ToString(),

                CreatedAt = category.CreatedAt,
                ModifiedAt = category.ModifiedAt,
                IsDeleted = category.IsDeleted,
                DeletedAt = category.DeletedAt,
                CreatedBy = category.CreatedBy,
                ModifiedBy = category.ModifiedBy,
                DeletedBy = category.DeletedBy,

                TotalWallets = totalWallets,
                Wallets = wallets
            };

            return new BaseResult<GetCategoryDetailDto>(
                HttpStatusCode.OK,
                "Wallet category retrieved successfully.",
                dto);
        }
    }
}