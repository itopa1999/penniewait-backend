using Microsoft.AspNetCore.Http;
using PennieWait.Api.Middlewares;
using PennieWait.Shared.Constants;

namespace PennieWait.Tests.PennieWaitAPITest;

public sealed class PlatformValidationMiddlewareTests
{
    [Theory]
    [InlineData("/api/v1/webhook/paystack", Platforms.External)]
    [InlineData("/api/v1/webhook/flutterwave", Platforms.External)]
    [InlineData("/api/v1/bank-account/payment/callback", Platforms.External)]
    [InlineData("/api/v1/auth/verify-account", Platforms.Internal)]
    [InlineData("/api/v1/trustee/wallets/accept/invitation/token", Platforms.Internal)]
    [InlineData("/api/v1/trustee/wallets/decline/invitation/token", Platforms.Internal)]
    [InlineData("/api/v1/trustee/wallets/release/token/approve", Platforms.Internal)]
    [InlineData("/api/v1/trustee/wallets/release/token/reject", Platforms.Internal)]
    [InlineData("/api/v1/trustee/wallets/validate/invitation/token", Platforms.Internal)]
    [InlineData("/api/v1/trustee/wallets/release/validate/token", Platforms.Internal)]
    public async Task InvokeAsync_ExemptEndpoint_DoesNotRequirePlatformHeader(
        string path,
        string expectedPlatform)
    {
        var context = new DefaultHttpContext();
        context.Request.Path = path;
        var nextCalled = false;
        var middleware = new PlatformValidationMiddleware(_ =>
        {
            nextCalled = true;
            return Task.CompletedTask;
        });

        await middleware.InvokeAsync(context);

        Assert.True(nextCalled);
        Assert.Equal(expectedPlatform, context.Items["Platform"]);
    }

    [Fact]
    public async Task InvokeAsync_PathThatOnlySharesAnExemptPrefix_StillRequiresHeader()
    {
        var context = new DefaultHttpContext();
        context.Request.Path = "/api/v1/webhook-malicious/paystack";
        var nextCalled = false;
        var middleware = new PlatformValidationMiddleware(_ =>
        {
            nextCalled = true;
            return Task.CompletedTask;
        });

        await middleware.InvokeAsync(context);

        Assert.False(nextCalled);
        Assert.Equal(StatusCodes.Status400BadRequest, context.Response.StatusCode);
    }
}
