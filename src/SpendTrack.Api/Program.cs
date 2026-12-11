using System.Data;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using SpendTrack.Application;
using SpendTrack.Domain;
using SpendTrack.Infrastructure;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddDbContext<SpendTrackDb>((services, options) =>
{
    var configuration = services.GetRequiredService<IConfiguration>();
    var connectionText = configuration.GetConnectionString("SpendTrack") ?? throw new InvalidOperationException("ConnectionStrings:SpendTrack is required");
    var connectionBuilder = new NpgsqlConnectionStringBuilder(connectionText);
    if (configuration["SpendTrack:DbPassword"] is { Length: > 0 } password) connectionBuilder.Password = password;
    options.UseNpgsql(connectionBuilder.ConnectionString);
});
builder.Services.AddSingleton<Metrics>();
builder.Services.AddOpenApi();
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Logging.ClearProviders();
builder.Logging.AddJsonConsole();
var app = builder.Build();
var metrics = app.Services.GetRequiredService<Metrics>();

if (args.Contains("--migrate"))
{
    using var scope = app.Services.CreateScope();
    await scope.ServiceProvider.GetRequiredService<SpendTrackDb>().Database.MigrateAsync();
    return;
}

app.Use(async (context, next) =>
{
    var started = Stopwatch.StartNew();
    context.Response.Headers["X-Request-ID"] = context.TraceIdentifier;
    try { await next(); }
    catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: "23505" })
    { await Error(context, 409, "duplicate", "Unique constraint conflict"); }
    catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: "23503" })
    { await Error(context, 409, "reference_conflict", "Referenced data exists or is missing"); }
    catch (Exception e) when (e is NpgsqlException or TimeoutException or DbUpdateException ||
        e is InvalidOperationException { InnerException: NpgsqlException or TimeoutException })
    { metrics.DatabaseError(); app.Logger.LogError("database_error type={ErrorType} request_id={RequestId}", e.GetType().Name, context.TraceIdentifier); await Error(context, 503, "dependency_unavailable", "Database unavailable"); }
    finally
    {
        var route = (context.GetEndpoint() as Microsoft.AspNetCore.Routing.RouteEndpoint)?.RoutePattern.RawText ?? "unmatched";
        metrics.Request(route, context.Request.Method, context.Response.StatusCode, started.Elapsed.TotalSeconds);
        app.Logger.LogInformation("request route={Route} method={Method} status={Status} duration_ms={Duration} request_id={RequestId}", route, context.Request.Method, context.Response.StatusCode, started.ElapsedMilliseconds, context.TraceIdentifier);
    }
});

app.MapGet("/healthz", () => Results.Ok(new { status = "alive" }));
app.MapGet("/readyz", async (SpendTrackDb db) =>
{
    try
    {
        if (!await db.Database.CanConnectAsync() || (await db.Database.GetPendingMigrationsAsync()).Any())
        {
            metrics.Readiness(false);
            return Results.Problem(statusCode: 503, title: "Schema not ready");
        }
        metrics.Readiness(true);
        return Results.Ok(new { status = "ready" });
    }
    catch { metrics.Readiness(false); metrics.DatabaseError(); return Results.Problem(statusCode: 503, title: "Database unavailable"); }
});
app.MapGet("/version", () => Results.Ok(new { version = Environment.GetEnvironmentVariable("SPENDTRACK_VERSION") ?? "dev", commit = Environment.GetEnvironmentVariable("SPENDTRACK_COMMIT") ?? "unknown" }));
app.MapOpenApi();
app.MapGet("/metrics", () => Results.Text(metrics.Export(), "text/plain; version=0.0.4; charset=utf-8"));

app.MapGet("/api/categories", async (SpendTrackDb db) => await db.Categories.AsNoTracking().OrderBy(x => x.Name).Select(x => new CategoryResponse(x.Id, x.Name, x.MonthlyLimit)).ToListAsync());
app.MapPost("/api/categories", async (CategoryInput input, SpendTrackDb db) =>
{
    if (!ValidCategory(input)) return Bad("invalid_category", "Name must be 1-100 chars; limit nonnegative with at most 2 decimals");
    var item = new Category { Name = input.Name.Trim(), MonthlyLimit = input.MonthlyLimit };
    db.Categories.Add(item); await db.SaveChangesAsync();
    return Results.Created($"/api/categories/{item.Id}", new CategoryResponse(item.Id, item.Name, item.MonthlyLimit));
});
app.MapPut("/api/categories/{id:guid}", async (Guid id, CategoryInput input, SpendTrackDb db) =>
{
    if (!ValidCategory(input)) return Bad("invalid_category", "Invalid category");
    var item = await db.Categories.FindAsync(id); if (item is null) return Results.NotFound();
    item.Name = input.Name.Trim(); item.MonthlyLimit = input.MonthlyLimit; await db.SaveChangesAsync(); return Results.Ok(new CategoryResponse(item.Id, item.Name, item.MonthlyLimit));
});
app.MapDelete("/api/categories/{id:guid}", async (Guid id, SpendTrackDb db) =>
{
    var item = await db.Categories.FindAsync(id); if (item is null) return Results.NotFound();
    if (await db.Transactions.AnyAsync(x => x.CategoryId == id)) return Results.Problem(statusCode: 409, title: "Category in use");
    db.Categories.Remove(item); await db.SaveChangesAsync(); return Results.NoContent();
});

app.MapGet("/api/transactions", async (string? month, Guid? categoryId, int? page, int? pageSize, SpendTrackDb db) =>
{
    if (page is < 1 || pageSize is < 1 or > 100) return Bad("invalid_paging", "page >= 1 and pageSize 1-100 required");
    var query = db.Transactions.AsNoTracking().AsQueryable();
    if (month is not null)
    {
        try { var (start, end) = Rules.Month(month); query = query.Where(x => x.Date >= start && x.Date < end); }
        catch (ArgumentException) { return Bad("invalid_month", "month must be yyyy-MM"); }
    }
    if (categoryId is not null) query = query.Where(x => x.CategoryId == categoryId);
    var total = await query.CountAsync();
    var items = await query.OrderByDescending(x => x.Date).ThenBy(x => x.Id).Skip(((page ?? 1) - 1) * (pageSize ?? 50)).Take(pageSize ?? 50).Select(x => new TransactionResponse(x.Id, x.CategoryId, x.Amount, x.Type, x.Date, x.Description, x.ExternalId)).ToListAsync();
    return Results.Ok(new { total, items });
});
app.MapGet("/api/transactions/{id:guid}", async (Guid id, SpendTrackDb db) =>
{
    var item = await db.Transactions.AsNoTracking().Where(x => x.Id == id).Select(x => new TransactionResponse(x.Id, x.CategoryId, x.Amount, x.Type, x.Date, x.Description, x.ExternalId)).SingleOrDefaultAsync();
    return item is null ? Results.NotFound() : Results.Ok(item);
});
app.MapPost("/api/transactions", async (TransactionInput input, SpendTrackDb db) =>
{
    if (!ValidTransaction(input)) return Bad("invalid_transaction", "Invalid amount, type, date or description");
    if (!await db.Categories.AnyAsync(x => x.Id == input.CategoryId)) return Bad("invalid_category", "Category does not exist");
    var item = MakeTransaction(input); db.Transactions.Add(item); await db.SaveChangesAsync(); metrics.TransactionCreated();
    return Results.Created($"/api/transactions/{item.Id}", Response(item));
});
app.MapPut("/api/transactions/{id:guid}", async (Guid id, TransactionInput input, SpendTrackDb db) =>
{
    if (!ValidTransaction(input)) return Bad("invalid_transaction", "Invalid transaction");
    var item = await db.Transactions.FindAsync(id); if (item is null) return Results.NotFound();
    if (!await db.Categories.AnyAsync(x => x.Id == input.CategoryId)) return Bad("invalid_category", "Category does not exist");
    item.CategoryId = input.CategoryId; item.Amount = input.Amount; item.Type = input.Type; item.Date = input.Date; item.Description = input.Description;
    await db.SaveChangesAsync(); return Results.Ok(Response(item));
});
app.MapDelete("/api/transactions/{id:guid}", async (Guid id, SpendTrackDb db) =>
{
    var item = await db.Transactions.FindAsync(id); if (item is null) return Results.NotFound();
    db.Transactions.Remove(item); await db.SaveChangesAsync(); return Results.NoContent();
});

app.MapPost("/api/imports", async (HttpRequest request, SpendTrackDb db) =>
{
    var maxBody = request.HttpContext.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>();
    if (maxBody is { IsReadOnly: false }) maxBody.MaxRequestBodySize = 1_100_000;
    if (request.ContentLength > 1_100_000) return Results.Problem(statusCode: 413, title: "File too large");
    if (!request.HasFormContentType) return Bad("invalid_upload", "multipart/form-data required");
    var file = request.Form.Files.GetFile("file");
    if (file is null) return Bad("missing_file", "file field required");
    if (file.Length > 1024 * 1024) return Results.Problem(statusCode: 413, title: "File too large");
    byte[] bytes;
    using (var stream = new MemoryStream()) { await file.CopyToAsync(stream); bytes = stream.ToArray(); }
    string csv;
    try { csv = new UTF8Encoding(false, true).GetString(bytes); }
    catch (DecoderFallbackException) { return Bad("invalid_encoding", "UTF-8 required"); }
    var (rows, errors) = CsvParser.Parse(csv);
    if (errors.Count > 0) return Results.BadRequest(new { code = "invalid_csv", errors });
    if (rows.Count == 0) return Bad("empty_csv", "At least one data row required");
    await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
    await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(83492107)");
    var categories = await db.Categories.ToDictionaryAsync(x => x.Name);
    var unknown = rows.FirstOrDefault(x => !categories.ContainsKey(x.Category));
    if (unknown is not null) return Results.BadRequest(new { code = "invalid_csv", errors = new[] { new CsvError(unknown.Line, "unknown_category") } });
    var ids = rows.Select(x => x.ExternalId).Distinct().ToList();
    var existing = await db.Transactions.Include(x => x.Category).Where(x => x.Source == "csv" && ids.Contains(x.ExternalId!)).ToDictionaryAsync(x => x.ExternalId!);
    var pending = new Dictionary<string, CsvRow>();
    var batch = new ImportBatch { FileHash = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant(), Status = "completed" };
    foreach (var row in rows)
    {
        if (existing.TryGetValue(row.ExternalId, out var saved))
        {
            if (!Rules.Same(row, saved)) return Results.Conflict(new { code = "external_id_conflict", line = row.Line });
            batch.DuplicateCount++; continue;
        }
        if (pending.TryGetValue(row.ExternalId, out var prior))
        {
            if (prior with { Line = row.Line } != row) return Results.Conflict(new { code = "external_id_conflict", line = row.Line });
            batch.DuplicateCount++; continue;
        }
        pending.Add(row.ExternalId, row);
        db.Transactions.Add(new Transaction { CategoryId = categories[row.Category].Id, ImportBatchId = batch.Id, ExternalId = row.ExternalId, Source = "csv", Date = row.Date, Type = row.Type, Amount = row.Amount, Description = row.Description });
        batch.ImportedCount++;
    }
    db.ImportBatches.Add(batch); await db.SaveChangesAsync(); await tx.CommitAsync(); metrics.ImportedRows(batch.ImportedCount, batch.DuplicateCount); metrics.TransactionCreated(batch.ImportedCount);
    return Results.Ok(new { batch.Id, batch.Status, batch.ImportedCount, batch.DuplicateCount });
}).DisableAntiforgery();
app.MapGet("/api/imports/{id:guid}", async (Guid id, SpendTrackDb db) =>
{
    var batch = await db.ImportBatches.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id);
    return batch is null ? Results.NotFound() : Results.Ok(new { batch.Id, batch.FileHash, batch.Status, batch.ImportedCount, batch.DuplicateCount, batch.CreatedAt });
});
app.MapGet("/api/reports/monthly", async (string month, SpendTrackDb db) =>
{
    DateOnly start, end;
    try { (start, end) = Rules.Month(month); } catch { return Bad("invalid_month", "month must be yyyy-MM"); }
    var query = db.Transactions.AsNoTracking().Where(x => x.Date >= start && x.Date < end);
    var sums = await query.GroupBy(x => x.Type).Select(g => new { Type = g.Key, Total = g.Sum(x => x.Amount) }).ToListAsync();
    var income = sums.FirstOrDefault(x => x.Type == TransactionType.Income)?.Total ?? 0;
    var expense = sums.FirstOrDefault(x => x.Type == TransactionType.Expense)?.Total ?? 0;
    var byCategory = await query.Where(x => x.Type == TransactionType.Expense).GroupBy(x => new { x.CategoryId, x.Category.Name, x.Category.MonthlyLimit }).Select(g => new { g.Key.CategoryId, Category = g.Key.Name, Total = g.Sum(x => x.Amount), MonthlyLimit = g.Key.MonthlyLimit }).ToListAsync();
    return Results.Ok(new { month, income, expense, balance = income - expense, categories = byCategory.Select(x => new { x.CategoryId, x.Category, x.Total, x.MonthlyLimit, OverLimit = x.MonthlyLimit != null && x.Total > x.MonthlyLimit }) });
});
app.MapGet("/api/reports/budget", async (string month, SpendTrackDb db) =>
{
    DateOnly start, end;
    try { (start, end) = Rules.Month(month); } catch { return Bad("invalid_month", "month must be yyyy-MM"); }
    var budgets = await db.Categories.AsNoTracking()
        .Where(c => c.MonthlyLimit != null)
        .OrderBy(c => c.Name)
        .Select(c => new
        {
            c.Id,
            c.Name,
            Limit = c.MonthlyLimit!.Value,
            Spent = db.Transactions.Where(t => t.CategoryId == c.Id && t.Date >= start && t.Date < end && t.Type == TransactionType.Expense)
                .Sum(t => (decimal?)t.Amount) ?? 0m
        }).ToListAsync();
    return Results.Ok(new { month, budgets = budgets.Select(x => new { categoryId = x.Id, category = x.Name, monthlyLimit = x.Limit, spent = x.Spent, remaining = x.Limit - x.Spent, overLimit = x.Spent > x.Limit }) });
});

app.Run();

static IResult Bad(string code, string detail) => Results.Problem(statusCode: 400, title: code, detail: detail);
static bool ValidCategory(CategoryInput x) => Rules.ValidName(x.Name) && (x.MonthlyLimit is null || x.MonthlyLimit >= 0 && decimal.Round(x.MonthlyLimit.Value, 2) == x.MonthlyLimit);
static bool ValidTransaction(TransactionInput x) => x.CategoryId != Guid.Empty && Rules.ValidMoney(x.Amount) && Enum.IsDefined(x.Type) && x.Date != default && Rules.ValidDescription(x.Description);
static Transaction MakeTransaction(TransactionInput x) => new() { CategoryId = x.CategoryId, Amount = x.Amount, Type = x.Type, Date = x.Date, Description = x.Description };
static TransactionResponse Response(Transaction x) => new(x.Id, x.CategoryId, x.Amount, x.Type, x.Date, x.Description, x.ExternalId);
static async Task Error(HttpContext c, int status, string code, string detail)
{
    if (c.Response.HasStarted) return;
    c.Response.Clear(); c.Response.StatusCode = status;
    await Results.Problem(statusCode: status, title: code, detail: detail).ExecuteAsync(c);
}
public record CategoryInput(string Name, decimal? MonthlyLimit);
public record CategoryResponse(Guid Id, string Name, decimal? MonthlyLimit);
public record TransactionInput(Guid CategoryId, decimal Amount, TransactionType Type, DateOnly Date, string Description);
public record TransactionResponse(Guid Id, Guid CategoryId, decimal Amount, TransactionType Type, DateOnly Date, string Description, string? ExternalId);
public partial class Program { }
