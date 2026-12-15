using System.ComponentModel.DataAnnotations;
using System.Net;
using MediatR;
using Microsoft.EntityFrameworkCore;
using PennieWait.Application.Interfaces.Persistence;
using PennieWait.Domain.Entities;
using PennieWait.Domain.Enums;
using PennieWait.Shared.Common.Results;

namespace PennieWait.Application.BBL.Queries.Admin.WalletQuery;

public sealed class GetWalletReleaseRequests
{
    public sealed class Query : IRequest<BaseResult<WalletReleaseRequestListDto>>
    {
        [Required]
        public long WalletId { get; init; }

        public string? StatusFilter { get; init; }

        public int Page { get; init; } = 1;

        public int PageSize { get; init; } = 20;
    }

    public sealed class Handler : IRequestHandler<Query, BaseResult<WalletReleaseRequestListDto>>
    {
        private readonly IUnitOfWork _unitOfWork;

        public Handler(IUnitOfWork unitOfWork)
        {
            _unitOfWork = unitOfWork;
        }

        public async Task<BaseResult<WalletReleaseRequestListDto>> Handle(
            Query request,
            CancellationToken cancellationToken)
        {
            if (request.WalletId <= 0)
            {
                return new BaseResult<WalletReleaseRequestListDto>(
                    HttpStatusCode.BadRequest,
                    "Invalid wallet ID.");
            }

            var page = request.Page < 1 ? 1 : request.Page;
            var pageSize = request.PageSize < 1 ? 20 : request.PageSize;

            var wallet = await _unitOfWork.Query<Wallet>()
                .AsNoTracking()
                .IgnoreQueryFilters()
                .Where(w => w.Id == request.WalletId && w.Type == WalletType.Trustee)
                .Select(w => new
                {
                    w.Id,
                    w.UserPublicId,
                    w.Type
                })
                .FirstOrDefaultAsync(cancellationToken);

            if (wallet == null)
            {
                return new BaseResult<WalletReleaseRequestListDto>(
                    HttpStatusCode.NotFound,
                    "Wallet not found.");
            }

            var baseQuery = _unitOfWork.Query<ReleaseRequest>()
                .AsNoTracking()
                .IgnoreQueryFilters()
                .Where(r => r.WalletId == request.WalletId);

            if (!string.IsNullOrWhiteSpace(request.StatusFilter) &&
                Enum.TryParse<ReleaseRequestStatus>(request.StatusFilter, true, out var parsedStatus))
            {
                baseQuery = baseQuery.Where(r => r.Status == parsedStatus);
            }

            var totalCount = await baseQuery.CountAsync(cancellationToken);

            var rows = await baseQuery
                .OrderByDescending(r => r.RequestedAt)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(r => new
                {
                    r.Id,
                    r.WalletId,
                    r.RequestedByUserPublicId,
                    r.Amount,
                    r.Destination,
                    r.DestinationBankAccountId,
                    r.DestinationWalletId,
                    r.Status,
                    r.UserNote,
                    r.RequestedAt,
                    r.ExpiresAt,
                    r.DecidedAt,
                    r.DecidedByTrusteeId,
                    r.DecisionReason,
                    r.FailureReason,
                    r.TokenUsedAt,
                    r.TokenUsedFromIp,
                    HasActiveToken = r.ApprovalTokenHash != null,
                    Trustee = r.DecidedByTrustee == null
                        ? null
                        : new
                        {
                            r.DecidedByTrustee.Id,
                            r.DecidedByTrustee.Email,
                            r.DecidedByTrustee.Name,
                            r.DecidedByTrustee.Status,
                            r.DecidedByTrustee.VerifiedAt,
                            r.DecidedByTrustee.ConsentedFromIp
                        }
                })
                .ToListAsync(cancellationToken);

            var items = rows
                .Select(r => new WalletReleaseRequestItemDto
                {
                    ReleaseRequestId = r.Id,
                    WalletId = r.WalletId,
                    RequestedByUserPublicId = r.RequestedByUserPublicId,
                    Amount = r.Amount.ToDecimal(),
                    Currency = r.Amount.Currency,
                    Destination = r.Destination.ToString(),
                    DestinationBankAccountId = r.DestinationBankAccountId,
                    DestinationWalletId = r.DestinationWalletId,
                    Status = r.Status.ToString(),
                    UserNote = r.UserNote,
                    RequestedAt = r.RequestedAt,
                    ExpiresAt = r.ExpiresAt,
                    DecidedAt = r.DecidedAt,
                    DecisionReason = r.DecisionReason,
                    FailureReason = r.FailureReason,
                    TokenUsedAt = r.TokenUsedAt,
                    TokenUsedFromIp = r.TokenUsedFromIp,
                    HasActiveToken = r.HasActiveToken,
                    DecidedByTrustee = r.Trustee == null
                        ? null
                        : new WalletReleaseRequestTrusteeDto
                        {
                            TrusteeId = r.Trustee.Id,
                            Email = r.Trustee.Email,
                            Name = r.Trustee.Name,
                            Status = r.Trustee.Status.ToString(),
                            VerifiedAt = r.Trustee.VerifiedAt,
                            ConsentedFromIp = r.Trustee.ConsentedFromIp
                        }
                })
                .ToList();

            var pendingCount = items.Count(i => i.Status == ReleaseRequestStatus.Pending.ToString());
            var approvedCount = items.Count(i => i.Status == ReleaseRequestStatus.Approved.ToString());
            var rejectedCount = items.Count(i => i.Status == ReleaseRequestStatus.Rejected.ToString());
            var expiredCount = items.Count(i => i.Status == ReleaseRequestStatus.Expired.ToString());

            var response = new WalletReleaseRequestListDto
            {
                WalletId = wallet.Id,
                OwnerPublicId = wallet.UserPublicId,
                TotalCount = totalCount,
                Page = page,
                PageSize = pageSize,
                TotalPages = pageSize > 0 ? (int)Math.Ceiling((double)totalCount / pageSize) : 0,
                ReleaseRequests = items,
                Summary = new WalletReleaseRequestSummaryDto
                {
                    PendingCount = pendingCount,
                    ApprovedCount = approvedCount,
                    RejectedCount = rejectedCount,
                    ExpiredCount = expiredCount
                }
            };

            return new BaseResult<WalletReleaseRequestListDto>(
                HttpStatusCode.OK,
                "Wallet release requests retrieved successfully.",
                response);
        }
    }
}

public sealed class WalletReleaseRequestListDto
{
    public long WalletId { get; init; }
    public string OwnerPublicId { get; init; } = string.Empty;
    public int TotalCount { get; init; }
    public int Page { get; init; }
    public int PageSize { get; init; }
    public int TotalPages { get; init; }
    public List<WalletReleaseRequestItemDto> ReleaseRequests { get; init; } = new();
    public WalletReleaseRequestSummaryDto Summary { get; init; } = new();
}

public sealed class WalletReleaseRequestItemDto
{
    public long ReleaseRequestId { get; init; }
    public long WalletId { get; init; }
    public string RequestedByUserPublicId { get; init; } = string.Empty;
    public decimal Amount { get; init; }
    public string Currency { get; init; } = string.Empty;
    public string Destination { get; init; } = string.Empty;
    public long? DestinationBankAccountId { get; init; }
    public long? DestinationWalletId { get; init; }
    public string Status { get; init; } = string.Empty;
    public string? UserNote { get; init; }
    public DateTimeOffset RequestedAt { get; init; }
    public DateTimeOffset ExpiresAt { get; init; }
    public DateTimeOffset? DecidedAt { get; init; }
    public string? DecisionReason { get; init; }
    public string? FailureReason { get; init; }
    public DateTimeOffset? TokenUsedAt { get; init; }
    public string? TokenUsedFromIp { get; init; }
    public bool HasActiveToken { get; init; }
    public WalletReleaseRequestTrusteeDto? DecidedByTrustee { get; init; }
}

public sealed class WalletReleaseRequestTrusteeDto
{
    public long TrusteeId { get; init; }
    public string Email { get; init; } = string.Empty;
    public string? Name { get; init; }
    public string Status { get; init; } = string.Empty;
    public DateTimeOffset? VerifiedAt { get; init; }
    public string? ConsentedFromIp { get; init; }
}

public sealed class WalletReleaseRequestSummaryDto
{
    public int PendingCount { get; init; }
    public int ApprovedCount { get; init; }
    public int RejectedCount { get; init; }
    public int ExpiredCount { get; init; }
}