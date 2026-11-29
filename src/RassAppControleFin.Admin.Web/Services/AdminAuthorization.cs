using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using RassAppControleFin.Contracts;
using RassAppControleFin.Presentation;

namespace RassAppControleFin.Admin.Web.Services;

public interface IAdminAccessResolver
{
    Task<AdminAccessLevel> ResolveAsync(ClaimsPrincipal principal, CancellationToken cancellationToken);
    Task<AdminAccessLevel> ResolveTenantPanelAsync(ClaimsPrincipal principal, CancellationToken cancellationToken)
        => ResolveAsync(principal, cancellationToken);
}

public sealed class ApiAdminAccessResolver(ApiGateway gateway) : IAdminAccessResolver
{
    public async Task<AdminAccessLevel> ResolveTenantPanelAsync(ClaimsPrincipal principal, CancellationToken cancellationToken)
    {
        var tenants = await gateway.SendForPrincipalAsync<IReadOnlyList<TenantDto>>(principal, HttpMethod.Get,
            "/api/v1/tenants", null, cancellationToken);
        if (tenants?.Success == true && tenants.Data is not null
            && AdminAccessPolicy.From(false, tenants.Data.Select(tenant => tenant.Role)) == AdminAccessLevel.TenantAdmin)
            return AdminAccessLevel.TenantAdmin;
        // Global-only administrators retain access; ordinary users gain no authority.
        var dashboard = await gateway.SendForPrincipalAsync<PlatformDashboardDto>(principal, HttpMethod.Get,
            "/api/v1/platform/dashboard", null, cancellationToken);
        return dashboard?.Success == true && dashboard.Data is not null
            ? AdminAccessLevel.SuperAdmin : AdminAccessLevel.None;
    }
    public async Task<AdminAccessLevel> ResolveAsync(ClaimsPrincipal principal, CancellationToken cancellationToken)
    {
        var dashboard = await gateway.SendForPrincipalAsync<PlatformDashboardDto>(principal, HttpMethod.Get,
            "/api/v1/platform/dashboard", null, cancellationToken);
        if (dashboard?.Success == true && dashboard.Data is not null) return AdminAccessLevel.SuperAdmin;
        var tenants = await gateway.SendForPrincipalAsync<IReadOnlyList<TenantDto>>(principal, HttpMethod.Get,
            "/api/v1/tenants", null, cancellationToken);
        return tenants?.Success == true && tenants.Data is not null
            ? AdminAccessPolicy.From(false, tenants.Data.Select(tenant => tenant.Role))
            : AdminAccessLevel.None;
    }
}

public sealed record AdminAccessRequirement(bool PlatformOnly) : IAuthorizationRequirement;

public sealed class AdminAccessHandler(IAdminAccessResolver resolver) : AuthorizationHandler<AdminAccessRequirement>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, AdminAccessRequirement requirement)
    {
        if (context.User.Identity?.IsAuthenticated != true) return;
        var level = requirement.PlatformOnly
            ? await resolver.ResolveAsync(context.User, CancellationToken.None)
            : await resolver.ResolveTenantPanelAsync(context.User, CancellationToken.None);
        if (level == AdminAccessLevel.SuperAdmin || (!requirement.PlatformOnly && level == AdminAccessLevel.TenantAdmin))
            context.Succeed(requirement);
    }
}

public static class AdminAuthorization
{
    public static IServiceCollection AddAdminAuthorization(this IServiceCollection services)
    {
        services.AddAuthorization(options =>
        {
            options.AddPolicy(TenantOrPlatform, policy => policy.RequireAuthenticatedUser().AddRequirements(new AdminAccessRequirement(false)));
            options.AddPolicy(PlatformOnly, policy => policy.RequireAuthenticatedUser().AddRequirements(new AdminAccessRequirement(true)));
        });
        services.AddScoped<IAdminAccessResolver, ApiAdminAccessResolver>();
        services.AddScoped<IAuthorizationHandler, AdminAccessHandler>();
        services.Configure<Microsoft.AspNetCore.Authentication.Cookies.CookieAuthenticationOptions>(
            Microsoft.AspNetCore.Authentication.Cookies.CookieAuthenticationDefaults.AuthenticationScheme,
            options => options.Events.OnRedirectToAccessDenied = context =>
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return Task.CompletedTask;
            });
        return services;
    }
    public const string TenantOrPlatform = "Admin.TenantOrPlatform";
    public const string PlatformOnly = "Admin.PlatformOnly";
}
