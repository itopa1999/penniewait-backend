
using System.Net;
using Asp.Versioning;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using PennieWait.Api.Configurations;
using PennieWait.Api.Filters;
using PennieWait.Api.RateLimiting;
using PennieWait.Application.BBL.Commands.TwoFactorMethod;
using PennieWait.Application.BBL.Queries;
using PennieWait.Shared.Common.Results;
using PennieWait.Shared.Constants;
using static PennieWait.Application.BBL.Commands.TwoFactorMethod.SetupTwoFactorCommand;
using static PennieWait.Application.BBL.Commands.TwoFactorMethod.VerifyTotpCommand;
using static PennieWait.Application.BBL.Commands.TwoFactorMethod.VerifyTotpForActionCommand;
using static PennieWait.Application.BBL.Queries.GetTwoFactor;

namespace PennieWait.Api.Controllers.V1;

[ApiController]
[Route("api/v{version:apiVersion}/admin/two-factor")]
[ApiVersion("1.0")]
[RestrictPlatform(Platforms.Internal, Platforms.Web, Platforms.Swagger)]
public class TwoFactorController(
    IMediator mediator) : BaseController
{
    private readonly IMediator _mediator = mediator;

    [HttpPost("setup")]
    [Authorize]
    [EnableRateLimiting(RateLimitPolicies.AuthStrict)]
    [ProducesResponseType(typeof(BaseResult<SetupTwoFactorDto>), (int)HttpStatusCode.OK)]
    [ProducesResponseType(typeof(BaseResult), (int)HttpStatusCode.BadRequest)]
    public async Task<IActionResult> CheckRegistrationAvailability(
        [FromBody] SetupTwoFactorCommand.Command command,
        CancellationToken cancellationToken)
    {
        command.UserPublicId = UserPublicId ?? string.Empty;
        var result = await _mediator.Send(command, cancellationToken);
        return StatusCode((int)result.StatusCode, result);
    }

    [HttpPost("verify-totp-setup")]
    [Authorize]
    [EnableRateLimiting(RateLimitPolicies.AuthStrict)]
    [ProducesResponseType(typeof(BaseResult<VerifyTotpDto>), (int)HttpStatusCode.OK)]
    [ProducesResponseType(typeof(BaseResult), (int)HttpStatusCode.BadRequest)]
    public async Task<IActionResult> CheckRegistrationAvailability(
        [FromBody] VerifyTotpCommand.Command command,
        CancellationToken cancellationToken)
    {
        command.UserPublicId = UserPublicId ?? string.Empty;
        var result = await _mediator.Send(command, cancellationToken);
        return StatusCode((int)result.StatusCode, result);
    }


    [HttpPost("verify-totp")]
    [Authorize]
    [EnableRateLimiting(RateLimitPolicies.AuthStrict)]
    [ProducesResponseType(typeof(BaseResult<VerifyTotpForActionDto>), (int)HttpStatusCode.OK)]
    [ProducesResponseType(typeof(BaseResult), (int)HttpStatusCode.BadRequest)]
    public async Task<IActionResult> CheckRegistrationAvailability(
        [FromBody] VerifyTotpForActionCommand.Command command,
        CancellationToken cancellationToken)
    {
        command.UserPublicId = UserPublicId ?? string.Empty;
        var result = await _mediator.Send(command, cancellationToken);
        return StatusCode((int)result.StatusCode, result);
    }

    
    [HttpGet]
    [Authorize]
    [EnableRateLimiting(RateLimitPolicies.Read)]
    [ProducesResponseType(typeof(BaseResult<GetTwoFactorDto>), (int)HttpStatusCode.OK)]
    [ProducesResponseType(typeof(BaseResult), (int)HttpStatusCode.BadRequest)]
    public async Task<IActionResult> GetTwoFactor(
        CancellationToken cancellationToken)
    {
        var query = new GetTwoFactor.Query
        {
            UserPublicId = UserPublicId ?? string.Empty
        };
        var result = await _mediator.Send(query, cancellationToken);

        return StatusCode((int)result.StatusCode, result);
    }

}
