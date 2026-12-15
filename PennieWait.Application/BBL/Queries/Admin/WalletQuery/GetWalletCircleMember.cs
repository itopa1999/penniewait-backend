using System.ComponentModel.DataAnnotations;
using System.Net;
using MediatR;
using Microsoft.EntityFrameworkCore;
using PennieWait.Application.Interfaces.Persistence;
using PennieWait.Domain.Entities;
using PennieWait.Domain.Enums;
using PennieWait.Shared.Common.Results;

namespace PennieWait.Application.BBL.Queries.Admin.WalletQuery;

public sealed class GetWalletCircleMember
{
    public sealed class Query : IRequest<BaseResult<WalletCircleMembersResponseDto>>
    {
        [Required]
        public long WalletId { get; init; }

        public string? StatusFilter { get; init; }
    }

    public sealed class Handler : IRequestHandler<Query, BaseResult<WalletCircleMembersResponseDto>>
    {
        private readonly IUnitOfWork _unitOfWork;

        public Handler(IUnitOfWork unitOfWork)
        {
            _unitOfWork = unitOfWork;
        }

        public async Task<BaseResult<WalletCircleMembersResponseDto>> Handle(
            Query request,
            CancellationToken cancellationToken)
        {
            if (request.WalletId <= 0)
            {
                return new BaseResult<WalletCircleMembersResponseDto>(
                    HttpStatusCode.BadRequest,
                    "Invalid wallet ID.");
            }

            var wallet = await _unitOfWork.Query<Wallet>()
                .AsNoTracking()
                .IgnoreQueryFilters()
                .Where(w => w.Id == request.WalletId)
                .Select(w => new
                {
                    w.Id,
                    w.Type,
                    w.SavingsCircleId
                })
                .FirstOrDefaultAsync(cancellationToken);

            if (wallet == null)
            {
                return new BaseResult<WalletCircleMembersResponseDto>(
                    HttpStatusCode.NotFound,
                    "Wallet not found.");
            }

            if (wallet.Type != WalletType.Circle || wallet.SavingsCircleId == null)
            {
                return new BaseResult<WalletCircleMembersResponseDto>(
                    HttpStatusCode.BadRequest,
                    "This wallet is not linked to a savings circle.");
            }

            var circle = await _unitOfWork.Query<SavingsCircle>()
                .AsNoTracking()
                .IgnoreQueryFilters()
                .Include(c => c.Members)
                .FirstOrDefaultAsync(
                    c => c.Id == wallet.SavingsCircleId.Value,
                    cancellationToken);

            if (circle == null)
            {
                return new BaseResult<WalletCircleMembersResponseDto>(
                    HttpStatusCode.NotFound,
                    "The circle linked to this wallet no longer exists.");
            }

            var currentRoundEntity = await _unitOfWork.Query<CircleRound>()
                .AsNoTracking()
                .Where(r =>
                    r.SavingsCircleId == circle.Id &&
                    (r.Status == CircleRoundStatus.Pending ||
                     r.Status == CircleRoundStatus.Collecting))
                .OrderByDescending(r => r.RoundNumber)
                .FirstOrDefaultAsync(cancellationToken);

            var currentRoundNumber = currentRoundEntity?.RoundNumber ?? 0;

            var contributionStatusByMember = new Dictionary<long, ContributionStatus>();
            if (currentRoundEntity is not null)
            {
                var contributions = await _unitOfWork.Query<Contribution>()
                    .AsNoTracking()
                    .Where(c => c.CircleRoundId == currentRoundEntity.Id)
                    .Select(c => new { c.CircleMemberId, c.Status })
                    .ToListAsync(cancellationToken);

                contributionStatusByMember = contributions
                    .ToDictionary(c => c.CircleMemberId, c => c.Status);
            }

            var requestedStatus = (request.StatusFilter ?? "all").Trim().ToLowerInvariant();

            IEnumerable<CircleMember> filteredMembers = requestedStatus switch
            {
                "active" => circle.Members.Where(m => m.Status == CircleMemberStatus.Active),
                "invited" => circle.Members.Where(m => m.Status == CircleMemberStatus.Invited),
                "exited" => circle.Members.Where(m => m.Status == CircleMemberStatus.Exited),
                "defaulted" => circle.Members.Where(m => m.Status == CircleMemberStatus.Defaulted),
                "completed" => circle.Members.Where(m => m.Status == CircleMemberStatus.Completed),
                _ => circle.Members
            };

            var members = filteredMembers
                .OrderBy(m => m.RotationPosition ?? int.MaxValue)
                .ThenBy(m => m.InvitedAt)
                .Select(m =>
                {
                    var memberStatus = m.Status;

                    var isRecipientThisRound =
                        currentRoundNumber > 0 &&
                        m.RotationPosition == currentRoundNumber &&
                        memberStatus == CircleMemberStatus.Active;

                    string contributionStatusThisRound;
                    if (memberStatus == CircleMemberStatus.Invited ||
                        memberStatus == CircleMemberStatus.Exited)
                    {
                        contributionStatusThisRound = "NotStarted";
                    }
                    else if (memberStatus == CircleMemberStatus.Defaulted)
                    {
                        contributionStatusThisRound = "Defaulted";
                    }
                    else if (contributionStatusByMember.TryGetValue(m.Id, out var contribStatus))
                    {
                        contributionStatusThisRound = contribStatus.ToString();
                    }
                    else if (currentRoundNumber == 0)
                    {
                        contributionStatusThisRound = "NotStarted";
                    }
                    else
                    {
                        contributionStatusThisRound = "Pending";
                    }

                    return new WalletCircleMemberItemDto
                    {
                        MemberId = m.Id,
                        UserPublicId = m.UserPublicId ?? string.Empty,
                        Identifier = m.Identifier,
                        DisplayName = m.DisplayName ?? "Member",
                        Phone = m.Phone,
                        Status = memberStatus.ToString(),
                        IsOrganizer = m.UserPublicId == circle.OrganizerUserPublicId,
                        RotationPosition = m.RotationPosition,
                        JoinedAt = m.InvitedAt,
                        AcceptedAt = m.AcceptedAt,
                        TotalContributed = m.TotalContributed.ToDecimal(),
                        TotalReceived = m.TotalReceived.ToDecimal(),
                        DepositHeld = m.DepositHeld.ToDecimal(),
                        MissedContributions = m.MissedContributions,
                        HasReceivedPayout = m.PayoutReceivedAt is not null,
                        PayoutReceivedAt = m.PayoutReceivedAt,
                        IsRecipientThisRound = isRecipientThisRound,
                        ContributionStatusThisRound = contributionStatusThisRound,
                        MemberWalletId = m.WalletId
                    };
                })
                .ToList();

            var activeCount = circle.Members.Count(m => m.Status == CircleMemberStatus.Active);
            var invitedCount = circle.Members.Count(m => m.Status == CircleMemberStatus.Invited);
            var exitedCount = circle.Members.Count(m => m.Status == CircleMemberStatus.Exited);
            var defaultedCount = circle.Members.Count(m => m.Status == CircleMemberStatus.Defaulted);
            var completedCount = circle.Members.Count(m => m.Status == CircleMemberStatus.Completed);

            var response = new WalletCircleMembersResponseDto
            {
                SavingsCircleId = circle.Id,
                CurrentRound = currentRoundNumber,
                TotalMembers = circle.Members.Count,
                Members = members,
                Summary = new WalletCircleMemberSummaryDto
                {
                    ActiveCount = activeCount,
                    InvitedCount = invitedCount,
                    ExitedCount = exitedCount,
                    DefaultedCount = defaultedCount,
                    CompletedCount = completedCount,
                    TotalContributedAmount = circle.Members.Sum(m => m.TotalContributed.ToDecimal()),
                    TotalReceivedAmount = circle.Members.Sum(m => m.TotalReceived.ToDecimal()),
                    TotalDepositsHeld = circle.Members.Sum(m => m.DepositHeld.ToDecimal())
                }
            };

            return new BaseResult<WalletCircleMembersResponseDto>(
                HttpStatusCode.OK,
                "Circle members retrieved successfully.",
                response);
        }
    }
}

public sealed class WalletCircleMembersResponseDto
{
    public long SavingsCircleId { get; init; }
    public int CurrentRound { get; init; }
    public int TotalMembers { get; init; }
    public List<WalletCircleMemberItemDto> Members { get; init; } = new();
    public WalletCircleMemberSummaryDto Summary { get; init; } = new();
}

public sealed class WalletCircleMemberItemDto
{
    public long MemberId { get; init; }
    public string UserPublicId { get; init; } = string.Empty;
    public string? Identifier { get; init; }
    public string DisplayName { get; init; } = string.Empty;
    public string? Phone { get; init; }
    public string Status { get; init; } = string.Empty;
    public bool IsOrganizer { get; init; }
    public int? RotationPosition { get; init; }
    public DateTimeOffset JoinedAt { get; init; }
    public DateTimeOffset? AcceptedAt { get; init; }
    public decimal TotalContributed { get; init; }
    public decimal TotalReceived { get; init; }
    public decimal DepositHeld { get; init; }
    public int MissedContributions { get; init; }
    public bool HasReceivedPayout { get; init; }
    public DateTimeOffset? PayoutReceivedAt { get; init; }
    public bool IsRecipientThisRound { get; init; }
    public string ContributionStatusThisRound { get; init; } = string.Empty;
    public long? MemberWalletId { get; init; }
}

public sealed class WalletCircleMemberSummaryDto
{
    public int ActiveCount { get; init; }
    public int InvitedCount { get; init; }
    public int ExitedCount { get; init; }
    public int DefaultedCount { get; init; }
    public int CompletedCount { get; init; }
    public decimal TotalContributedAmount { get; init; }
    public decimal TotalReceivedAmount { get; init; }
    public decimal TotalDepositsHeld { get; init; }
}