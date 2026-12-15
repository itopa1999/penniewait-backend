using System.ComponentModel.DataAnnotations;
using System.Net;
using MediatR;
using Microsoft.EntityFrameworkCore;
using PennieWait.Application.Interfaces.Persistence;
using PennieWait.Domain.Entities;
using PennieWait.Domain.Enums;
using PennieWait.Shared.Common.Results;

namespace PennieWait.Application.BBL.Queries.Admin.WalletQuery;

public sealed class GetWalletTrustee
{
    public sealed class Query : IRequest<BaseResult<WalletTrusteeListDto>>
    {
        [Required]
        public long WalletId { get; init; }

        public string? StatusFilter { get; init; }
    }

    public sealed class Handler : IRequestHandler<Query, BaseResult<WalletTrusteeListDto>>
    {
        private readonly IUnitOfWork _unitOfWork;

        public Handler(IUnitOfWork unitOfWork)
        {
            _unitOfWork = unitOfWork;
        }

        public async Task<BaseResult<WalletTrusteeListDto>> Handle(
            Query request,
            CancellationToken cancellationToken)
        {
            if (request.WalletId <= 0)
            {
                return new BaseResult<WalletTrusteeListDto>(
                    HttpStatusCode.BadRequest,
                    "Invalid wallet ID.");
            }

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
                return new BaseResult<WalletTrusteeListDto>(
                    HttpStatusCode.NotFound,
                    "Wallet not found.");
            }

            var trusteesQuery = _unitOfWork.Query<WalletTrustee>()
                .AsNoTracking()
                .IgnoreQueryFilters()
                .Where(t => t.OwnerPublicId == wallet.UserPublicId);

            if (!string.IsNullOrWhiteSpace(request.StatusFilter) &&
                Enum.TryParse<WalletTrusteeStatus>(request.StatusFilter, true, out var parsedStatus))
            {
                trusteesQuery = trusteesQuery.Where(t => t.Status == parsedStatus);
            }

            var rows = await trusteesQuery
                .OrderByDescending(t => t.InvitedAt)
                .Select(t => new
                {
                    t.Id,
                    t.OwnerPublicId,
                    t.Email,
                    t.Name,
                    t.Status,
                    t.TokenExpiresAt,
                    t.InvitedAt,
                    t.VerifiedAt,
                    t.ConsentedFromIp,
                    HasActiveToken = t.VerificationTokenHash != null
                })
                .ToListAsync(cancellationToken);

            var trustees = rows
                .Select(t => new WalletTrusteeItemDto
                {
                    TrusteeId = t.Id,
                    OwnerPublicId = t.OwnerPublicId,
                    Email = t.Email,
                    Name = t.Name,
                    Status = t.Status.ToString(),
                    TokenExpiresAt = t.TokenExpiresAt,
                    InvitedAt = t.InvitedAt,
                    VerifiedAt = t.VerifiedAt,
                    ConsentedFromIp = t.ConsentedFromIp,
                    HasActiveToken = t.HasActiveToken
                })
                .ToList();

            var pendingCount = trustees.Count(t => t.Status == WalletTrusteeStatus.Pending.ToString());
            var verifiedCount = trustees.Count(t => t.Status == WalletTrusteeStatus.Verified.ToString());

            var response = new WalletTrusteeListDto
            {
                WalletId = wallet.Id,
                OwnerPublicId = wallet.UserPublicId,
                TotalCount = trustees.Count,
                Trustees = trustees,
                Summary = new WalletTrusteeSummaryDto
                {
                    PendingCount = pendingCount,
                    VerifiedCount = verifiedCount,
                }
            };

            return new BaseResult<WalletTrusteeListDto>(
                HttpStatusCode.OK,
                "Wallet trustees retrieved successfully.",
                response);
        }
    }
}

public sealed class WalletTrusteeListDto
{
    public long WalletId { get; init; }
    public string OwnerPublicId { get; init; } = string.Empty;
    public int TotalCount { get; init; }
    public List<WalletTrusteeItemDto> Trustees { get; init; } = new();
    public WalletTrusteeSummaryDto Summary { get; init; } = new();
}

public sealed class WalletTrusteeItemDto
{
    public long TrusteeId { get; init; }
    public string OwnerPublicId { get; init; } = string.Empty;
    public string Email { get; init; } = string.Empty;
    public string? Name { get; init; }
    public string Status { get; init; } = string.Empty;
    public DateTimeOffset? TokenExpiresAt { get; init; }
    public DateTimeOffset InvitedAt { get; init; }
    public DateTimeOffset? VerifiedAt { get; init; }
    public string? ConsentedFromIp { get; init; }
    public bool HasActiveToken { get; init; }
}

public sealed class WalletTrusteeSummaryDto
{
    public int PendingCount { get; init; }
    public int VerifiedCount { get; init; }
    public int DeclinedCount { get; init; }
    public int ExpiredCount { get; init; }
    public int RevokedCount { get; init; }
}