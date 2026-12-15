using System.ComponentModel.DataAnnotations;
using System.Net;
using MediatR;
using Microsoft.EntityFrameworkCore;
using PennieWait.Application.Interfaces.Persistence;
using PennieWait.Domain.Entities;
using PennieWait.Shared.Common.Results;

namespace PennieWait.Application.BBL.Queries.Admin.WalletTemplateQuery;

public sealed class GetWalletTemplateDetail
{
    public sealed class Query : IRequest<BaseResult<GetWalletTemplateDetailDto>>
    {
        [Required]
        public long TemplateId { get; init; }
    }

    public sealed class GetWalletTemplateDetailDto
    {
        public long Id { get; init; }
        public string Name { get; init; } = string.Empty;
        public string Description { get; init; } = string.Empty;

        public long CategoryId { get; init; }
        public string? CategoryName { get; init; }
        public string? CategoryIcon { get; init; }
        public string? WalletType { get; init; }

        public decimal DefaultTargetAmount { get; init; }
        public string Currency { get; init; } = string.Empty;

        public decimal DefaultReleaseAmount { get; init; }
        public string DefaultFrequency { get; init; } = string.Empty;
        public string DefaultFrequencyConfig { get; init; } = string.Empty;
        public string DefaultPayoutDestination { get; init; } = string.Empty;

        public string IconName { get; init; } = string.Empty;
        public string[] Tags { get; init; } = Array.Empty<string>();
        public int SortOrder { get; init; }
        public bool IsActive { get; init; }
        public int UsageCount { get; init; }

        // BaseEntity audit
        public DateTimeOffset CreatedAt { get; init; }
        public DateTimeOffset? ModifiedAt { get; init; }
        public bool IsDeleted { get; init; }
        public DateTimeOffset? DeletedAt { get; init; }
        public string? CreatedBy { get; init; }
        public string? ModifiedBy { get; init; }
        public string? DeletedBy { get; init; }

        // Wallets using this template
        public int TotalWallets { get; init; }
        public List<TemplateWalletDto> Wallets { get; init; } = new();
    }

    public sealed class TemplateWalletDto
    {
        public long Id { get; init; }
        public string Name { get; init; } = string.Empty;
        public string? Description { get; init; }
        public string Status { get; init; } = string.Empty;
        public string? UserPublicId { get; init; }
        public DateTimeOffset CreatedAt { get; init; }
    }

    public sealed class Handler : IRequestHandler<Query, BaseResult<GetWalletTemplateDetailDto>>
    {
        private const int MAX_WALLETS = 20;

        private readonly IUnitOfWork _unitOfWork;

        public Handler(IUnitOfWork unitOfWork)
        {
            _unitOfWork = unitOfWork;
        }

        public async Task<BaseResult<GetWalletTemplateDetailDto>> Handle(
            Query request,
            CancellationToken cancellationToken)
        {
            if (request.TemplateId <= 0)
            {
                return new BaseResult<GetWalletTemplateDetailDto>(
                    HttpStatusCode.BadRequest,
                    "Invalid template ID.");
            }

            var template = await _unitOfWork.Query<WalletTemplate>()
                .AsNoTracking()
                .IgnoreQueryFilters()
                .Where(t => t.Id == request.TemplateId)
                .Select(t => new
                {
                    t.Id,
                    t.Name,
                    t.Description,
                    t.CategoryId,
                    CategoryName = t.Category == null ? null : t.Category.Name,
                    CategoryIcon = t.Category == null ? null : t.Category.Icon,
                    t.WalletType,
                    t.DefaultTargetAmount,
                    t.DefaultReleaseAmount,
                    t.DefaultFrequency,
                    t.DefaultFrequencyConfig,
                    t.DefaultPayoutDestination,
                    t.IconName,
                    t.Tags,
                    t.SortOrder,
                    t.IsActive,
                    t.UsageCount,
                    t.CreatedAt,
                    t.ModifiedAt,
                    t.IsDeleted,
                    t.DeletedAt,
                    t.CreatedBy,
                    t.ModifiedBy,
                    t.DeletedBy
                })
                .FirstOrDefaultAsync(cancellationToken);

            if (template == null)
            {
                return new BaseResult<GetWalletTemplateDetailDto>(
                    HttpStatusCode.NotFound,
                    "Wallet template not found.");
            }

            var totalWallets = await _unitOfWork.Query<Wallet>()
                .AsNoTracking()
                .IgnoreQueryFilters()
                .Where(w => w.Type == template.WalletType)
                .CountAsync(cancellationToken);

            var wallets = await _unitOfWork.Query<Wallet>()
                .AsNoTracking()
                .IgnoreQueryFilters()
                .Where(w => w.Type == template.WalletType)
                .OrderByDescending(w => w.CreatedAt)
                .Take(MAX_WALLETS)
                .Select(w => new TemplateWalletDto
                {
                    Id = w.Id,
                    Name = w.Name,
                    Description = w.Description,
                    Status = w.Status.ToString(),
                    UserPublicId = w.UserPublicId,
                    CreatedAt = w.CreatedAt
                })
                .ToListAsync(cancellationToken);

            var dto = new GetWalletTemplateDetailDto
            {
                Id = template.Id,
                Name = template.Name,
                Description = template.Description,

                CategoryId = template.CategoryId,
                CategoryName = template.CategoryName,
                CategoryIcon = template.CategoryIcon,
                WalletType = template.WalletType?.ToString(),

                DefaultTargetAmount = template.DefaultTargetAmount.ToDecimal(),
                Currency = template.DefaultTargetAmount.Currency,

                DefaultReleaseAmount = template.DefaultReleaseAmount.ToDecimal(),
                DefaultFrequency = template.DefaultFrequency.ToString(),
                DefaultFrequencyConfig = template.DefaultFrequencyConfig,
                DefaultPayoutDestination = template.DefaultPayoutDestination.ToString(),

                IconName = template.IconName,
                Tags = template.Tags ?? Array.Empty<string>(),
                SortOrder = template.SortOrder,
                IsActive = template.IsActive,
                UsageCount = template.UsageCount,

                CreatedAt = template.CreatedAt,
                ModifiedAt = template.ModifiedAt,
                IsDeleted = template.IsDeleted,
                DeletedAt = template.DeletedAt,
                CreatedBy = template.CreatedBy,
                ModifiedBy = template.ModifiedBy,
                DeletedBy = template.DeletedBy,

                TotalWallets = totalWallets,
                Wallets = wallets
            };

            return new BaseResult<GetWalletTemplateDetailDto>(
                HttpStatusCode.OK,
                "Wallet template retrieved successfully.",
                dto);
        }
    }
}