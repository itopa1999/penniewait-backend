using System.Net;
using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using MediatR;
using Microsoft.EntityFrameworkCore;
using PennieWait.Application.Interfaces.Persistence;
using PennieWait.Domain.Entities;
using PennieWait.Shared.Common.Results;
namespace PennieWait.Application.BBL.Queries.AccountWallet;

public sealed class GetWalletBankAccount
{
    public sealed class Query : IRequest<BaseResult<BankAccountDto>>
    {
        [JsonIgnore]
        public string UserPublicId { get; set; } = string.Empty;
        [Range(1, long.MaxValue)]
        public long WalletId { get; set; }
    }

    public sealed class BankAccountDto
    {
        public long Id { get; init; }

        public string AccountName { get; init; } = string.Empty;

        public string AccountNumber { get; init; } = string.Empty;

        public string BankName { get; init; } = string.Empty;

        public string BankImageUrl { get; init; } = string.Empty;
    }

    public sealed class Handler
        : IRequestHandler<Query, BaseResult<BankAccountDto>>
    {
        private readonly IUnitOfWork _unitOfWork;

        public Handler(IUnitOfWork unitOfWork)
        {
            _unitOfWork = unitOfWork;
        }

        public async Task<BaseResult<BankAccountDto>> Handle(
            Query request,
            CancellationToken cancellationToken)
        {
            var wallet = await _unitOfWork
                .Query<Wallet>()
                .AsNoTracking()
                .Where(w =>
                    w.Id == request.WalletId &&
                    w.UserPublicId == request.UserPublicId)
                .Select(w => new
                {
                    w.BankAccountId,
                    BankAccount = w.BankAccount == null
                        ? null
                        : new BankAccountDto
                        {
                            Id = w.BankAccount.Id,
                            AccountName = w.BankAccount.AccountName,
                            AccountNumber = w.BankAccount.AccountNumber,
                            BankName = w.BankAccount.BankName,
                            BankImageUrl = w.BankAccount.BankImageUrl
                        }
                })
                .FirstOrDefaultAsync(
                    cancellationToken);

            if (wallet is null)
            {
                return new BaseResult<BankAccountDto>(
                    HttpStatusCode.NotFound,
                    "Wallet not found.");
            }

            if (wallet.BankAccountId is null || wallet.BankAccount is null)
            {
                return new BaseResult<BankAccountDto>(
                    HttpStatusCode.OK,
                    "No bank account is linked to this wallet.",
                    null);
            }

            return new BaseResult<BankAccountDto>(
                HttpStatusCode.OK,
                "Wallet bank account retrieved successfully.",
                wallet.BankAccount);
        }
    }
}