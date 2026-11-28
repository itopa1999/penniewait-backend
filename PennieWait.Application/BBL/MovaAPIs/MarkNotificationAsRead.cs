using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Text.Json.Serialization;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using PennieWait.Application.Interfaces.Caching;
using PennieWait.Application.Interfaces.Persistence;
using PennieWait.Domain.Entities;
using PennieWait.Shared.Constants;
using PennieWait.Shared.Logging;
using PennieWait.Shared.Common.Results;
namespace PennieWait.Application.BBL.PennieWaitAPIs;

public sealed class MarkNotificationAsRead
{
    public sealed class Command : IRequest<BaseResult>
    {
        [JsonIgnore]
        public string UserPublicId { get; set; } = string.Empty;

        [Range(1, long.MaxValue)]
        public long NotificationId { get; set; }
    }

    public sealed class Handler : IRequestHandler<Command, BaseResult>
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly ILogger<Handler> _logger;
        private readonly ICacheService _cache;

        public Handler(
            IUnitOfWork unitOfWork,
            ILogger<Handler> logger,
            ICacheService cache)
        {
            _unitOfWork = unitOfWork;
            _logger = logger;
            _cache = cache;
        }

        public async Task<BaseResult> Handle(
            Command request,
            CancellationToken cancellationToken)
        {
            using var op = OperationLogger.Start(
                _logger,
                "MarkNotificationAsRead",
                ("UserPublicId", request.UserPublicId),
                ("NotificationId", request.NotificationId));

            if (string.IsNullOrWhiteSpace(request.UserPublicId))
            {
                op.Warning("UserPublicId is required.");
                return new BaseResult(
                    HttpStatusCode.BadRequest,
                    "UserPublicId is required.");
            }

            var notification = await _unitOfWork.Query<AppNotification>()
                .FirstOrDefaultAsync(
                    x => x.Id == request.NotificationId
                         && x.UserPublicId == request.UserPublicId,
                    cancellationToken);

            if (notification is null)
            {
                op.Warning($"Notification not found: {request.NotificationId}.");
                return new BaseResult(
                    HttpStatusCode.NotFound,
                    "Notification not found.");
            }

            if (notification.IsRead)
            {
                op.Success("Notification already read.");
                return new BaseResult(
                    HttpStatusCode.OK,
                    "Notification marked as read.");
            }

            await using var tx = await _unitOfWork.BeginAtomicAsync(cancellationToken);

            notification.IsRead = true;
            notification.ReadAt = DateTimeOffset.UtcNow;
            _unitOfWork.Update(notification);

            await _unitOfWork.SaveChangesAsync(cancellationToken);
            await tx.CommitAsync(cancellationToken);

            await _cache.DeletePrefixAsync(
                CacheKeys.NotificationsPrefix(request.UserPublicId));

            op.Success($"Notification {request.NotificationId} marked as read.");

            return new BaseResult(
                HttpStatusCode.OK,
                "Notification marked as read.");
        }
    }
}