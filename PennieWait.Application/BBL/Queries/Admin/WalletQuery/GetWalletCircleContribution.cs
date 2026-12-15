using System.ComponentModel.DataAnnotations;
using System.Net;
using MediatR;
using Microsoft.EntityFrameworkCore;
using PennieWait.Application.Interfaces.Persistence;
using PennieWait.Domain.Entities;
using PennieWait.Domain.Enums;
using PennieWait.Shared.Common.Results;

namespace PennieWait.Application.BBL.Queries.Admin.WalletQuery;

public sealed class GetWalletCircleContributions
{
    public sealed class Query : IRequest<BaseResult<WalletCircleContributionsResponseDto>>
    {
        [Required]
        public long WalletId { get; init; }

        public long? RoundId { get; init; }

        public int? RoundNumber { get; init; }

        public string? StatusFilter { get; init; }
    }

    public sealed class Handler : IRequestHandler<Query, BaseResult<WalletCircleContributionsResponseDto>>
    {
        private readonly IUnitOfWork _unitOfWork;

        public Handler(IUnitOfWork unitOfWork)
        {
            _unitOfWork = unitOfWork;
        }

        public async Task<BaseResult<WalletCircleContributionsResponseDto>> Handle(
            Query request,
            CancellationToken cancellationToken)
        {
            if (request.WalletId <= 0)
            {
                return new BaseResult<WalletCircleContributionsResponseDto>(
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
                return new BaseResult<WalletCircleContributionsResponseDto>(
                    HttpStatusCode.NotFound,
                    "Wallet not found.");
            }

            if (wallet.Type != WalletType.Circle || wallet.SavingsCircleId == null)
            {
                return new BaseResult<WalletCircleContributionsResponseDto>(
                    HttpStatusCode.BadRequest,
                    "This wallet is not linked to a savings circle.");
            }

            var circle = await _unitOfWork.Query<SavingsCircle>()
                .AsNoTracking()
                .IgnoreQueryFilters()
                .Where(c => c.Id == wallet.SavingsCircleId.Value)
                .Select(c => new
                {
                    c.Id,
                    c.MemberCount,
                    c.ContributionAmount
                })
                .FirstOrDefaultAsync(cancellationToken);

            if (circle == null)
            {
                return new BaseResult<WalletCircleContributionsResponseDto>(
                    HttpStatusCode.NotFound,
                    "The circle linked to this wallet no longer exists.");
            }

            var roundQuery = _unitOfWork.Query<CircleRound>()
                .AsNoTracking()
                .Where(r => r.SavingsCircleId == circle.Id);

            if (request.RoundId.HasValue)
            {
                roundQuery = roundQuery.Where(r => r.Id == request.RoundId.Value);
            }
            else if (request.RoundNumber.HasValue)
            {
                roundQuery = roundQuery.Where(r => r.RoundNumber == request.RoundNumber.Value);
            }

            var rounds = await roundQuery
                .OrderBy(r => r.RoundNumber)
                .Select(r => new
                {
                    r.Id,
                    r.RoundNumber,
                    r.Status,
                    r.CollectionDate,
                    r.PayoutDate
                })
                .ToListAsync(cancellationToken);

            if (rounds.Count == 0)
            {
                return new BaseResult<WalletCircleContributionsResponseDto>(
                    HttpStatusCode.OK,
                    "No contributions found.",
                    new WalletCircleContributionsResponseDto
                    {
                        SavingsCircleId = circle.Id,
                        Rounds = new List<WalletCircleContributionsRoundDto>()
                    });
            }

            var roundIds = rounds.Select(r => r.Id).ToList();

            var contributions = await _unitOfWork.Query<Contribution>()
                .AsNoTracking()
                .Include(c => c.CircleMember)
                .Where(c => roundIds.Contains(c.CircleRoundId))
                .OrderBy(c => c.CircleRoundId)
                .ThenBy(c => c.CircleMember.DisplayName)
                .ToListAsync(cancellationToken);

            var requestedStatus = (request.StatusFilter ?? "all").Trim().ToLowerInvariant();

            if (requestedStatus != "all")
            {
                contributions = contributions
                    .Where(c =>
                        string.Equals(
                            c.Status.ToString(),
                            request.StatusFilter,
                            StringComparison.OrdinalIgnoreCase))
                    .ToList();
            }

            var contributionsByRound = contributions
                .GroupBy(c => c.CircleRoundId)
                .ToDictionary(g => g.Key, g => g.ToList());

            var roundDtos = new List<WalletCircleContributionsRoundDto>();

            foreach (var round in rounds.OrderBy(r => r.RoundNumber))
            {
                contributionsByRound.TryGetValue(round.Id, out var roundContribs);
                roundContribs ??= new List<Contribution>();

                var items = roundContribs
                    .Select(c => new WalletCircleContributionItemDto
                    {
                        ContributionId = c.Id,
                        MemberId = c.CircleMemberId,
                        UserPublicId = c.CircleMember?.UserPublicId ?? string.Empty,
                        DisplayName = c.CircleMember?.DisplayName ?? "Member",
                        Identifier = c.CircleMember?.Identifier,
                        Phone = c.CircleMember?.Phone,
                        Amount = c.Amount.ToDecimal(),
                        Currency = c.Amount.Currency,
                        Status = c.Status.ToString(),
                        CollectedAt = c.CollectedAt,
                        CreatedAt = c.CreatedAt
                    })
                    .OrderBy(c => c.DisplayName)
                    .ToList();

                var collected = items
                    .Where(i => i.Status == ContributionStatus.Collected.ToString())
                    .ToList();

                roundDtos.Add(new WalletCircleContributionsRoundDto
                {
                    RoundId = round.Id,
                    RoundNumber = round.RoundNumber,
                    State = round.Status.ToString(),
                    CollectionDate = round.CollectionDate,
                    PayoutDate = round.PayoutDate,
                    ContributionCount = items.Count,
                    CollectedCount = collected.Count,
                    ExpectedCount = circle.MemberCount,
                    ExpectedAmount = circle.ContributionAmount.ToDecimal() * circle.MemberCount,
                    CollectedAmount = collected.Sum(c => c.Amount),
                    Contributions = items
                });
            }

            var response = new WalletCircleContributionsResponseDto
            {
                SavingsCircleId = circle.Id,
                TotalContributions = roundDtos.Sum(r => r.ContributionCount),
                TotalCollectedCount = roundDtos.Sum(r => r.CollectedCount),
                TotalCollectedAmount = roundDtos.Sum(r => r.CollectedAmount),
                Rounds = roundDtos
            };

            return new BaseResult<WalletCircleContributionsResponseDto>(
                HttpStatusCode.OK,
                "Circle contributions retrieved successfully.",
                response);
        }
    }
}

public sealed class WalletCircleContributionsResponseDto
{
    public long SavingsCircleId { get; init; }
    public int TotalContributions { get; init; }
    public int TotalCollectedCount { get; init; }
    public decimal TotalCollectedAmount { get; init; }
    public List<WalletCircleContributionsRoundDto> Rounds { get; init; } = new();
}

public sealed class WalletCircleContributionsRoundDto
{
    public long RoundId { get; init; }
    public int RoundNumber { get; init; }
    public string State { get; init; } = string.Empty;
    public DateTimeOffset CollectionDate { get; init; }
    public DateTimeOffset PayoutDate { get; init; }
    public int ContributionCount { get; init; }
    public int CollectedCount { get; init; }
    public int ExpectedCount { get; init; }
    public decimal ExpectedAmount { get; init; }
    public decimal CollectedAmount { get; init; }
    public List<WalletCircleContributionItemDto> Contributions { get; init; } = new();
}

public sealed class WalletCircleContributionItemDto
{
    public long ContributionId { get; init; }
    public long MemberId { get; init; }
    public string UserPublicId { get; init; } = string.Empty;
    public string DisplayName { get; init; } = string.Empty;
    public string? Identifier { get; init; }
    public string? Phone { get; init; }
    public decimal Amount { get; init; }
    public string Currency { get; init; } = string.Empty;
    public string Status { get; init; } = string.Empty;
    public DateTimeOffset? CollectedAt { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
}