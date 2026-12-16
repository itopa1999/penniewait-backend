
using System.Net;
using Asp.Versioning;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using PennieWait.Api.Configurations;
using PennieWait.Api.Filters;
using PennieWait.Api.RateLimiting;
using PennieWait.Application.BBL.Commands.TwoFactorMethod;
using PennieWait.Application.BBL.Queries;
using PennieWait.Infrastructure.Authentication.Jwt;
using PennieWait.Shared.Common.Results;
using PennieWait.Shared.Constants;
using static PennieWait.Application.BBL.Commands.TwoFactorMethod.SetupTwoFactorCommand;
using static PennieWait.Application.BBL.Commands.TwoFactorMethod.VerifyForActionCommand;
using static PennieWait.Application.BBL.Commands.TwoFactorMethod.VerifyTwoFactorCommand;
using static PennieWait.Application.BBL.Commands.TwoFactorMethod.VerifyTwoFactorLoginCommand;
using static PennieWait.Application.BBL.Queries.GetTwoFactor;

namespace PennieWait.Api.Controllers.V1;

[ApiController]
[Route("api/v{version:apiVersion}/admin/two-factor")]
[ApiVersion("1.0")]
[RestrictPlatform(Platforms.Internal, Platforms.Web, Platforms.Swagger)]
public class TwoFactorController(
    IMediator mediator,
    IOptions<JwtSettings> jwtOptions) : BaseController
{
    private const string AccessTokenCookieName = "access_token";
    private const string RefreshTokenCookieName = "refresh_token";

    private readonly IMediator _mediator = mediator;
    private readonly JwtSettings _jwt = jwtOptions.Value;

    [HttpPost("setup")]
    [Authorize]
    [EnableRateLimiting(RateLimitPolicies.AuthStrict)]
    [ProducesResponseType(typeof(BaseResult<SetupTwoFactorDto>), (int)HttpStatusCode.OK)]
    [ProducesResponseType(typeof(BaseResult), (int)HttpStatusCode.BadRequest)]
    public async Task<IActionResult> TwoFactorSetup(
        [FromBody] SetupTwoFactorCommand.Command command,
        CancellationToken cancellationToken)
    {
        command.UserPublicId = UserPublicId ?? string.Empty;
        var result = await _mediator.Send(command, cancellationToken);
        return StatusCode((int)result.StatusCode, result);
    }

    [HttpPost("verify-setup")]
    [Authorize]
    [EnableRateLimiting(RateLimitPolicies.AuthStrict)]
    [ProducesResponseType(typeof(BaseResult<VerifyTwoFactorDto>), (int)HttpStatusCode.OK)]
    [ProducesResponseType(typeof(BaseResult), (int)HttpStatusCode.BadRequest)]
    public async Task<IActionResult> TwoFactorVerifySetup(
        [FromBody] VerifyTwoFactorCommand.Command command,
        CancellationToken cancellationToken)
    {
        command.UserPublicId = UserPublicId ?? string.Empty;
        var result = await _mediator.Send(command, cancellationToken);
        return StatusCode((int)result.StatusCode, result);
    }


    [HttpPost("verify-action")]
    [Authorize]
    [EnableRateLimiting(RateLimitPolicies.AuthStrict)]
    [ProducesResponseType(typeof(BaseResult<VerifyForActionDto>), (int)HttpStatusCode.OK)]
    [ProducesResponseType(typeof(BaseResult), (int)HttpStatusCode.BadRequest)]
    public async Task<IActionResult> TwoFactorVerifyActions(
        [FromBody] VerifyForActionCommand.Command command,
        CancellationToken cancellationToken)
    {
        command.UserPublicId = UserPublicId ?? string.Empty;
        var result = await _mediator.Send(command, cancellationToken);
        return StatusCode((int)result.StatusCode, result);
    }


    [HttpPost("verify-login")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.AuthStrict)]
    [ProducesResponseType(typeof(BaseResult<VerifyTwoFactorLoginDto>), (int)HttpStatusCode.OK)]
    [ProducesResponseType(typeof(BaseResult), (int)HttpStatusCode.BadRequest)]
    public async Task<IActionResult> TwoFactorVerifyLogin(
        [FromBody] VerifyTwoFactorLoginCommand.Command command,
        CancellationToken cancellationToken)
    {
        var result = await _mediator.Send(command, cancellationToken);
        var loginData = result.Data;
        if (loginData is not null)
        {
            RemoveAuthenticationTokensFromResponse(
                loginData.AccessToken,
                loginData.RefreshToken,
                SetAuthenticationCookies,
                () =>
                {
                    loginData.AccessToken = null;
                    loginData.RefreshToken = null;
                });
        }

        return StatusCode(
            (int)result.StatusCode,
            result);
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

    private void RemoveAuthenticationTokensFromResponse(
        string? accessToken,
        string? refreshToken,
        Action<string, string> setCookies,
        Action removeTokens)
    {
        if (string.IsNullOrWhiteSpace(accessToken) ||
            string.IsNullOrWhiteSpace(refreshToken))
        {
            throw new InvalidOperationException(
                "Authentication tokens are required to establish web cookies.");
        }

        setCookies(accessToken, refreshToken);
        removeTokens();
    }

    private void SetAuthenticationCookies(
        string accessToken,
        string refreshToken)
    {
        if (string.IsNullOrWhiteSpace(accessToken))
            throw new ArgumentException(
                "Access token cannot be empty.",
                nameof(accessToken));

        if (string.IsNullOrWhiteSpace(refreshToken))
            throw new ArgumentException(
                "Refresh token cannot be empty.",
                nameof(refreshToken));

        var accessTokenOptions = CreateAuthenticationCookieOptions();
        accessTokenOptions.Expires = DateTimeOffset.UtcNow.AddMinutes(
            _jwt.AccessTokenExpiryMinutes);
        accessTokenOptions.MaxAge = TimeSpan.FromMinutes(
            _jwt.AccessTokenExpiryMinutes);

        var refreshTokenOptions = CreateAuthenticationCookieOptions();
        refreshTokenOptions.Expires = DateTimeOffset.UtcNow.AddDays(
            _jwt.RefreshTokenExpiryDays);
        refreshTokenOptions.MaxAge = TimeSpan.FromDays(
            _jwt.RefreshTokenExpiryDays);

        Response.Cookies.Append(
            "access_token",
            accessToken,
            accessTokenOptions);

        Response.Cookies.Append(
            "refresh_token",
            refreshToken,
            refreshTokenOptions);
    }

    private CookieOptions CreateAuthenticationCookieOptions()
    {
        var isProduction = !HttpContext.RequestServices
            .GetRequiredService<IWebHostEnvironment>()
            .IsDevelopment();

        var secure = isProduction || HttpContext.Request.IsHttps;

        return new CookieOptions
        {
            HttpOnly = true,
            Secure = secure,
            SameSite = isProduction
                ? SameSiteMode.None
                : SameSiteMode.Strict,
            Path = "/"
        };
    }


}

