using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using RassAppControleFin.Admin.Web.Services;
using Xunit;

namespace RassAppControleFin.UnitTests;

public sealed class AdminAuthorizationTests
{
    [Theory]
    [InlineData(AdminAccessLevel.None, false, false)]
    [InlineData(AdminAccessLevel.None, true, false)]
    [InlineData(AdminAccessLevel.TenantAdmin, false, true)]
    [InlineData(AdminAccessLevel.TenantAdmin, true, false)]
    [InlineData(AdminAccessLevel.SuperAdmin, false, true)]
    [InlineData(AdminAccessLevel.SuperAdmin, true, true)]
    public async Task Page_policy_uses_current_api_access(AdminAccessLevel level, bool platformOnly, bool allowed)
    {
        var resolver = new Resolver(level);
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "synthetic-admin")], "test"));
        var requirement = new AdminAccessRequirement(platformOnly);
        var context = new AuthorizationHandlerContext([requirement], user, null);
        await new AdminAccessHandler(resolver).HandleAsync(context);
        Assert.Equal(allowed, context.HasSucceeded);
        Assert.Same(user, resolver.Principal);
    }

    [Fact]
    public async Task Anonymous_identity_cannot_resolve_or_access_admin()
    {
        var resolver = new Resolver(AdminAccessLevel.SuperAdmin);
        var context = new AuthorizationHandlerContext([new AdminAccessRequirement(false)], new ClaimsPrincipal(new ClaimsIdentity()), null);
        await new AdminAccessHandler(resolver).HandleAsync(context);
        Assert.False(context.HasSucceeded);
        Assert.Null(resolver.Principal);
    }

    [Fact]
    public async Task Forged_superadmin_claim_does_not_override_api_denial()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, "SuperAdmin")], "test"));
        var context = new AuthorizationHandlerContext([new AdminAccessRequirement(true)], user, null);
        await new AdminAccessHandler(new Resolver(AdminAccessLevel.None)).HandleAsync(context);
        Assert.False(context.HasSucceeded);
    }

    [Fact]
    public async Task Revocation_is_checked_on_the_next_authorization()
    {
        var resolver = new Resolver(AdminAccessLevel.TenantAdmin);
        var handler = new AdminAccessHandler(resolver);
        var user = new ClaimsPrincipal(new ClaimsIdentity([], "test"));
        var first = new AuthorizationHandlerContext([new AdminAccessRequirement(false)], user, null);
        await handler.HandleAsync(first);
        Assert.True(first.HasSucceeded);
        resolver.Level = AdminAccessLevel.None;
        var second = new AuthorizationHandlerContext([new AdminAccessRequirement(false)], user, null);
        await handler.HandleAsync(second);
        Assert.False(second.HasSucceeded);
    }

    private sealed class Resolver(AdminAccessLevel level) : IAdminAccessResolver
    {
        public AdminAccessLevel Level { get; set; } = level;
        public ClaimsPrincipal? Principal { get; private set; }
        public Task<AdminAccessLevel> ResolveAsync(ClaimsPrincipal principal, CancellationToken cancellationToken)
        {
            Principal = principal;
            return Task.FromResult(Level);
        }
    }
}
