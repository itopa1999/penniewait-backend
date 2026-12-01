using System.Net;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using PennieWait.Api.Configurations;
using PennieWait.Api.RateLimiting;
using PennieWait.Application.BBL.PennieWaitAPIs;
using static PennieWait.Application.BBL.PennieWaitAPIs.GetNotificationsQuery;
using static PennieWait.Application.BBL.PennieWaitAPIs.HomeQuery;
using static PennieWait.Application.BBL.PennieWaitAPIs.SubmitFeedbackCommand;
using PennieWait.Shared.Constants;
using PennieWait.Shared.Common.Results;
using Asp.Versioning;
using PennieWait.Api.Filters;
using static PennieWait.Application.BBL.PennieWaitAPIs.CalculateFeeQuery;
using PennieWait.Domain.Enums;
using static PennieWait.Application.BBL.PennieWaitAPIs.GetFeatureFlags;

namespace PennieWait.Api.Controllers.V1;

/// <summary>
/// Core PennieWait endpoints: home dashboard, notifications, and customer feedback.
/// </summary>
/// <remarks>
/// All endpoints require an authenticated customer JWT and use
/// <see cref="RateLimitPolicies.Write"/> for mutations and
/// <see cref="RateLimitPolicies.Read"/> for reads.
/// </remarks>
[ApiController]
[Route("api/v{version:apiVersion}/penniewait")]
[ApiVersion("1.0")]
[RestrictPlatform(Platforms.Web, Platforms.Swagger)]
public class PennieWaitController(
    IMediator mediator) : BaseController
{
    private readonly IMediator _mediator = mediator;

    // ----------------------- Commands -----------------------

    /// <summary>
    /// Marks a single notification as read for the authenticated customer.
    /// </summary>
    [HttpPatch("{id:long}/read-notification")]
    [Authorize(Roles = Roles.Customer)]
    [EnableRateLimiting(RateLimitPolicies.Write)]
    [ProducesResponseType(typeof(BaseResult), (int)HttpStatusCode.OK)]
    [ProducesResponseType(typeof(BaseResult), (int)HttpStatusCode.BadRequest)]
    public async Task<IActionResult> MarkAsRead(
        long id,
        CancellationToken cancellationToken)
    {
        var result = await _mediator.Send(
            new MarkNotificationAsRead.Command
            {
                UserPublicId = UserPublicId ?? string.Empty,
                NotificationId = id,
            },
            cancellationToken);

        return StatusCode((int)result.StatusCode, result);
    }

    /// <summary>
    /// Marks all notifications as read for the authenticated customer.
    /// </summary>
    [HttpPatch("read-all-notifications")]
    [Authorize(Roles = Roles.Customer)]
    [EnableRateLimiting(RateLimitPolicies.Write)]
    [ProducesResponseType(typeof(BaseResult), (int)HttpStatusCode.OK)]
    [ProducesResponseType(typeof(BaseResult), (int)HttpStatusCode.BadRequest)]
    public async Task<IActionResult> MarkAllAsRead(
        CancellationToken cancellationToken)
    {
        var result = await _mediator.Send(
            new MarkAllNotificationsAsRead.Command
            {
                UserPublicId = UserPublicId ?? string.Empty,
            },
            cancellationToken);

        return StatusCode((int)result.StatusCode, result);
    }

    /// <summary>
    /// Submits customer feedback on behalf of the authenticated user.
    /// </summary>
    [HttpPost("feedback")]
    [Authorize(Roles = Roles.Customer)]
    [EnableRateLimiting(RateLimitPolicies.Write)]
    [ProducesResponseType(typeof(BaseResult<SubmitFeedbackResponseDto>), (int)HttpStatusCode.OK)]
    [ProducesResponseType(typeof(BaseResult), (int)HttpStatusCode.BadRequest)]
    public async Task<IActionResult> Submit(
        [FromBody] SubmitFeedbackCommand.Command command,
        CancellationToken cancellationToken)
    {
        command.UserPublicId = UserPublicId ?? string.Empty;
        command.FirstName = UserFirstName ?? string.Empty;
        command.Email = UserEmail ?? string.Empty;

        var result = await _mediator.Send(command, cancellationToken);

        return StatusCode((int)result.StatusCode, result);
    }

    // ----------------------- Queries -----------------------

    /// <summary>
    /// Returns the home-dashboard data for the authenticated customer.
    /// </summary>
    [HttpGet("home")]
    [Authorize(Roles = Roles.Customer)]
    [EnableRateLimiting(RateLimitPolicies.Read)]
    [ProducesResponseType(typeof(BaseResult<HomeQueryDto>), (int)HttpStatusCode.OK)]
    [ProducesResponseType(typeof(BaseResult), (int)HttpStatusCode.BadRequest)]
    public async Task<IActionResult> GetHomeData(CancellationToken cancellationToken)
    {
        var result = await _mediator.Send(
            new HomeQuery.Query
            {
                UserPublicId = UserPublicId ?? string.Empty
            },
            cancellationToken);

        return StatusCode((int)result.StatusCode, result);
    }

    /// <summary>
    /// Returns the authenticated customer's notifications, optionally only
    /// the unread ones.
    /// </summary>
    [HttpGet("get-notifications")]
    [Authorize(Roles = Roles.Customer)]
    [EnableRateLimiting(RateLimitPolicies.Read)]
    [ProducesResponseType(typeof(BaseResult<List<NotificationDto>>), (int)HttpStatusCode.OK)]
    [ProducesResponseType(typeof(BaseResult), (int)HttpStatusCode.BadRequest)]
    public async Task<IActionResult> GetAllNotiications(
        [FromQuery] bool unreadOnly = false,
        CancellationToken cancellationToken = default)
    {
        var result = await _mediator.Send(
            new GetNotificationsQuery.Query
            {
                UserPublicId = UserPublicId ?? string.Empty,
                UnreadOnly = unreadOnly,
            },
            cancellationToken);

        return StatusCode((int)result.StatusCode, result);
    }


    /// <summary>
    /// Calculates the PennieWait charges (creation fee + payout fees) and the
    /// total upfront charge for a given target amount, release amount,
    /// payout destination and number of releases.
    /// </summary>
    [HttpGet("calculate-fee")]
    [Authorize(Roles = Roles.Customer)]
    [EnableRateLimiting(RateLimitPolicies.Read)]
    [ProducesResponseType(typeof(BaseResult<CalculateFeeDto>), (int)HttpStatusCode.OK)]
    [ProducesResponseType(typeof(BaseResult), (int)HttpStatusCode.BadRequest)]
    public async Task<IActionResult> CalculateFee(
        [FromQuery] decimal targetAmount,
        [FromQuery] decimal releaseAmount,
        [FromQuery] PayoutDestination payoutDestination,
        [FromQuery] int releases = 1,
        CancellationToken cancellationToken = default)
    {
        var result = await _mediator.Send(
            new CalculateFeeQuery.Query
            {
                TargetAmount = targetAmount,
                ReleaseAmount = releaseAmount,
                PayoutDestination = payoutDestination,
                Releases = releases,
            },
            cancellationToken);

        return StatusCode((int)result.StatusCode, result);
    }


    [HttpGet("feature-flags")]
    [EnableRateLimiting(RateLimitPolicies.Read)]
    [ProducesResponseType(typeof(BaseResult<GetFeatureFlagsDto>), (int)HttpStatusCode.OK)]
    [ProducesResponseType(typeof(BaseResult), (int)HttpStatusCode.BadRequest)]
    public async Task<IActionResult> GetFeatureFlag(
        CancellationToken cancellationToken = default)
    {
        var result = await _mediator.Send(
            new GetFeatureFlags.Query(), cancellationToken);

        return StatusCode((int)result.StatusCode, result);
    }
}