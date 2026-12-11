using System.Collections.Concurrent;
using System.Text;

public sealed class Metrics
{
    private static readonly double[] Buckets = [0.005, 0.01, 0.025, 0.05, 0.1, 0.25, 0.5, 1, 2.5, 5, 10];
    private readonly ConcurrentDictionary<(string Route, string Method, int Status), Histogram> _http = new();
    private readonly ConcurrentDictionary<string, long> _imports = new();
    private readonly ConcurrentDictionary<string, long> _rows = new();
    private readonly ConcurrentDictionary<string, Histogram> _importDurations = new();
    private long _databaseErrors;
    private long _transactionsCreated;
    private int _ready;

    public void Request(string route, string method, int status, double seconds)
    {
        if (route == "/metrics") return;
        _http.GetOrAdd((route, method, status), _ => new Histogram()).Observe(seconds);
        if (route == "/api/imports" && method == "POST")
        {
            var outcome = status < 300 ? "success" : status == 409 ? "conflict" : status >= 500 ? "dependency_error" : "invalid";
            _imports.AddOrUpdate(outcome, 1, (_, value) => value + 1);
            _importDurations.GetOrAdd(outcome, _ => new Histogram()).Observe(seconds);
        }
    }
    public void ImportedRows(int count, int duplicates)
    {
        _rows.AddOrUpdate("imported", count, (_, value) => value + count);
        _rows.AddOrUpdate("duplicate", duplicates, (_, value) => value + duplicates);
    }
    public void DatabaseError() => Interlocked.Increment(ref _databaseErrors);
    public void TransactionCreated(int count = 1) => Interlocked.Add(ref _transactionsCreated, count);
    public void Readiness(bool ready) => Volatile.Write(ref _ready, ready ? 1 : 0);

    public string Export()
    {
        var b = new StringBuilder();
        b.AppendLine("# TYPE http_requests_total counter");
        foreach (var (key, h) in _http)
            b.AppendLine($"http_requests_total{{route=\"{Escape(key.Route)}\",method=\"{Escape(key.Method)}\",status=\"{key.Status}\"}} {h.Count}");
        b.AppendLine("# TYPE http_request_duration_seconds histogram");
        foreach (var (key, h) in _http)
            WriteHistogram(b, "http_request_duration_seconds", $"route=\"{Escape(key.Route)}\",method=\"{Escape(key.Method)}\",status=\"{key.Status}\"", h);
        b.AppendLine("# TYPE spendtrack_imports_total counter");
        foreach (var (outcome, count) in _imports) b.AppendLine($"spendtrack_imports_total{{outcome=\"{outcome}\"}} {count}");
        b.AppendLine("# TYPE spendtrack_import_rows_total counter");
        foreach (var (outcome, count) in _rows) b.AppendLine($"spendtrack_import_rows_total{{outcome=\"{outcome}\"}} {count}");
        b.AppendLine("# TYPE spendtrack_import_duration_seconds histogram");
        foreach (var (outcome, h) in _importDurations) WriteHistogram(b, "spendtrack_import_duration_seconds", $"outcome=\"{outcome}\"", h);
        b.AppendLine($"# TYPE spendtrack_database_errors_total counter\nspendtrack_database_errors_total {Volatile.Read(ref _databaseErrors)}");
        b.AppendLine($"# TYPE spendtrack_transactions_created_total counter\nspendtrack_transactions_created_total {Volatile.Read(ref _transactionsCreated)}");
        b.AppendLine($"# TYPE spendtrack_readiness gauge\nspendtrack_readiness {Volatile.Read(ref _ready)}");
        return b.ToString();
    }

    private static void WriteHistogram(StringBuilder b, string name, string labels, Histogram h)
    {
        var snapshot = h.Snapshot();
        for (var i = 0; i < Buckets.Length; i++) b.AppendLine($"{name}_bucket{{{labels},le=\"{Buckets[i].ToString(System.Globalization.CultureInfo.InvariantCulture)}\"}} {snapshot.Buckets[i]}");
        b.AppendLine($"{name}_bucket{{{labels},le=\"+Inf\"}} {snapshot.Count}");
        b.AppendLine($"{name}_sum{{{labels}}} {snapshot.Sum.ToString(System.Globalization.CultureInfo.InvariantCulture)}");
        b.AppendLine($"{name}_count{{{labels}}} {snapshot.Count}");
    }
    private static string Escape(string value) => value.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n");

    private sealed class Histogram
    {
        private readonly long[] _buckets = new long[Buckets.Length];
        private long _count;
        private double _sum;
        public long Count => Volatile.Read(ref _count);
        public void Observe(double value)
        {
            lock (_buckets)
            {
                for (var i = 0; i < Buckets.Length; i++) if (value <= Buckets[i]) _buckets[i]++;
                _sum += value;
                _count++;
            }
        }
        public (long[] Buckets, long Count, double Sum) Snapshot()
        {
            lock (_buckets) return ((long[])_buckets.Clone(), _count, _sum);
        }
    }
}
