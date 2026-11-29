using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Xunit;
namespace RassAppControleFin.IntegrationTests;
public sealed class Fin04CardEndpointTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;
    public Fin04CardEndpointTests(WebApplicationFactory<Program> factory)=>_factory=factory.WithWebHostBuilder(builder=>
        builder.ConfigureAppConfiguration((_,c)=>c.AddInMemoryCollection(new Dictionary<string,string?>{["Database:ConnectionString"]=""})));
    [Theory]
    [InlineData("GET","/api/v1/credit-cards/00000000-0000-0000-0000-000000000001/purchases")]
    [InlineData("GET","/api/v1/credit-cards/00000000-0000-0000-0000-000000000001/adjustments")]
    [InlineData("PUT","/api/v1/credit-card-purchases/00000000-0000-0000-0000-000000000001")]
    [InlineData("POST","/api/v1/credit-card-purchases/00000000-0000-0000-0000-000000000001/cancel")]
    [InlineData("POST","/api/v1/credit-card-invoices/00000000-0000-0000-0000-000000000001/charges")]
    [InlineData("POST","/api/v1/credit-card-adjustments/00000000-0000-0000-0000-000000000001/corrections")]
    public async Task New_card_routes_require_authentication_before_accessing_data(string method,string path)
    {
        using var client=_factory.CreateClient();using var request=new HttpRequestMessage(new HttpMethod(method),path);
        if(method!="GET")request.Content=JsonContent.Create(new{});
        using var response=await client.SendAsync(request);Assert.Equal(HttpStatusCode.Unauthorized,response.StatusCode);
    }
}
