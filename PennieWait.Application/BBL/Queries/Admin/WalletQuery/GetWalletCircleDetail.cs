using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Text.Json;
using MediatR;
using Microsoft.EntityFrameworkCore;
using PennieWait.Application.Interfaces.Persistence;
using PennieWait.Application.Interfaces.Service;
using PennieWait.Domain.Entities;
using PennieWait.Domain.Enums;
using PennieWait.Shared.Common.Results;

namespace PennieWait.Application.BBL.Queries.Admin.WalletQuery;

public sealed class GetWalletCircleDetail
{
    public sealed class Query : IRequest<BaseResult<WalletCircleDetailDto>>
    {
        [Required]
        public long WalletId { get; init; }
    }

    public sealed class WalletCircleDetailDto
    {
        public long SavingsCircleId { get; init; }
        public string? Description { get; init; }
        public string OrganizerUserPublicId { get; init; } = string.Empty;
        public string OrganizerFullName { get; init; } = string.Empty;
        public string OrganizerEmail { get; init; } = string.Empty;
        public string OrganizerPhone { get; init; } = string.Empty;
        public decimal ContributionAmount { get; init; }
        public string Currency { get; init; } = string.Empty;
        public string Frequency { get; init; } = string.Empty;
        public string FrequencyDescription { get; init; } = string.Empty;
        public string Time { get; init; } = string.Empty;
        public int MemberCount { get; init; }
        public decimal DepositAmount { get; init; }
        public bool AllowPenalty { get; init; }
        public decimal PenaltyAmount { get; init; }
        public string PenaltyAmountFrom { get; init; } = string.Empty;
        public int GracePeriodHours { get; init; }
        public string RotationStrategy { get; init; } = string.Empty;
        public DateTimeOffset? StartDate { get; init; }
        public string StartPolicy { get; init; } = string.Empty;
        public bool ModeratorStartsCircle { get; init; }
        public DateTimeOffset? NextCollectionDate { get; init; }
        public DateTimeOffset? NextPayoutDate { get; init; }
        public bool InviteOnly { get; init; }
        public string? InviteCode { get; init; }
        public string CircleStatus { get; init; } = string.Empty;
        public DateTimeOffset? CircleCompletedAt { get; init; }
        public CircleSummaryDto Summary { get; init; } = new();
    }

    public sealed class CircleSummaryDto
    {
        public int TotalMembers { get; init; }
        public int AcceptedCount { get; init; }
        public int InvitedCount { get; init; }
        public int OtherCount { get; init; }
        public decimal TotalContributedAmount { get; init; }
        public decimal TotalReceivedAmount { get; init; }
        public decimal TotalDepositsHeld { get; init; }
        public decimal TotalPoolAmount { get; init; }
    }

    public sealed class Handler : IRequestHandler<Query, BaseResult<WalletCircleDetailDto>>
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly ISavingsCircleService _savingsCircleService;

        public Handler(
            IUnitOfWork unitOfWork,
            ISavingsCircleService savingsCircleService)
        {
            _unitOfWork = unitOfWork;
            _savingsCircleService = savingsCircleService;
        }

        public async Task<BaseResult<WalletCircleDetailDto>> Handle(
            Query request,
            CancellationToken cancellationToken)
        {
            if (request.WalletId <= 0)
            {
                return new BaseResult<WalletCircleDetailDto>(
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
                return new BaseResult<WalletCircleDetailDto>(
                    HttpStatusCode.NotFound,
                    "Wallet not found.");
            }

            if (wallet.SavingsCircleId == null)
            {
                return new BaseResult<WalletCircleDetailDto>(
                    HttpStatusCode.NotFound,
                    "Wallet is not linked to a savings circle.");
            }

            var circle = await _unitOfWork.Query<SavingsCircle>()
                .AsNoTracking()
                .IgnoreQueryFilters()
                .Where(c => c.Id == wallet.SavingsCircleId.Value)
                .Select(c => new
                {
                    c.Id,
                    c.Description,
                    c.OrganizerUserPublicId,
                    c.ContributionAmount,
                    c.Frequency,
                    c.FrequencyConfig,
                    c.MemberCount,
                    c.DepositAmount,
                    c.AllowPenalty,
                    c.PenaltyAmount,
                    c.PenaltyAmountFrom,
                    c.GracePeriodHours,
                    c.RotationStrategy,
                    c.StartDate,
                    c.StartPolicy,
                    c.ModeratorStartsCircle,
                    c.NextCollectionDate,
                    c.NextPayoutDate,
                    c.InviteOnly,
                    c.InviteCode,
                    c.Status,
                    c.CompletedAt
                })
                .FirstOrDefaultAsync(cancellationToken);

            if (circle == null)
            {
                return new BaseResult<WalletCircleDetailDto>(
                    HttpStatusCode.NotFound,
                    "Savings circle not found.");
            }

            var organizer = await _unitOfWork.Query<User>()
                .AsNoTracking()
                .Where(u => u.PublicId == circle.OrganizerUserPublicId)
                .Select(u => new
                {
                    u.FirstName,
                    u.LastName,
                    u.OtherNames,
                    u.Email,
                    u.PhoneNumber
                })
                .FirstOrDefaultAsync(cancellationToken);

            var organizerFullName = organizer == null
                ? string.Empty
                : string.Join(" ", new[]
                {
                    organizer.FirstName,
                    organizer.OtherNames,
                    organizer.LastName
                }.Where(s => !string.IsNullOrWhiteSpace(s)));

            var time = ExtractTime(circle.FrequencyConfig);

            var frequencyDescription = _savingsCircleService.HumanizeFrequency(
                circle.Frequency,
                circle.FrequencyConfig ?? string.Empty);

            var memberRows = await _unitOfWork.Query<CircleMember>()
                .AsNoTracking()
                .Where(m => m.SavingsCircleId == circle.Id)
                .Select(m => new
                {
                    m.Status,
                    m.TotalContributed,
                    m.TotalReceived,
                    m.DepositHeld
                })
                .ToListAsync(cancellationToken);

            var acceptedCount = memberRows.Count(m => m.Status == CircleMemberStatus.Active);
            var invitedCount = memberRows.Count(m => m.Status == CircleMemberStatus.Invited);

            var summary = new CircleSummaryDto
            {
                TotalMembers = memberRows.Count,
                AcceptedCount = acceptedCount,
                InvitedCount = invitedCount,
                OtherCount = memberRows.Count - acceptedCount - invitedCount,
                TotalContributedAmount = memberRows.Sum(m => m.TotalContributed.ToDecimal()),
                TotalReceivedAmount = memberRows.Sum(m => m.TotalReceived.ToDecimal()),
                TotalDepositsHeld = memberRows.Sum(m => m.DepositHeld.ToDecimal()),
                TotalPoolAmount = circle.ContributionAmount.ToDecimal() * circle.MemberCount
            };

            var response = new WalletCircleDetailDto
            {
                SavingsCircleId = circle.Id,
                Description = circle.Description,
                OrganizerUserPublicId = circle.OrganizerUserPublicId,
                OrganizerFullName = organizerFullName,
                OrganizerEmail = organizer?.Email ?? string.Empty,
                OrganizerPhone = organizer?.PhoneNumber ?? string.Empty,
                ContributionAmount = circle.ContributionAmount.ToDecimal(),
                Currency = circle.ContributionAmount.Currency,
                Frequency = circle.Frequency.ToString(),
                FrequencyDescription = frequencyDescription,
                Time = time,
                MemberCount = circle.MemberCount,
                DepositAmount = circle.DepositAmount.ToDecimal(),
                AllowPenalty = circle.AllowPenalty,
                PenaltyAmount = circle.PenaltyAmount.ToDecimal(),
                PenaltyAmountFrom = circle.PenaltyAmountFrom.ToString(),
                GracePeriodHours = circle.GracePeriodHours,
                RotationStrategy = circle.RotationStrategy.ToString(),
                StartDate = circle.StartDate,
                StartPolicy = circle.StartPolicy.ToString(),
                ModeratorStartsCircle = circle.ModeratorStartsCircle,
                NextCollectionDate = circle.NextCollectionDate,
                NextPayoutDate = circle.NextPayoutDate,
                InviteOnly = circle.InviteOnly,
                InviteCode = circle.InviteCode,
                CircleStatus = circle.Status.ToString(),
                CircleCompletedAt = circle.CompletedAt,
                Summary = summary
            };

            return new BaseResult<WalletCircleDetailDto>(
                HttpStatusCode.OK,
                "Circle details retrieved successfully.",
                response);
        }

        private static string ExtractTime(string? configJson)
        {
            if (string.IsNullOrWhiteSpace(configJson))
                return string.Empty;

            try
            {
                using var doc = JsonDocument.Parse(configJson);
                foreach (var prop in doc.RootElement.EnumerateObject())
                {
                    if (string.Equals(prop.Name, "time", StringComparison.OrdinalIgnoreCase) &&
                        prop.Value.ValueKind == JsonValueKind.String)
                    {
                        return prop.Value.GetString() ?? string.Empty;
                    }
                }
            }
            catch (JsonException)
            {
            }

            return string.Empty;
        }
    }
}