using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace SpendTrack.IntegrationTests;

public class ApiNoDbTests
{
    private static WebApplicationFactory<Program> Factory() => new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        b.ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:SpendTrack"] = "Host=127.0.0.1;Port=1;Database=missing;Username=none;Password=none;Timeout=1;Command Timeout=1"
        })));

    [Fact]
    public async Task Liveness_does_not_depend_on_database()
    {
        await using var factory = Factory();
        using var client = factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/healthz")).StatusCode);
    }

    [Fact]
    public async Task Readiness_is_503_without_database()
    {
        await using var factory = Factory();
        using var client = factory.CreateClient();
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await client.GetAsync("/readyz")).StatusCode);
    }

    [Fact]
    public async Task Version_and_metrics_have_machine_readable_content()
    {
        await using var factory = Factory();
        using var client = factory.CreateClient();
        var version = await client.GetFromJsonAsync<JsonElement>("/version");
        Assert.True(version.TryGetProperty("version", out _));
        var metrics = await client.GetStringAsync("/metrics");
        Assert.Contains("http_requests_total", metrics);
        Assert.Contains("spendtrack_readiness", metrics);
    }

    [Fact]
    public async Task OpenApi_lists_business_routes()
    {
        await using var factory = Factory();
        using var client = factory.CreateClient();
        var document = await client.GetFromJsonAsync<JsonElement>("/openapi/v1.json");
        var paths = document.GetProperty("paths");
        Assert.True(paths.TryGetProperty("/api/imports", out _));
        Assert.True(paths.TryGetProperty("/api/reports/monthly", out _));
    }
}
