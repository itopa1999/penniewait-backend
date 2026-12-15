using System.ComponentModel.DataAnnotations;
using System.Net;
using MediatR;
using Microsoft.EntityFrameworkCore;
using PennieWait.Application.Interfaces.Persistence;
using PennieWait.Domain.Entities;
using PennieWait.Shared.Common.Results;

namespace PennieWait.Application.BBL.Queries.Admin.TransactionQuery;

public sealed class GetTransactionDetail
{
    public sealed class Query : IRequest<BaseResult<GetTransactionDetailDto>>
    {
        [Required]
        public long TransactionId { get; init; }
    }

    public sealed class GetTransactionDetailDto
    {
        public long Id { get; init; }
        public string UserPublicId { get; init; } = string.Empty;
        public long? WalletId { get; init; }
        public string? Title { get; init; }
        public string? Provider { get; init; }
        public decimal Amount { get; init; }
        public string Currency { get; init; } = string.Empty;
        public string Type { get; init; } = string.Empty;
        public string Status { get; init; } = string.Empty;
        public string? FailureReason { get; init; }
        public string? Reference { get; init; }
        public DateTimeOffset? CompletedAt { get; init; }
        public DateTimeOffset CreatedAt { get; init; }
        public DateTimeOffset? ModifiedAt { get; init; }
        public bool IsDeleted { get; init; }
        public DateTimeOffset? DeletedAt { get; init; }
        public string? CreatedBy { get; init; }
        public string? ModifiedBy { get; init; }
        public string? DeletedBy { get; init; }

        public UserSummaryDto? User { get; init; }
        public WalletSummaryDto? Wallet { get; init; }
    }

    public sealed class UserSummaryDto
    {
        public string PublicId { get; init; } = string.Empty;
        public string FullName { get; init; } = string.Empty;
        public string Email { get; init; } = string.Empty;
        public string? PhoneNumber { get; init; }
    }

    public sealed class WalletSummaryDto
    {
        public long Id { get; init; }
        public string Name { get; init; } = string.Empty;
        public string Type { get; init; } = string.Empty;
        public decimal Amount { get; init; }
        public string Currency { get; init; } = string.Empty;
    }

    public sealed class Handler : IRequestHandler<Query, BaseResult<GetTransactionDetailDto>>
    {
        private readonly IUnitOfWork _unitOfWork;

        public Handler(IUnitOfWork unitOfWork)
        {
            _unitOfWork = unitOfWork;
        }

        public async Task<BaseResult<GetTransactionDetailDto>> Handle(
            Query request,
            CancellationToken cancellationToken)
        {
            if (request.TransactionId <= 0)
            {
                return new BaseResult<GetTransactionDetailDto>(
                    HttpStatusCode.BadRequest,
                    "Invalid transaction ID.");
            }

            var transaction = await _unitOfWork.Query<Transaction>()
                .AsNoTracking()
                .IgnoreQueryFilters()
                .Where(t => t.Id == request.TransactionId)
                .Select(t => new
                {
                    t.Id,
                    t.UserPublicId,
                    t.WalletId,
                    t.Title,
                    t.Provider,
                    t.Amount,
                    t.Type,
                    t.Status,
                    t.FailureReason,
                    t.Reference,
                    t.CompletedAt,
                    t.CreatedAt,
                    t.ModifiedAt,
                    t.IsDeleted,
                    t.DeletedAt,
                    t.CreatedBy,
                    t.ModifiedBy,
                    t.DeletedBy,
                    User = _unitOfWork.Query<User>()
                        .AsNoTracking()
                        .IgnoreQueryFilters()
                        .Where(u => u.PublicId == t.UserPublicId)
                        .Select(u => new
                        {
                            u.PublicId,
                            u.FirstName,
                            u.OtherNames,
                            u.LastName,
                            u.Email,
                            u.PhoneNumber
                        })
                        .FirstOrDefault(),
                    Wallet = t.WalletId == null
                        ? null
                        : _unitOfWork.Query<Wallet>()
                            .AsNoTracking()
                            .IgnoreQueryFilters()
                            .Where(w => w.Id == t.WalletId)
                            .Select(w => new
                            {
                                w.Id,
                                w.Name,
                                w.Type,
                                w.AvailableAmount
                            })
                            .FirstOrDefault()
                })
                .FirstOrDefaultAsync(cancellationToken);

            if (transaction == null)
            {
                return new BaseResult<GetTransactionDetailDto>(
                    HttpStatusCode.NotFound,
                    "Transaction not found.");
            }

            var userFullName = transaction.User == null
                ? string.Empty
                : string.Join(" ", new[]
                {
                    transaction.User.FirstName,
                    transaction.User.OtherNames,
                    transaction.User.LastName
                }.Where(s => !string.IsNullOrWhiteSpace(s)));

            var dto = new GetTransactionDetailDto
            {
                Id = transaction.Id,
                UserPublicId = transaction.UserPublicId,
                WalletId = transaction.WalletId,
                Title = transaction.Title,
                Provider = transaction.Provider?.ToString(),
                Amount = transaction.Amount.ToDecimal(),
                Currency = transaction.Amount.Currency,
                Type = transaction.Type.ToString(),
                Status = transaction.Status.ToString(),
                FailureReason = transaction.FailureReason,
                Reference = transaction.Reference,
                CompletedAt = transaction.CompletedAt,
                CreatedAt = transaction.CreatedAt,
                ModifiedAt = transaction.ModifiedAt,
                IsDeleted = transaction.IsDeleted,
                DeletedAt = transaction.DeletedAt,
                CreatedBy = transaction.CreatedBy,
                ModifiedBy = transaction.ModifiedBy,
                DeletedBy = transaction.DeletedBy,

                User = transaction.User == null
                    ? null
                    : new UserSummaryDto
                    {
                        PublicId = transaction.User.PublicId,
                        FullName = userFullName,
                        Email = transaction.User.Email,
                        PhoneNumber = transaction.User.PhoneNumber
                    },

                Wallet = transaction.Wallet == null
                    ? null
                    : new WalletSummaryDto
                    {
                        Id = transaction.Wallet.Id,
                        Name = transaction.Wallet.Name,
                        Type = transaction.Wallet.Type.ToString(),
                        Amount = transaction.Wallet.AvailableAmount.ToDecimal(),
                        Currency = transaction.Wallet.AvailableAmount.Currency
                    }
            };

            return new BaseResult<GetTransactionDetailDto>(
                HttpStatusCode.OK,
                "Transaction details retrieved successfully.",
                dto);
        }
    }
}