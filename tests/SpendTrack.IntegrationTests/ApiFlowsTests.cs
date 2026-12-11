using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SpendTrack.Infrastructure;
using Testcontainers.PostgreSql;

namespace SpendTrack.IntegrationTests;

public sealed class ApiFlowsTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:17.2-alpine").Build();
    private WebApplicationFactory<Program> _factory = null!;
    private HttpClient _client = null!;

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b => b.ConfigureAppConfiguration((_, c) =>
            c.AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:SpendTrack"] = _postgres.GetConnectionString() })));
        _client = _factory.CreateClient();
        using var scope = _factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<SpendTrackDb>().Database.MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        _client.Dispose(); await _factory.DisposeAsync(); await _postgres.DisposeAsync();
    }

    private async Task<Guid> Category(string name)
    {
        var result = await _client.PostAsJsonAsync("/api/categories", new { name, monthlyLimit = (decimal?)1000 });
        Assert.Equal(HttpStatusCode.Created, result.StatusCode);
        using var json = JsonDocument.Parse(await result.Content.ReadAsStringAsync());
        return json.RootElement.GetProperty("id").GetGuid();
    }

    private async Task<JsonDocument> Import(string csv)
    {
        using var form = new MultipartFormDataContent();
        form.Add(new ByteArrayContent(System.Text.Encoding.UTF8.GetBytes(csv)), "file", "data.csv");
        var response = await _client.PostAsync("/api/imports", form);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return JsonDocument.Parse(body);
    }

    [Fact]
    public async Task UC01_create_read_report_and_restrict_category_delete()
    {
        var category = await Category("UC01-" + Guid.NewGuid().ToString("N"));
        var created = await _client.PostAsJsonAsync("/api/transactions", new { categoryId = category, amount = 15000m, type = "Expense", date = "2026-12-10", description = "Synthetic purchase" });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        using var item = JsonDocument.Parse(await created.Content.ReadAsStringAsync());
        var id = item.RootElement.GetProperty("id").GetGuid();
        Assert.Equal(15000m, (await _client.GetFromJsonAsync<JsonElement>($"/api/transactions/{id}")).GetProperty("amount").GetDecimal());
        var report = await _client.GetFromJsonAsync<JsonElement>("/api/reports/monthly?month=2026-12");
        Assert.Equal(15000m, report.GetProperty("expense").GetDecimal());
        Assert.Equal(HttpStatusCode.Conflict, (await _client.DeleteAsync($"/api/categories/{category}")).StatusCode);
    }

    [Fact]
    public async Task Budget_report_includes_unused_categories_and_month_only_expenses()
    {
        var prefix = "Budget-" + Guid.NewGuid().ToString("N");
        var food = await Category(prefix + "-Food");
        var unused = await Category(prefix + "-Unused");
        foreach (var (amount, type, date) in new[]
        {
            (1200m, "Expense", "2026-12-10"),
            (5000m, "Income", "2026-12-10"),
            (100m, "Expense", "2027-01-01")
        })
        {
            var response = await _client.PostAsJsonAsync("/api/transactions", new { categoryId = food, amount, type, date, description = "Synthetic budget test" });
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        }
        var report = await _client.GetFromJsonAsync<JsonElement>("/api/reports/budget?month=2026-12");
        var budgets = report.GetProperty("budgets").EnumerateArray().ToArray();
        Assert.Equal(2, budgets.Length);
        var used = Assert.Single(budgets, x => x.GetProperty("categoryId").GetGuid() == food);
        Assert.Equal(1000m, used.GetProperty("monthlyLimit").GetDecimal());
        Assert.Equal(1200m, used.GetProperty("spent").GetDecimal());
        Assert.Equal(-200m, used.GetProperty("remaining").GetDecimal());
        Assert.True(used.GetProperty("overLimit").GetBoolean());
        var empty = Assert.Single(budgets, x => x.GetProperty("categoryId").GetGuid() == unused);
        Assert.Equal(0m, empty.GetProperty("spent").GetDecimal());
        Assert.Equal(1000m, empty.GetProperty("remaining").GetDecimal());
        Assert.False(empty.GetProperty("overLimit").GetBoolean());
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.GetAsync("/api/reports/budget?month=bad")).StatusCode);
    }

    [Fact]
    public async Task UC02_and_UC03_import_is_idempotent_and_month_boundaries_hold()
    {
        var name = "Import-" + Guid.NewGuid().ToString("N");
        await Category(name);
        var csv = $"external_id,date,type,amount,category,description\n{Guid.NewGuid():N},2026-12-01,Income,100000,{name},Salary\n{Guid.NewGuid():N},2026-12-02,Expense,15000,{name},Food\n{Guid.NewGuid():N},2027-01-01,Expense,5000,{name},Next month";
        using var first = await Import(csv);
        Assert.Equal(3, first.RootElement.GetProperty("importedCount").GetInt32());
        using var second = await Import(csv);
        Assert.Equal(0, second.RootElement.GetProperty("importedCount").GetInt32());
        Assert.Equal(3, second.RootElement.GetProperty("duplicateCount").GetInt32());
        var report = await _client.GetFromJsonAsync<JsonElement>("/api/reports/monthly?month=2026-12");
        Assert.Equal(100000m, report.GetProperty("income").GetDecimal());
        Assert.Equal(15000m, report.GetProperty("expense").GetDecimal());
        Assert.Equal(85000m, report.GetProperty("balance").GetDecimal());
    }

    [Fact]
    public async Task UC04_invalid_csv_is_atomic_then_corrected_import_succeeds()
    {
        var name = "Repair-" + Guid.NewGuid().ToString("N"); await Category(name);
        var id = Guid.NewGuid().ToString("N");
        var header = "external_id,date,type,amount,category,description\n";
        var valid = $"{id},2026-12-03,Expense,10,{name},Test";
        using var form = new MultipartFormDataContent();
        form.Add(new ByteArrayContent(System.Text.Encoding.UTF8.GetBytes(header + valid + $"\nBAD,2026-12-04,Expense,-1,{name},Bad")), "file", "bad.csv");
        var rejected = await _client.PostAsync("/api/imports", form);
        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        Assert.Contains("amount", await rejected.Content.ReadAsStringAsync());
        var before = await _client.GetFromJsonAsync<JsonElement>("/api/transactions?month=2026-12");
        Assert.Equal(0, before.GetProperty("total").GetInt32());
        using var imported = await Import(header + valid);
        Assert.Equal(1, imported.RootElement.GetProperty("importedCount").GetInt32());
    }

    [Fact]
    public async Task Health_version_and_validation_routes()
    {
        Assert.Equal(HttpStatusCode.OK, (await _client.GetAsync("/healthz")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _client.GetAsync("/readyz")).StatusCode);
        Assert.True((await _client.GetFromJsonAsync<JsonElement>("/version")).TryGetProperty("version", out _));
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.PostAsJsonAsync("/api/transactions", new { categoryId = Guid.NewGuid(), amount = -1, type = "Expense", date = "2026-12-01", description = "Invalid" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync($"/api/transactions/{Guid.NewGuid()}")).StatusCode);
    }

    [Fact]
    public async Task Parallel_imports_store_one_transaction()
    {
        var name = "Parallel-" + Guid.NewGuid().ToString("N");
        await Category(name);
        var csv = $"external_id,date,type,amount,category,description\n{Guid.NewGuid():N},2026-12-05,Expense,20,{name},Parallel";
        var results = await Task.WhenAll(Import(csv), Import(csv));
        try
        {
            Assert.Equal(1, results.Sum(x => x.RootElement.GetProperty("importedCount").GetInt32()));
            Assert.Equal(1, results.Sum(x => x.RootElement.GetProperty("duplicateCount").GetInt32()));
        }
        finally { foreach (var result in results) result.Dispose(); }
        var list = await _client.GetFromJsonAsync<JsonElement>("/api/transactions?month=2026-12");
        Assert.Equal(1, list.GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Changed_external_id_is_conflict_without_partial_save()
    {
        var name = "Conflict-" + Guid.NewGuid().ToString("N");
        await Category(name);
        var id = Guid.NewGuid().ToString("N");
        var header = "external_id,date,type,amount,category,description\n";
        using var first = await Import(header + $"{id},2026-12-06,Expense,20,{name},First");
        using var form = new MultipartFormDataContent();
        form.Add(new ByteArrayContent(System.Text.Encoding.UTF8.GetBytes(header + $"{id},2026-12-06,Expense,21,{name},Changed")), "file", "conflict.csv");
        var response = await _client.PostAsync("/api/imports", form);
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var list = await _client.GetFromJsonAsync<JsonElement>("/api/transactions?month=2026-12");
        Assert.Equal(1, list.GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Database_outage_returns_dependency_unavailable()
    {
        var id = Guid.NewGuid();
        await _postgres.StopAsync();
        Assert.Equal(HttpStatusCode.OK, (await _client.GetAsync("/healthz")).StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await _client.GetAsync("/readyz")).StatusCode);
        var response = await _client.GetAsync($"/api/transactions/{id}");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }
}
