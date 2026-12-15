using System.ComponentModel.DataAnnotations;
using System.Net;
using MediatR;
using Microsoft.EntityFrameworkCore;
using PennieWait.Application.Interfaces.Persistence;
using PennieWait.Domain.Entities;
using PennieWait.Domain.Enums;
using PennieWait.Domain.ValueObjects;
using PennieWait.Shared.Common.Results;

namespace PennieWait.Application.BBL.Queries.Admin.WalletQuery;

public sealed class GetWalletRule
{
    public sealed class Query : IRequest<BaseResult<WalletRuleDto>>
    {
        [Required]
        public long WalletId { get; init; }
    }

    public sealed class WalletRuleDto
    {
        public string Frequency { get; init; } = string.Empty;

        public string FrequencyDescription { get; init; } = string.Empty;

        public string Time { get; init; } = string.Empty;

        public DateTimeOffset StartDate { get; init; }

        public DateTimeOffset? EndDate { get; init; }
    }

    public sealed class Handler : IRequestHandler<Query, BaseResult<WalletRuleDto>>
    {
        private readonly IUnitOfWork _unitOfWork;

        public Handler(IUnitOfWork unitOfWork)
        {
            _unitOfWork = unitOfWork;
        }

        public async Task<BaseResult<WalletRuleDto>> Handle(
            Query request,
            CancellationToken cancellationToken)
        {
            var walletExists = await _unitOfWork.Query<Wallet>()
                .AsNoTracking()
                .IgnoreQueryFilters()
                .AnyAsync(w => w.Id == request.WalletId && w.Type == WalletType.Scheduled, cancellationToken);

            if (!walletExists)
            {
                return new BaseResult<WalletRuleDto>(
                    HttpStatusCode.NotFound,
                    "Wallet not found.");
            }

            var rule = await _unitOfWork.Query<WalletRule>()
                .AsNoTracking()
                .IgnoreQueryFilters()
                .FirstOrDefaultAsync(r => r.WalletId == request.WalletId, cancellationToken);

            if (rule == null)
            {
                return new BaseResult<WalletRuleDto>(
                    HttpStatusCode.NotFound,
                    "Wallet rule not found.");
            }

            var normalizedConfig = FrequencyConfigHelper.NormalizeConfigJson(
                rule.FrequencyConfig ?? "{}");

            FrequencyConfigBase? configDetail;
            string description;

            try
            {
                configDetail = FrequencyConfigHelper.DeserializeConfig(
                    normalizedConfig,
                    rule.Frequency);

                description = FrequencyConfigHelper.GetDescription(
                    rule.Frequency,
                    normalizedConfig);
            }
            catch (ArgumentException ex)
            {
                return new BaseResult<WalletRuleDto>(
                    HttpStatusCode.UnprocessableEntity,
                    $"Invalid wallet rule configuration: {ex.Message}");
            }

            var dto = new WalletRuleDto
            {
                Frequency = rule.Frequency.ToString(),
                FrequencyDescription = description,
                Time = configDetail?.Time ?? string.Empty,
                StartDate = rule.StartDate,
                EndDate = rule.EndDate,
            };

            return new BaseResult<WalletRuleDto>(HttpStatusCode.OK, "Wallet rule retrieved successfully.", dto);
        }
    }
}