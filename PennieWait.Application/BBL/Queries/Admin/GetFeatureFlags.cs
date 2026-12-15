using System.ComponentModel.DataAnnotations;
using System.Net;
using MediatR;
using PennieWait.Application.Interfaces.Service;
using PennieWait.Domain.Enums;
using PennieWait.Shared.Common.Results;
using static PennieWait.Application.Interfaces.Service.IFeatureFlagService;

namespace PennieWait.Application.BBL.Queries.Admin;

public sealed class GetFeatureFlags
{
    public sealed class Query : IRequest<BaseResult<List<FeatureFlagDto>>>
    {
        [MaxLength(100)]
        public string? Search { get; init; }

        public bool? IsEnabled { get; init; }
    }

    public sealed class FeatureFlagDto
    {
        public long Id { get; set; }
        public FeatureFlagName Name { get; set; }
        public string Description { get; set; } = string.Empty;
        public bool IsEnabled { get; set; }
        public string? Metadata { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
        public DateTimeOffset? ModifiedAt { get; set; }
    }

    public sealed class Handler
        : IRequestHandler<Query, BaseResult<List<FeatureFlagDto>>>
    {
        private readonly IFeatureFlagService _featureFlagService;

        public Handler(IFeatureFlagService featureFlagService)
        {
            _featureFlagService = featureFlagService;
        }

        public async Task<BaseResult<List<FeatureFlagDto>>> Handle(
            Query request,
            CancellationToken cancellationToken)
        {
            var snapshots = await _featureFlagService.GetAllAsync(cancellationToken);

            IEnumerable<FeatureFlagSnapshot> filtered = snapshots;

            if (request.IsEnabled.HasValue)
            {
                filtered = filtered.Where(x => x.IsEnabled == request.IsEnabled.Value);
            }

            if (!string.IsNullOrWhiteSpace(request.Search))
            {
                var search = request.Search.Trim();
                filtered = filtered.Where(x =>
                    x.Name.ToString().Contains(search, StringComparison.OrdinalIgnoreCase) ||
                    x.Description.Contains(search, StringComparison.OrdinalIgnoreCase));
            }

            var flags = filtered
                .Select(x => new FeatureFlagDto
                {
                    Id = x.Id,
                    Name = x.Name,
                    Description = x.Description,
                    IsEnabled = x.IsEnabled,
                    Metadata = x.Metadata,
                    CreatedAt = x.CreatedAt,
                    ModifiedAt = x.ModifiedAt,
                })
                .ToList();

            return new BaseResult<List<FeatureFlagDto>>(
                HttpStatusCode.OK,
                "Feature flags retrieved successfully.",
                flags);
        }
    }
}