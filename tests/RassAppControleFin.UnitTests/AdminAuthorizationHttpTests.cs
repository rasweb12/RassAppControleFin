using System.Net;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using RassAppControleFin.Admin.Web.Services;
using Xunit;

namespace RassAppControleFin.UnitTests;

public sealed class AdminAuthorizationHttpTests
{
    [Theory]
    [InlineData(AdminAccessLevel.None, 403, 403)]
    [InlineData(AdminAccessLevel.TenantAdmin, 200, 403)]
    [InlineData(AdminAccessLevel.SuperAdmin, 200, 200)]
    public async Task Cookie_authenticated_pages_enforce_profiles_without_login_redirect(AdminAccessLevel level, int homeStatus, int platformStatus)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie();
        builder.Services.AddAdminAuthorization();
        builder.Services.AddSingleton<IAdminAccessResolver>(new FixedResolver(level));
        await using var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        // Synthetic cookie issuance exists only in this ephemeral test host.
        app.MapGet("/test-session", async (HttpContext context) =>
        {
            await context.SignInAsync(new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, "synthetic-admin-http")], CookieAuthenticationDefaults.AuthenticationScheme)));
        });
        app.MapGet("/", () => "tenant page").RequireAuthorization(AdminAuthorization.TenantOrPlatform);
        app.MapGet("/platform", () => "platform page").RequireAuthorization(AdminAuthorization.PlatformOnly);
        await app.StartAsync();
        var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
        using var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { BaseAddress = new Uri(address) };
        using var login = await client.GetAsync("/test-session");
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        using var home = await client.GetAsync("/");
        using var platform = await client.GetAsync("/platform");
        Assert.Equal(homeStatus, (int)home.StatusCode);
        Assert.Equal(platformStatus, (int)platform.StatusCode);
        if (homeStatus == 403) Assert.Null(home.Headers.Location);
        if (platformStatus == 403) Assert.Null(platform.Headers.Location);
        await app.StopAsync();
    }

    private sealed class FixedResolver(AdminAccessLevel level) : IAdminAccessResolver
    {
        public Task<AdminAccessLevel> ResolveAsync(ClaimsPrincipal principal, CancellationToken cancellationToken)
            => Task.FromResult(level);
    }
}
