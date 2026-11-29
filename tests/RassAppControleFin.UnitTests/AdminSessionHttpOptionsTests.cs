using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Options;
using RassAppControleFin.Presentation;
using Xunit;

namespace RassAppControleFin.UnitTests;

public sealed class AdminSessionHttpOptionsTests
{
    [Fact]
    public async Task Session_client_has_bounded_provider_exchange_timeout_and_no_post_retry()
    {
        var directory = Path.Combine(Path.GetTempPath(), "rass-session-options-" + Guid.NewGuid().ToString("N"));
        try
        {
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Development" });
            builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["SessionStore:Path"] = directory,
                ["Api:BaseUrl"] = "https://api.invalid"
            });
            builder.Services.AddRazorComponents().AddInteractiveServerComponents();
            builder.AddServerAuthentication("Admin");
            using var transport = new FailingTransport();
            builder.Services.AddHttpClient("api-session").ConfigurePrimaryHttpMessageHandler(() => transport);
            await using var app = builder.Build();
            var options = app.Services.GetRequiredService<IOptionsMonitor<HttpStandardResilienceOptions>>().Get("api-session-standard");
            Assert.Equal(TimeSpan.FromSeconds(30), options.AttemptTimeout.Timeout);
            Assert.Equal(TimeSpan.FromSeconds(35), options.TotalRequestTimeout.Timeout);
            Assert.True(options.CircuitBreaker.SamplingDuration >= options.AttemptTimeout.Timeout * 2);
            var client = app.Services.GetRequiredService<IHttpClientFactory>().CreateClient("api-session");
            await Assert.ThrowsAsync<HttpRequestException>(() => client.PostAsync("/api/v1/auth/sign-in", new StringContent("synthetic")));
            Assert.Equal(1, transport.Requests);
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
    }

    private sealed class FailingTransport : HttpMessageHandler
    {
        public int Requests { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests++;
            throw new HttpRequestException("Synthetic transport failure.");
        }
    }
}
