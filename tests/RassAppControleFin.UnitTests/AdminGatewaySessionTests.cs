using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.DataProtection;
using RassAppControleFin.Admin.Web.Services;
using RassAppControleFin.Contracts;
using RassAppControleFin.Presentation;
using Xunit;

namespace RassAppControleFin.UnitTests;

public sealed class AdminGatewaySessionTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Endpoint_policy_reuses_persisted_session_and_renewal_without_circuit(bool expired)
    {
        var directory = Path.Combine(Path.GetTempPath(), "rass-admin-test-" + Guid.NewGuid().ToString("N"));
        var tickets = new DiskTicketStore(directory, new EphemeralDataProtectionProvider());
        var now = DateTimeOffset.UtcNow;
        var session = new AuthSessionDto(Guid.NewGuid(), "synthetic-access", "synthetic-session", "synthetic-subject",
            now.AddMinutes(expired ? -1 : 10), now.AddHours(1));
        var identity = new ClaimsIdentity([new Claim(DiskTicketStore.SessionClaim, JsonSerializer.Serialize(session))], "test");
        var principal = new ClaimsPrincipal(identity);
        var ticket = new AuthenticationTicket(principal, new AuthenticationProperties { ExpiresUtc = session.SessionExpiresAt }, "test");
        try
        {
            var key = await tickets.StoreAsync(ticket);
            using var transport = new ApiTransport(session);
            using var client = new HttpClient(transport) { BaseAddress = new Uri("https://api.invalid") };
            var gateway = new ApiGateway(new Factory(client), new UnavailableCircuit(), tickets);
            var level = await new ApiAdminAccessResolver(gateway).ResolveAsync(principal, CancellationToken.None);
            Assert.Equal(AdminAccessLevel.SuperAdmin, level);
            Assert.Equal(expired ? 1 : 0, transport.Renewals);
            Assert.Equal(expired ? "synthetic-renewed-access" : session.AccessToken, transport.ObservedAccess);
            Assert.Equal(session.SessionId.ToString(), transport.ObservedSession);
            if (expired)
            {
                var persisted = await tickets.RetrieveAsync(key);
                var renewed = JsonSerializer.Deserialize<AuthSessionDto>(persisted!.Principal.FindFirst(DiskTicketStore.SessionClaim)!.Value)!;
                Assert.Equal("synthetic-renewed-access", renewed.AccessToken);
            }
        }
        finally
        {
            // Only the unique synthetic ticket directory created by this test.
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Principal_without_persisted_ticket_cannot_obtain_admin_access()
    {
        using var transport = new ApiTransport(null);
        using var client = new HttpClient(transport) { BaseAddress = new Uri("https://api.invalid") };
        var store = new DiskTicketStore(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")), new EphemeralDataProtectionProvider());
        var gateway = new ApiGateway(new Factory(client), new UnavailableCircuit(), store);
        var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, "SuperAdmin")], "test"));
        Assert.Equal(AdminAccessLevel.None, await new ApiAdminAccessResolver(gateway).ResolveAsync(principal, CancellationToken.None));
        Assert.Equal(0, transport.Calls);
    }

    [Fact]
    public async Task Tenant_panel_does_not_call_global_administration_for_active_tenant_admin()
    {
        var directory = Path.Combine(Path.GetTempPath(), "rass-tenant-panel-test-" + Guid.NewGuid().ToString("N"));
        var tickets = new DiskTicketStore(directory, new EphemeralDataProtectionProvider());
        var session = new AuthSessionDto(Guid.NewGuid(), "synthetic-access", "synthetic-session", "synthetic-subject",
            DateTimeOffset.UtcNow.AddMinutes(10), DateTimeOffset.UtcNow.AddHours(1));
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(DiskTicketStore.SessionClaim, JsonSerializer.Serialize(session))], "test"));
        try
        {
            await tickets.StoreAsync(new AuthenticationTicket(principal,
                new AuthenticationProperties { ExpiresUtc = session.SessionExpiresAt }, "test"));
            using var transport = new TenantOnlyTransport();
            using var client = new HttpClient(transport) { BaseAddress = new Uri("https://api.invalid") };
            var resolver = new ApiAdminAccessResolver(new ApiGateway(new Factory(client), new UnavailableCircuit(), tickets));
            var requirement = new Microsoft.AspNetCore.Authorization.AuthorizationHandlerContext(
                [new AdminAccessRequirement(false)], principal, null);
            await new AdminAccessHandler(resolver).HandleAsync(requirement);
            Assert.True(requirement.HasSucceeded);
            Assert.Equal(1, transport.TenantCalls);
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
    }

    private sealed class TenantOnlyTransport : HttpMessageHandler
    {
        public int TenantCalls { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            if (request.RequestUri!.AbsolutePath != "/api/v1/tenants")
                throw new InvalidOperationException("Tenant panel must not depend on global administration.");
            TenantCalls++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new { success = true, data = new[] { new { id = Guid.NewGuid(), name = "Synthetic tenant", role = "TenantAdmin" } } })
            });
        }
    }
    private sealed class UnavailableCircuit : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync()
            => throw new InvalidOperationException("No Blazor circuit during endpoint authorization.");
    }
    private sealed class Factory(HttpClient client) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => client;
    }
    private sealed class ApiTransport(AuthSessionDto? session) : HttpMessageHandler
    {
        public int Calls { get; private set; }
        public int Renewals { get; private set; }
        public string? ObservedAccess { get; private set; }
        public string? ObservedSession { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls++;
            if (request.RequestUri!.AbsolutePath == "/api/v1/auth/renew")
            {
                Renewals++;
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(new { success = true, data = session! with { AccessToken = "synthetic-renewed-access", AccessExpiresAt = DateTimeOffset.UtcNow.AddMinutes(10) } })
                });
            }
            ObservedAccess = request.Headers.Authorization?.Parameter;
            ObservedSession = request.Headers.GetValues("X-App-Session").Single();
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new { success = true, data = new { users = 1, tenants = 1, superAdmins = 1 } })
            });
        }
    }
}
