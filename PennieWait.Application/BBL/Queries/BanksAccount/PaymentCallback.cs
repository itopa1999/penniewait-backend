using System.Net;
using System.ComponentModel.DataAnnotations;
using MediatR;
using Microsoft.EntityFrameworkCore;
using PennieWait.Application.Interfaces.Persistence;
using PennieWait.Domain.Entities;
using PennieWait.Shared.Common.Results;
namespace PennieWait.Application.BBL.Queries.BanksAccount;

public sealed class PaymentCallback
{
    public sealed class Query : IRequest<BaseResult<PaymentCallbackDto>>
    {
        [Required, MaxLength(500)]
        public string? Reference { get; init; }
    }

    public sealed class PaymentCallbackDto
    {
        public string Reference { get; init; } = string.Empty;
        public string Status { get; init; } = string.Empty;
        public decimal Amount { get; init; }
        public DateTimeOffset? CreatedAt { get; init; }
    }

    public sealed class Handler : IRequestHandler<Query, BaseResult<PaymentCallbackDto>>
    {
        private readonly IUnitOfWork _unitOfWork;

        public Handler(IUnitOfWork unitOfWork)
        {
            _unitOfWork = unitOfWork;
        }

        public async Task<BaseResult<PaymentCallbackDto>> Handle(
            Query request,
            CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(request.Reference))
            {
                return new BaseResult<PaymentCallbackDto>(
                    HttpStatusCode.BadRequest,
                    "Payment reference is required."
                );
            }

            var transaction = await _unitOfWork
                .Query<Transaction>()
                .AsNoTracking()
                .Where(x => x.Reference == request.Reference)
                .Select(x => new PaymentCallbackDto
                {
                    Reference = x.Reference ?? request.Reference,
                    Status = x.Status.ToString(),
                    Amount = x.Amount.ToDecimal(),
                    CreatedAt = x.CreatedAt
                })
                .FirstOrDefaultAsync(
                    cancellationToken);

            if (transaction is null)
            {
                return new BaseResult<PaymentCallbackDto>(
                    HttpStatusCode.NotFound,
                    "Transaction not found."
                );
            }

            return new BaseResult<PaymentCallbackDto>(
                HttpStatusCode.OK,
                "Transaction retrieved successfully",
                transaction
            );
        }
    }
}