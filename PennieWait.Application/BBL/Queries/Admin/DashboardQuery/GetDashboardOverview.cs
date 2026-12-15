using System.Net;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using PennieWait.Application.Interfaces.Persistence;
using PennieWait.Domain.Entities;
using PennieWait.Domain.Enums;
using PennieWait.Shared.Common.Results;

namespace PennieWait.Application.BBL.Queries.Admin.DashboardQuery;

public sealed class GetDashboardOverview
{
    public sealed class Query : IRequest<BaseResult<DashboardOverviewDto>>
    {
    }

    public sealed class DashboardOverviewDto
    {
        public int TotalUsers { get; init; }
        public int ActiveUsers { get; init; }
        public int NewUsersLast7Days { get; init; }

        public decimal TotalVolume { get; init; }
        public string Currency { get; init; } = "NGN";

        public int ActiveCircles { get; init; }
        public int PendingPayouts { get; init; }

        public int TotalWallets { get; init; }
        public decimal TotalLockedAmount { get; init; }
        public decimal TotalAvailableAmount { get; init; }

        public int TotalTransactions { get; init; }
        public int CompletedTransactions { get; init; }
        public int PendingTransactions { get; init; }
        public int FailedTransactions { get; init; }

        public int TotalCircles { get; init; }
        public int TotalReleaseRequests { get; init; }
        public int TotalTrusteeWallets { get; init; }
        public int PendingTrusteeInvites { get; init; }

        public int OpenFeedback { get; init; }
        public int ResolvedFeedback { get; init; }
        public decimal AverageRating { get; init; }
        public int LinkedBankAccounts { get; init; }
        public int VirtualAccounts { get; init; }

        public List<DailyVolumeDto> VolumeChart { get; init; } = new();
        public List<DailyCountDto> UserSignupsChart { get; init; } = new();
        public List<DailyCountDto> TransactionCountChart { get; init; } = new();

        public List<WalletBreakdownDto> WalletBreakdown { get; init; } = new();

        public List<RecentTransactionDto> RecentTransactions { get; init; } = new();
    }

    public sealed class DailyVolumeDto
    {
        public string Label { get; init; } = string.Empty;
        public DateTimeOffset Date { get; init; }
        public decimal Volume { get; init; }
    }

    public sealed class DailyCountDto
    {
        public string Label { get; init; } = string.Empty;
        public DateTimeOffset Date { get; init; }
        public int Count { get; init; }
    }

    public sealed class WalletBreakdownDto
    {
        public string Type { get; init; } = string.Empty;
        public int Count { get; init; }
        public decimal LockedAmount { get; init; }
        public decimal AvailableAmount { get; init; }
    }

    public sealed class RecentTransactionDto
    {
        public long Id { get; init; }
        public string Reference { get; init; } = string.Empty;
        public string UserFullName { get; init; } = string.Empty;
        public string Type { get; init; } = string.Empty;
        public string Status { get; init; } = string.Empty;
        public decimal Amount { get; init; }
        public string Currency { get; init; } = string.Empty;
        public DateTimeOffset CreatedAt { get; init; }
        public string RelativeTimeDisplay { get; init; } = string.Empty;
    }

    public sealed class Handler : IRequestHandler<Query, BaseResult<DashboardOverviewDto>>
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly ILogger<Handler> _logger;

        public Handler(IUnitOfWork unitOfWork, ILogger<Handler> logger)
        {
            _unitOfWork = unitOfWork;
            _logger = logger;
        }

        public async Task<BaseResult<DashboardOverviewDto>> Handle(
            Query request,
            CancellationToken cancellationToken)
        {
            var now = DateTimeOffset.UtcNow;
            var sevenDaysAgo = new DateTimeOffset(
                now.UtcDateTime.Date.AddDays(-7),
                TimeSpan.Zero);

            var totalUsers = await _unitOfWork.Query<User>()
                .AsNoTracking()
                .CountAsync(cancellationToken);

            var activeUsers = await _unitOfWork.Query<User>()
                .AsNoTracking()
                .CountAsync(u => u.AccountStatus == UserAccountStatus.Active, cancellationToken);

            var newUsersLast7Days = await _unitOfWork.Query<User>()
                .AsNoTracking()
                .CountAsync(u => u.CreatedAt >= sevenDaysAgo, cancellationToken);

            var wallets = await _unitOfWork.Query<Wallet>()
                .AsNoTracking()
                .Select(w => new
                {
                    w.Type,
                    w.LockedAmount,
                    w.AvailableAmount
                })
                .ToListAsync(cancellationToken);

            var totalWallets = wallets.Count;
            var totalLockedAmount = wallets.Sum(w => w.LockedAmount.ToDecimal());
            var totalAvailableAmount = wallets.Sum(w => w.AvailableAmount.ToDecimal());

            var walletBreakdown = wallets
                .GroupBy(w => w.Type)
                .Select(g => new WalletBreakdownDto
                {
                    Type = g.Key.ToString(),
                    Count = g.Count(),
                    LockedAmount = g.Sum(w => w.LockedAmount.ToDecimal()),
                    AvailableAmount = g.Sum(w => w.AvailableAmount.ToDecimal()),
                })
                .OrderByDescending(x => x.Count)
                .ToList();

            var txnByStatus = await _unitOfWork.Query<Transaction>()
                .AsNoTracking()
                .GroupBy(t => t.Status)
                .Select(g => new { Status = g.Key, Count = g.Count() })
                .ToListAsync(cancellationToken);

            var totalTransactions = txnByStatus.Sum(x => x.Count);
            var completedTransactions = txnByStatus
                .Where(x => x.Status == TransactionStatus.Completed)
                .Sum(x => x.Count);
            var failedTransactions = txnByStatus
                .Where(x => x.Status == TransactionStatus.Failed)
                .Sum(x => x.Count);
            var pendingTransactions = txnByStatus
                .Where(x => x.Status == TransactionStatus.Pending ||
                            x.Status == TransactionStatus.Processing)
                .Sum(x => x.Count);

            var completedAmounts = await _unitOfWork.Query<Transaction>()
                .AsNoTracking()
                .Where(t => t.Status == TransactionStatus.Completed)
                .Select(t => t.Amount)
                .ToListAsync(cancellationToken);
            var totalVolume = completedAmounts.Sum(a => a.ToDecimal());

            var totalCircles = await _unitOfWork.Query<SavingsCircle>()
                .AsNoTracking()
                .CountAsync(cancellationToken);

            var activeCircles = await _unitOfWork.Query<SavingsCircle>()
                .AsNoTracking()
                .CountAsync(c => c.Status == SavingsCircleStatus.Active, cancellationToken);

            var pendingPayouts = await _unitOfWork.Query<ReleaseRequest>()
                .AsNoTracking()
                .CountAsync(r => r.Status == ReleaseRequestStatus.Pending, cancellationToken);

            var totalReleaseRequests = await _unitOfWork.Query<ReleaseRequest>()
                .AsNoTracking()
                .CountAsync(cancellationToken);

            var totalTrusteeWallets = await _unitOfWork.Query<Wallet>()
                .AsNoTracking()
                .CountAsync(w => w.Type == WalletType.Trustee, cancellationToken);

            var pendingTrusteeInvites = await _unitOfWork.Query<WalletTrustee>()
                .AsNoTracking()
                .CountAsync(t => t.Status == WalletTrusteeStatus.Pending, cancellationToken);

            var feedbackRows = await _unitOfWork.Query<Feedback>()
                .AsNoTracking()
                .Select(f => new { f.IsDone, f.Rating })
                .ToListAsync(cancellationToken);

            var openFeedback = feedbackRows.Count(f => !f.IsDone);
            var resolvedFeedback = feedbackRows.Count(f => f.IsDone);
            var averageRating = feedbackRows.Any()
                ? Math.Round((decimal)feedbackRows.Average(f => f.Rating), 2)
                : 0m;

            var linkedBankAccounts = await _unitOfWork.Query<BankAccount>()
                .AsNoTracking()
                .CountAsync(cancellationToken);

            var virtualAccounts = await _unitOfWork.Query<VirtualAccount>()
                .AsNoTracking()
                .CountAsync(cancellationToken);

            var volumeRows = await _unitOfWork.Query<Transaction>()
                .AsNoTracking()
                .Where(t => t.Status == TransactionStatus.Completed && t.CreatedAt >= sevenDaysAgo)
                .Select(t => new { t.CreatedAt, t.Amount })
                .ToListAsync(cancellationToken);

            var volumeLookup = volumeRows
                .GroupBy(t => t.CreatedAt.UtcDateTime.Date)
                .ToDictionary(g => g.Key, g => g.Sum(x => x.Amount.ToDecimal()));

            var signupRows = await _unitOfWork.Query<User>()
                .AsNoTracking()
                .Where(u => u.CreatedAt >= sevenDaysAgo)
                .Select(u => u.CreatedAt)
                .ToListAsync(cancellationToken);

            var signupLookup = signupRows
                .GroupBy(d => d.UtcDateTime.Date)
                .ToDictionary(g => g.Key, g => g.Count());

            var txnChartRows = await _unitOfWork.Query<Transaction>()
                .AsNoTracking()
                .Where(t => t.CreatedAt >= sevenDaysAgo)
                .Select(t => t.CreatedAt)
                .ToListAsync(cancellationToken);

            var txnChartLookup = txnChartRows
                .GroupBy(d => d.UtcDateTime.Date)
                .ToDictionary(g => g.Key, g => g.Count());

            var volumeChart = new List<DailyVolumeDto>();
            var userSignupsChart = new List<DailyCountDto>();
            var transactionCountChart = new List<DailyCountDto>();

            for (var i = 6; i >= 0; i--)
            {
                var day = now.UtcDateTime.Date.AddDays(-i);
                var dayOffset = new DateTimeOffset(day, TimeSpan.Zero);
                var label = day.ToString("ddd");

                volumeLookup.TryGetValue(day, out var vol);
                volumeChart.Add(new DailyVolumeDto { Date = dayOffset, Label = label, Volume = vol });

                signupLookup.TryGetValue(day, out var signups);
                userSignupsChart.Add(new DailyCountDto { Date = dayOffset, Label = label, Count = signups });

                txnChartLookup.TryGetValue(day, out var txns);
                transactionCountChart.Add(new DailyCountDto { Date = dayOffset, Label = label, Count = txns });
            }

            var recentRows = await _unitOfWork.Query<Transaction>()
                .AsNoTracking()
                .OrderByDescending(t => t.CreatedAt)
                .Take(5)
                .Select(t => new
                {
                    t.Id,
                    t.Reference,
                    t.UserPublicId,
                    t.Type,
                    t.Status,
                    t.Amount,
                    t.CreatedAt,
                    User = _unitOfWork.Query<User>()
                        .AsNoTracking()
                        .Where(u => u.PublicId == t.UserPublicId)
                        .Select(u => new { u.FirstName, u.OtherNames, u.LastName })
                        .FirstOrDefault()
                })
                .ToListAsync(cancellationToken);

            var recentTransactions = recentRows
                .Select(t => new RecentTransactionDto
                {
                    Id = t.Id,
                    Reference = t.Reference ?? "—",
                    UserFullName = t.User == null
                        ? "Unknown"
                        : string.Join(" ", new[]
                        {
                            t.User.FirstName, t.User.OtherNames, t.User.LastName
                        }.Where(s => !string.IsNullOrWhiteSpace(s))),
                    Type = t.Type.ToString(),
                    Status = t.Status.ToString(),
                    Amount = t.Amount.ToDecimal(),
                    Currency = t.Amount.Currency,
                    CreatedAt = t.CreatedAt,
                    RelativeTimeDisplay = ToRelativeTime(t.CreatedAt, now),
                })
                .ToList();

            var dto = new DashboardOverviewDto
            {
                TotalUsers = totalUsers,
                ActiveUsers = activeUsers,
                NewUsersLast7Days = newUsersLast7Days,
                TotalVolume = totalVolume,
                Currency = "NGN",
                ActiveCircles = activeCircles,
                PendingPayouts = pendingPayouts,

                TotalWallets = totalWallets,
                TotalLockedAmount = totalLockedAmount,
                TotalAvailableAmount = totalAvailableAmount,
                TotalTransactions = totalTransactions,
                CompletedTransactions = completedTransactions,
                PendingTransactions = pendingTransactions,
                FailedTransactions = failedTransactions,
                TotalCircles = totalCircles,
                TotalReleaseRequests = totalReleaseRequests,
                TotalTrusteeWallets = totalTrusteeWallets,
                PendingTrusteeInvites = pendingTrusteeInvites,

                OpenFeedback = openFeedback,
                ResolvedFeedback = resolvedFeedback,
                AverageRating = averageRating,
                LinkedBankAccounts = linkedBankAccounts,
                VirtualAccounts = virtualAccounts,

                VolumeChart = volumeChart,
                UserSignupsChart = userSignupsChart,
                TransactionCountChart = transactionCountChart,
                WalletBreakdown = walletBreakdown,
                RecentTransactions = recentTransactions,
            };

            return new BaseResult<DashboardOverviewDto>(
                HttpStatusCode.OK,
                "Dashboard overview retrieved successfully.",
                dto);
        }

        private static string ToRelativeTime(DateTimeOffset then, DateTimeOffset now)
        {
            var diff = now - then;

            if (diff.TotalSeconds < 60) return "Just now";
            if (diff.TotalMinutes < 60)
                return $"{(int)diff.TotalMinutes} min{(diff.TotalMinutes >= 2 ? "s" : "")} ago";
            if (diff.TotalHours < 24)
                return $"{(int)diff.TotalHours} hour{(diff.TotalHours >= 2 ? "s" : "")} ago";
            if (diff.TotalDays < 2) return "Yesterday";
            if (diff.TotalDays < 7) return $"{(int)diff.TotalDays} days ago";

            return then.ToString("MMM d, yyyy");
        }
    }
}