using MediatR;
using PennieWait.Application.Interfaces.Service;
using PennieWait.Domain.Enums;
using PennieWait.Shared.Common.Results;
using System.Net;

namespace PennieWait.Application.BBL.PennieWaitAPIs;

public static class GetFeatureFlags
{
    public sealed record Query : IRequest<BaseResult<GetFeatureFlagsDto>>;

    public sealed record GetFeatureFlagsDto
    {
        public bool Wallet  { get; init; }
        public bool Trustee { get; init; }
        public bool Circle  { get; init; }
    }

    public sealed class Handler : IRequestHandler<Query, BaseResult<GetFeatureFlagsDto>>
    {
        private readonly IFeatureFlagService _featureFlags;

        public Handler(IFeatureFlagService featureFlags)
            => _featureFlags = featureFlags;

        public async Task<BaseResult<GetFeatureFlagsDto>> Handle(
            Query request,
            CancellationToken cancellationToken)
        {
            var flags = await _featureFlags.GetAllAsync(cancellationToken);

            bool IsOn(FeatureFlagName name) =>
                flags.FirstOrDefault(f => f.Name == name)?.IsEnabled ?? false;

            var dto = new GetFeatureFlagsDto
            {
                Wallet  = IsOn(FeatureFlagName.Wallet),
                Trustee = IsOn(FeatureFlagName.Trustee),
                Circle  = IsOn(FeatureFlagName.Circle),
            };

            return new BaseResult<GetFeatureFlagsDto>(
                HttpStatusCode.OK,
                "Feature flags retrieved successfully.",
                dto);
        }
    }
}