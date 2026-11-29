using Microsoft.AspNetCore.Components.Authorization;

namespace RassAppControleFin.Admin.Web.Services;

/// <summary>Display access uses the same API-authoritative resolver as server authorization.</summary>
public sealed class AdminAccessClient(IAdminAccessResolver resolver, AuthenticationStateProvider authentication)
{
    public async Task<AdminAccessLevel> ResolveAsync(CancellationToken cancellationToken)
        => await resolver.ResolveAsync((await authentication.GetAuthenticationStateAsync()).User, cancellationToken);
}

public enum AdminAccessLevel { None, TenantAdmin, SuperAdmin }

public static class AdminAccessPolicy
{
    public static AdminAccessLevel From(bool hasPlatformAccess, IEnumerable<string> tenantRoles)
    {
        if (hasPlatformAccess) return AdminAccessLevel.SuperAdmin;
        return tenantRoles.Any(role => string.Equals(role, "TenantAdmin", StringComparison.Ordinal))
            ? AdminAccessLevel.TenantAdmin
            : AdminAccessLevel.None;
    }
}
