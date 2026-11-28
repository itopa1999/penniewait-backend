using Hangfire.Dashboard;
using PennieWait.Shared.Constants;
namespace PennieWait.Api.Configurations;

public sealed class HangfireDashboardAuthorizationFilter : IDashboardAuthorizationFilter
{
    public bool Authorize(DashboardContext context)
    {
        var httpContext = context.GetHttpContext();

        if (!httpContext.User.Identity?.IsAuthenticated ?? true)
            return false;

        return httpContext.User.IsInRole(Roles.Admin);
    }
}