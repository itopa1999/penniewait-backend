using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Text.Json;
using MediatR;
using Microsoft.EntityFrameworkCore;
using PennieWait.Application.Interfaces.Persistence;
using PennieWait.Domain.Entities;
using PennieWait.Domain.Enums;
using PennieWait.Shared.Common.Results;

namespace PennieWait.Application.BBL.Queries.Admin.WalletQuery;

public sealed class GetWalletCircleRound
{
    public sealed class Query : IRequest<BaseResult<WalletCircleRoundsResponseDto>>
    {
        [Required]
        public long WalletId { get; init; }
    }

    public sealed class Handler : IRequestHandler<Query, BaseResult<WalletCircleRoundsResponseDto>>
    {
        private readonly IUnitOfWork _unitOfWork;

        public Handler(IUnitOfWork unitOfWork)
        {
            _unitOfWork = unitOfWork;
        }

        public async Task<BaseResult<WalletCircleRoundsResponseDto>> Handle(
            Query request,
            CancellationToken cancellationToken)
        {
            if (request.WalletId <= 0)
            {
                return new BaseResult<WalletCircleRoundsResponseDto>(
                    HttpStatusCode.BadRequest,
                    "Invalid wallet ID.");
            }

            var wallet = await _unitOfWork.Query<Wallet>()
                .AsNoTracking()
                .IgnoreQueryFilters()
                .Where(w => w.Id == request.WalletId && w.Type == WalletType.Circle)
                .Select(w => new
                {
                    w.Id,
                    w.Type,
                    w.SavingsCircleId
                })
                .FirstOrDefaultAsync(cancellationToken);

            if (wallet == null)
            {
                return new BaseResult<WalletCircleRoundsResponseDto>(
                    HttpStatusCode.NotFound,
                    "Wallet not found.");
            }

            if (wallet.Type != WalletType.Circle || wallet.SavingsCircleId == null)
            {
                return new BaseResult<WalletCircleRoundsResponseDto>(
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
                return new BaseResult<WalletCircleRoundsResponseDto>(
                    HttpStatusCode.NotFound,
                    "The circle linked to this wallet no longer exists.");
            }

            var rounds = await _unitOfWork.Query<CircleRound>()
                .AsNoTracking()
                .Include(r => r.Contributions)
                .Where(r => r.SavingsCircleId == circle.Id)
                .OrderBy(r => r.RoundNumber)
                .ToListAsync(cancellationToken);

            var paidRounds = rounds
                .Where(r => r.Status == CircleRoundStatus.PaidOut)
                .OrderBy(r => r.RoundNumber)
                .ToList();

            var currentRoundEntity = rounds
                .Where(r =>
                    r.Status == CircleRoundStatus.Pending ||
                    r.Status == CircleRoundStatus.Collecting)
                .OrderByDescending(r => r.RoundNumber)
                .FirstOrDefault();

            var activeMembers = circle.Members
                .Where(m => m.Status == CircleMemberStatus.Active)
                .ToList();

            var membersByPublicId = circle.Members
                .Where(m => !string.IsNullOrWhiteSpace(m.UserPublicId))
                .ToDictionary(m => m.UserPublicId!, m => m);

            var membersByPosition = activeMembers
                .Where(m => m.RotationPosition.HasValue)
                .ToDictionary(m => m.RotationPosition!.Value, m => m);

            var roundItems = new List<WalletCircleRoundItemDto>();

            foreach (var round in rounds)
            {
                roundItems.Add(BuildDbRoundItem(round, circle, membersByPublicId));
            }

            DateTimeOffset? futureAnchor = null;
            var nextRoundNumber = 0;

            if (currentRoundEntity is not null)
            {
                futureAnchor = currentRoundEntity.PayoutDate;
                nextRoundNumber = currentRoundEntity.RoundNumber + 1;
            }
            else if (paidRounds.Count > 0 &&
                circle.Status == SavingsCircleStatus.Active)
            {
                var lastPaid = paidRounds[paidRounds.Count - 1];
                futureAnchor = lastPaid.PayoutDate;
                nextRoundNumber = lastPaid.RoundNumber + 1;
            }

            if (
                circle.Status == SavingsCircleStatus.Active &&
                futureAnchor.HasValue &&
                nextRoundNumber > 0 &&
                nextRoundNumber <= circle.MemberCount)
            {
                var futureCount = circle.MemberCount - nextRoundNumber + 1;

                var futureDates = ComputeUpcomingRoundDates(
                    circle.Frequency,
                    circle.FrequencyConfig,
                    futureAnchor.Value,
                    futureCount);

                for (var i = 0; i < futureDates.Count; i++)
                {
                    var roundNumber = nextRoundNumber + i;

                    membersByPosition.TryGetValue(roundNumber, out var recipientMember);

                    roundItems.Add(new WalletCircleRoundItemDto
                    {
                        RoundNumber = roundNumber,
                        State = "Upcoming",
                        Recipient = recipientMember is null
                            ? null
                            : new WalletCircleRoundRecipientDto
                            {
                                MemberId = recipientMember.Id,
                                UserPublicId = recipientMember.UserPublicId ?? string.Empty,
                                DisplayName = recipientMember.DisplayName ?? "Member",
                                RotationPosition = recipientMember.RotationPosition,
                                Status = recipientMember.Status.ToString()
                            },
                        PoolTarget = circle.ContributionAmount.ToDecimal() * circle.MemberCount,
                        PooledAmount = 0m,
                        PaidOutAmount = 0m,
                        ContributedCount = 0,
                        CollectionDate = futureDates[i],
                        PayoutDate = futureDates[i],
                        PaidOutAt = null
                    });
                }
            }

            roundItems = roundItems.OrderBy(r => r.RoundNumber).ToList();

            int currentRound;
            if (currentRoundEntity is not null)
                currentRound = currentRoundEntity.RoundNumber;
            else if (paidRounds.Count > 0)
                currentRound = paidRounds[paidRounds.Count - 1].RoundNumber;
            else
                currentRound = 0;

            var response = new WalletCircleRoundsResponseDto
            {
                SavingsCircleId = circle.Id,
                CurrentRound = currentRound,
                TotalRounds = circle.MemberCount,
                TotalCollected = rounds
                    .SelectMany(r => r.Contributions)
                    .Where(c => c.Status == ContributionStatus.Collected)
                    .Sum(c => c.Amount.ToDecimal()),
                TotalPaidOut = paidRounds.Sum(r => r.PaidOutAmount.ToDecimal()),
                Rounds = roundItems
            };

            return new BaseResult<WalletCircleRoundsResponseDto>(
                HttpStatusCode.OK,
                "Circle rounds retrieved successfully.",
                response);
        }

        private static WalletCircleRoundItemDto BuildDbRoundItem(
            CircleRound round,
            SavingsCircle circle,
            Dictionary<string, CircleMember> membersByPublicId)
        {
            WalletCircleRoundRecipientDto? recipient = null;
            if (!string.IsNullOrWhiteSpace(round.RecipientUserPublicId) &&
                membersByPublicId.TryGetValue(round.RecipientUserPublicId, out var recipientMember))
            {
                recipient = new WalletCircleRoundRecipientDto
                {
                    MemberId = recipientMember.Id,
                    UserPublicId = recipientMember.UserPublicId ?? string.Empty,
                    DisplayName = recipientMember.DisplayName ?? "Member",
                    RotationPosition = recipientMember.RotationPosition,
                    Status = recipientMember.Status.ToString()
                };
            }

            var paidContributions = round.Contributions
                .Where(c => c.Status == ContributionStatus.Collected)
                .ToList();

            var pooledAmount = paidContributions.Sum(c => c.Amount.ToDecimal());
            var contributedCount = paidContributions.Count;

            var state = round.Status switch
            {
                CircleRoundStatus.PaidOut => "PaidOut",
                CircleRoundStatus.Collecting => "Collecting",
                CircleRoundStatus.Pending => "Pending",
                _ => round.Status.ToString()
            };

            return new WalletCircleRoundItemDto
            {
                RoundId = round.Id,
                RoundNumber = round.RoundNumber,
                State = state,
                Recipient = recipient,
                PoolTarget = circle.ContributionAmount.ToDecimal() * circle.MemberCount,
                PooledAmount = pooledAmount,
                PaidOutAmount = round.PaidOutAmount.ToDecimal(),
                ContributedCount = contributedCount,
                CollectionDate = round.CollectionDate,
                PayoutDate = round.PayoutDate,
                PaidOutAt = round.PaidOutAt
            };
        }

        private static List<DateTimeOffset> ComputeUpcomingRoundDates(
            ContributionFrequency frequency,
            string frequencyConfig,
            DateTimeOffset fromDate,
            int count)
        {
            var dates = new List<DateTimeOffset>();
            if (count <= 0) return dates;

            FrequencyConfigDto? config = null;
            if (!string.IsNullOrWhiteSpace(frequencyConfig))
            {
                try
                {
                    config = JsonSerializer.Deserialize<FrequencyConfigDto>(
                        frequencyConfig,
                        new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                }
                catch (JsonException)
                {
                    config = null;
                }
            }

            var time = ParseTimeOfDay(config?.Time) ?? TimeSpan.FromHours(9);

            switch (frequency)
            {
                case ContributionFrequency.Daily:
                    {
                        var daysOfWeek = config?.DaysOfWeek is { Count: > 0 }
                            ? new HashSet<int>(config.DaysOfWeek.Where(d => d is >= 1 and <= 7))
                            : null;

                        var cursor = fromDate;
                        var guard = 0;
                        while (dates.Count < count && guard < count * 14)
                        {
                            guard++;
                            cursor = cursor.AddDays(1);

                            if (daysOfWeek is not null)
                            {
                                var isoDow = ToIsoDow(cursor);
                                if (!daysOfWeek.Contains(isoDow))
                                    continue;
                            }

                            dates.Add(AtTimeOfDay(cursor, time));
                        }
                        break;
                    }

                case ContributionFrequency.Weekly:
                    {
                        var daysOfWeek = config?.DaysOfWeek is { Count: > 0 }
                            ? config.DaysOfWeek
                                .Where(d => d is >= 1 and <= 7)
                                .Distinct()
                                .OrderBy(d => d)
                                .ToList()
                            : new List<int> { ToIsoDow(fromDate) };

                        var cursor = fromDate;
                        var guard = 0;
                        while (dates.Count < count && guard < count * 28)
                        {
                            guard++;
                            cursor = cursor.AddDays(1);
                            var isoDow = ToIsoDow(cursor);

                            if (!daysOfWeek.Contains(isoDow))
                                continue;

                            dates.Add(AtTimeOfDay(cursor, time));
                        }
                        break;
                    }

                case ContributionFrequency.Monthly:
                    {
                        var datesOfMonth = config?.DatesOfMonth is { Count: > 0 }
                            ? config.DatesOfMonth
                                .Where(d => d is >= 1 and <= 31)
                                .Distinct()
                                .OrderBy(d => d)
                                .ToList()
                            : new List<int> { fromDate.Day };

                        var includeLastDay = config?.IsLastDayOfMonth ?? false;

                        var cursor = new DateTimeOffset(
                            fromDate.Year, fromDate.Month, 1, 0, 0, 0, fromDate.Offset);

                        var guard = 0;
                        while (dates.Count < count && guard < count * 24)
                        {
                            guard++;

                            var daysInMonth = DateTime.DaysInMonth(cursor.Year, cursor.Month);

                            foreach (var dom in datesOfMonth)
                            {
                                if (dom > daysInMonth) continue;

                                var candidate = new DateTimeOffset(
                                    cursor.Year, cursor.Month, dom, 0, 0, 0, fromDate.Offset);

                                if (candidate <= fromDate) continue;

                                dates.Add(AtTimeOfDay(candidate, time));
                                if (dates.Count >= count) break;
                            }

                            if (dates.Count >= count) break;

                            if (includeLastDay)
                            {
                                var lastDay = new DateTimeOffset(
                                    cursor.Year, cursor.Month, daysInMonth, 0, 0, 0, fromDate.Offset);

                                if (lastDay > fromDate &&
                                    !datesOfMonth.Contains(daysInMonth) &&
                                    dates.Count < count)
                                {
                                    dates.Add(AtTimeOfDay(lastDay, time));
                                }
                            }

                            cursor = cursor.AddMonths(1);
                        }
                        break;
                    }

                default:
                    {
                        var cursor = fromDate;
                        for (var i = 0; i < count; i++)
                        {
                            cursor = cursor.AddDays(7);
                            dates.Add(AtTimeOfDay(cursor, time));
                        }
                        break;
                    }
            }

            return dates
                .OrderBy(d => d)
                .Take(count)
                .ToList();
        }

        private static int ToIsoDow(DateTimeOffset d) =>
            d.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)d.DayOfWeek;

        private static DateTimeOffset AtTimeOfDay(DateTimeOffset d, TimeSpan time) =>
            new(d.Year, d.Month, d.Day,
                time.Hours, time.Minutes, 0, d.Offset);

        private static TimeSpan? ParseTimeOfDay(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return null;
            var parts = raw.Split(':');
            if (parts.Length < 2) return null;
            if (!int.TryParse(parts[0], out var h)) return null;
            if (!int.TryParse(parts[1], out var m)) return null;
            if (h is < 0 or > 23 || m is < 0 or > 59) return null;
            return new TimeSpan(h, m, 0);
        }

        private sealed class FrequencyConfigDto
        {
            public string? Type { get; set; }
            public List<int>? DaysOfWeek { get; set; }
            public List<int>? DatesOfMonth { get; set; }
            public bool IsLastDayOfMonth { get; set; }
            public string? Time { get; set; }
        }
    }
}

public sealed class WalletCircleRoundsResponseDto
{
    public long SavingsCircleId { get; init; }
    public int CurrentRound { get; init; }
    public int TotalRounds { get; init; }
    public decimal TotalCollected { get; init; }
    public decimal TotalPaidOut { get; init; }
    public List<WalletCircleRoundItemDto> Rounds { get; init; } = new();
}

public sealed class WalletCircleRoundItemDto
{
    public long RoundId { get; init; }
    public int RoundNumber { get; init; }
    public string State { get; init; } = string.Empty;
    public WalletCircleRoundRecipientDto? Recipient { get; init; }
    public decimal PoolTarget { get; init; }
    public decimal PooledAmount { get; init; }
    public decimal PaidOutAmount { get; init; }
    public int ContributedCount { get; init; }
    public DateTimeOffset CollectionDate { get; init; }
    public DateTimeOffset PayoutDate { get; init; }
    public DateTimeOffset? PaidOutAt { get; init; }
}

public sealed class WalletCircleRoundRecipientDto
{
    public long MemberId { get; init; }
    public string UserPublicId { get; init; } = string.Empty;
    public string DisplayName { get; init; } = string.Empty;
    public int? RotationPosition { get; init; }
    public string Status { get; init; } = string.Empty;
}