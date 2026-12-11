namespace SpendTrack.IntegrationTests;

public class MetricsTests
{
    [Fact]
    public void Histogram_buckets_are_cumulative()
    {
        var metrics = new Metrics();
        metrics.Request("/api/transactions/{id}", "GET", 200, 0.12);
        var output = metrics.Export();
        Assert.Contains("le=\"0.1\"} 0", output);
        Assert.Contains("le=\"0.25\"} 1", output);
        Assert.Contains("http_request_duration_seconds_count", output);
    }

    [Fact]
    public void Import_outcomes_and_rows_are_bounded()
    {
        var metrics = new Metrics();
        metrics.Request("/api/imports", "POST", 409, 0.3);
        metrics.ImportedRows(2, 1);
        var output = metrics.Export();
        Assert.Contains("spendtrack_imports_total{outcome=\"conflict\"} 1", output);
        Assert.Contains("spendtrack_import_rows_total{outcome=\"imported\"} 2", output);
        Assert.Contains("spendtrack_import_rows_total{outcome=\"duplicate\"} 1", output);
    }

    [Fact]
    public void Readiness_and_created_counter_are_exposed()
    {
        var metrics = new Metrics();
        metrics.Readiness(true);
        metrics.TransactionCreated(3);
        var output = metrics.Export();
        Assert.Contains("spendtrack_readiness 1", output);
        Assert.Contains("spendtrack_transactions_created_total 3", output);
    }
}
