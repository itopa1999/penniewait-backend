using System.ComponentModel.DataAnnotations;
using System.Net;
using MediatR;
using Microsoft.EntityFrameworkCore;
using PennieWait.Application.BBL.Queries.AccountWallet;
using PennieWait.Application.Interfaces.Persistence;
using PennieWait.Domain.Entities;
using PennieWait.Domain.Enums;
using PennieWait.Shared.Common.Results;

namespace PennieWait.Application.BBL.Queries.Admin.WalletQuery;

public sealed class GetWalletRelease
{
    public sealed class Query : IRequest<BaseResult<WalletReleasesDto>>
    {
        [Required]
        public long WalletId { get; init; }
    }

    public sealed class WalletReleasesDto
    {
        public long WalletId { get; init; }
        public int TotalCount { get; init; }

        public List<ReleaseItemDto> Releases { get; init; } = new();

        public List<ReleaseItemDto> Pending { get; init; } = new();
        public List<ReleaseItemDto> Upcoming { get; init; } = new();
        public List<ReleaseItemDto> Completed { get; init; } = new();
        public List<ReleaseItemDto> Failed { get; init; } = new();
        public List<ReleaseItemDto> Projected { get; init; } = new();
    }

    public sealed class ReleaseItemDto
    {
        public long? Id { get; init; }
        public decimal Amount { get; init; }
        public string Currency { get; init; } = string.Empty;
        public string Status { get; init; } = string.Empty;
        public DateTimeOffset ScheduledFor { get; init; }
        public string ScheduledForDisplay { get; init; } = string.Empty;
        public DateTimeOffset? ReleasedAt { get; init; }
        public string ReleasedAtDisplay { get; init; } = string.Empty;
        public bool IsProjected { get; init; }
        public string Bucket { get; init; } = string.Empty;
    }

    public sealed class Handler : IRequestHandler<Query, BaseResult<WalletReleasesDto>>
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly IMediator _mediator;

        public Handler(IUnitOfWork unitOfWork, IMediator mediator)
        {
            _unitOfWork = unitOfWork;
            _mediator = mediator;
        }

        public async Task<BaseResult<WalletReleasesDto>> Handle(
            Query request,
            CancellationToken cancellationToken)
        {
            if (request.WalletId <= 0)
            {
                return new BaseResult<WalletReleasesDto>(
                    HttpStatusCode.BadRequest,
                    "Invalid wallet ID.");
            }

            var wallet = await _unitOfWork.Query<Wallet>()
                .AsNoTracking()
                .IgnoreQueryFilters()
                .Where(w => w.Id == request.WalletId && w.Type == WalletType.Scheduled)
                .Select(w => new { w.Id, w.UserPublicId })
                .FirstOrDefaultAsync(cancellationToken);

            if (wallet == null)
            {
                return new BaseResult<WalletReleasesDto>(
                    HttpStatusCode.NotFound,
                    "Wallet not found.");
            }

            var now = DateTimeOffset.UtcNow;

            var rows = await _unitOfWork.Query<ScheduledRelease>()
                .AsNoTracking()
                .Where(r => r.WalletId == request.WalletId)
                .OrderBy(r => r.ScheduledFor)
                .Select(r => new
                {
                    r.Id,
                    r.Amount,
                    r.Status,
                    r.ScheduledFor,
                    r.ReleasedAt
                })
                .ToListAsync(cancellationToken);

            var items = rows
                .Select(r => new ReleaseItemDto
                {
                    Id = r.Id,
                    Amount = r.Amount.ToDecimal(),
                    Currency = r.Amount.Currency,
                    Status = r.Status.ToString(),
                    ScheduledFor = r.ScheduledFor,
                    ScheduledForDisplay = FormatDateDisplay(r.ScheduledFor),
                    ReleasedAt = r.ReleasedAt,
                    ReleasedAtDisplay = r.ReleasedAt.HasValue
                        ? FormatDateDisplay(r.ReleasedAt.Value)
                        : "Not released",
                    IsProjected = false,
                    Bucket = ResolveBucket(r.Status, r.ScheduledFor, now)
                })
                .ToList();

            var previewResult = await _mediator.Send(
                new GetWalletSchedulePreviewQuery.Query
                {
                    UserPublicId = wallet.UserPublicId,
                    WalletId = request.WalletId
                },
                cancellationToken);

            if (previewResult.IsSuccess && previewResult.Data != null)
            {
                var projected = previewResult.Data.Releases
                    .Where(p => p.IsProjected)
                    .Select(p => new ReleaseItemDto
                    {
                        Id = p.ScheduledReleaseId,
                        Amount = p.Amount,
                        Currency = "NGN",
                        Status = p.Status,
                        ScheduledFor = p.ScheduledFor,
                        ScheduledForDisplay = FormatDateDisplay(p.ScheduledFor),
                        ReleasedAt = p.ReleasedAt,
                        ReleasedAtDisplay = p.ReleasedAt.HasValue
                            ? FormatDateDisplay(p.ReleasedAt.Value)
                            : "Not released",
                        IsProjected = true,
                        Bucket = "projected"
                    });

                items.AddRange(projected);
            }

            items = items
                .OrderBy(i => i.ScheduledFor)
                .ToList();

            var response = new WalletReleasesDto
            {
                WalletId = request.WalletId,
                TotalCount = items.Count,
                Releases = items,
                Pending = items.Where(i => i.Bucket == "pending").ToList(),
                Upcoming = items.Where(i => i.Bucket == "upcoming").ToList(),
                Completed = items.Where(i => i.Bucket == "completed").ToList(),
                Failed = items.Where(i => i.Bucket == "failed").ToList(),
                Projected = items.Where(i => i.Bucket == "projected").ToList()
            };

            return new BaseResult<WalletReleasesDto>(
                HttpStatusCode.OK,
                "Wallet releases retrieved successfully.",
                response);
        }

        private static string ResolveBucket(
            ReleaseStatus status,
            DateTimeOffset scheduledFor,
            DateTimeOffset now)
        {
            return status switch
            {
                ReleaseStatus.Released => "completed",
                ReleaseStatus.Failed => "failed",
                ReleaseStatus.Scheduled when scheduledFor <= now => "pending",
                ReleaseStatus.Scheduled => "upcoming",
                _ => "pending"
            };
        }

        private static string FormatDateDisplay(DateTimeOffset date)
        {
            return date.ToString("MMM d, yyyy h:mm tt");
        }
    }
}