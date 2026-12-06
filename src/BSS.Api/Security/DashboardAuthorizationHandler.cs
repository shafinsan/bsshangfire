using BSS.Domain.Options;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;

namespace BSS.Api.Security;

public sealed class DashboardAccessRequirement : IAuthorizationRequirement;

/// <summary>
/// Enforces JWT authentication when AdminAuth:RequireLogin is enabled,
/// and permits anonymous dashboard access when disabled for passwordless local use.
/// </summary>
public sealed class DashboardAuthorizationHandler(IOptionsMonitor<AdminAuthOptions> adminOpts)
    : AuthorizationHandler<DashboardAccessRequirement>
{
    protected override Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        DashboardAccessRequirement requirement)
    {
        if (!adminOpts.CurrentValue.RequireLogin || (context.User.Identity?.IsAuthenticated ?? false))
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }
}
