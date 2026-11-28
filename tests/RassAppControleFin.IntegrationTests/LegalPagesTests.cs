using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Xunit;
namespace RassAppControleFin.IntegrationTests;

public sealed class LegalPagesTests
{
    [Theory]
    [InlineData("/privacy")]
    [InlineData("/account-deletion")]
    public async Task Legal_documents_are_public_have_confirmed_contact_and_do_not_claim_completed_erasure(string path)
    {
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            { ["Database:ConnectionString"] = "", ["Gemini:Enabled"] = "false" })));
        using var client = factory.CreateClient();
        using var response = await client.GetAsync(path);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType!.MediaType);
        Assert.Contains("rasscontrolefinanceiro@gmail.com", html);
        Assert.Contains("Pending", html);
        Assert.Contains("em validação", html);
        Assert.DoesNotContain("<script", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("a definir pelo PO", html);
        Assert.Contains("frame-ancestors 'none'", response.Headers.GetValues("Content-Security-Policy").Single());
        Assert.Equal("DENY", response.Headers.GetValues("X-Frame-Options").Single());
    }
}