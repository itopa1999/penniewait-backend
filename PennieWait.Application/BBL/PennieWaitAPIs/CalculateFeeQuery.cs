using MediatR;
using PennieWait.Domain.Enums;
using PennieWait.Shared.Common;
using PennieWait.Shared.Common.Results;
using System.Net;

namespace PennieWait.Application.BBL.PennieWaitAPIs;

public sealed class CalculateFeeQuery
{
    public sealed class Query
        : IRequest<BaseResult<CalculateFeeDto>>
    {
        public decimal TargetAmount { get; set; }
        public decimal ReleaseAmount { get; set; }
        public PayoutDestination PayoutDestination { get; set; }
        public int Releases { get; set; } = 0;
    }

    public sealed class CalculateFeeDto
    {
        public decimal TotalPennieWaitCharges { get; set; }
        public decimal TotalUpfrontCharge { get; set; }
    }



    public sealed class Handler
        : IRequestHandler<Query, BaseResult<CalculateFeeDto>>
    {
        public Task<BaseResult<CalculateFeeDto>> Handle(
            Query request,
            CancellationToken cancellationToken)
        {
            var result = WalletFeeHelper.Calculate(
                targetAmount: request.TargetAmount,
                releaseAmount: request.ReleaseAmount,
                payoutDestination: request.PayoutDestination.ToString(),
                releases: request.Releases);

            var dto = new CalculateFeeDto
            {
                TotalPennieWaitCharges = result.TotalPennieWaitCharges,
                TotalUpfrontCharge = result.TotalUpfrontCharge,
            };

            return Task.FromResult(new BaseResult<CalculateFeeDto>(
                HttpStatusCode.OK,
                "Fees calculated successfully.",
                dto));
        }
    }
}