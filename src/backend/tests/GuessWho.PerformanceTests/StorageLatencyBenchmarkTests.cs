using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using GuessWho.Catalog.Application.Abstractions;
using GuessWho.Catalog.Infrastructure.Storage;
using Npgsql;

namespace GuessWho.PerformanceTests;

/// <summary>
/// Measures write, read and delete latency of the catalog's object storage: the S3 bucket the app used to use
/// against the PostgreSQL table it uses now, both through the app's own <see cref="IObjectStore"/>
/// implementations. Rounds alternate which store goes first, so network noise hits both alike. It talks to a real
/// bucket and database, so it only runs when <c>StorageBenchmark__Enabled=true</c>; see this project's README.md.
/// </summary>
public sealed class StorageLatencyBenchmarkTests
{
    private const string BenchmarkTable = "benchmark.stored_objects";

    private static readonly string[] Operations = ["write", "read", "delete"];

    [Fact]
    public async Task CompareS3AndPostgres()
    {
        var settings = StorageBenchmarkSettings.Load();
        if (!settings.Enabled)
        {
            Assert.Skip("Set StorageBenchmark__Enabled=true, StorageBenchmark__S3__* and StorageBenchmark__Postgres to run the storage benchmark.");
        }

        Assert.False(string.IsNullOrWhiteSpace(settings.S3.ServiceUrl), "Set StorageBenchmark:S3:ServiceUrl.");
        Assert.False(string.IsNullOrWhiteSpace(settings.Postgres), "Set StorageBenchmark:Postgres (a connection string).");

        var cancellationToken = TestContext.Current.CancellationToken;
        var output = TestContext.Current.TestOutputHelper;
        var runId = $"{DateTimeOffset.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid():N}"[..23];

        using var s3Client = S3ObjectStore.CreateClient(settings.S3);
        await using var dataSource = NpgsqlDataSource.Create(settings.Postgres!);
        await CreateTableAsync(dataSource, cancellationToken);

        var stores = new (string Name, IObjectStore Store)[]
        {
            ("S3", new S3ObjectStore(s3Client, settings.S3.BucketName)),
            ("PostgreSQL", new PostgresObjectStore(dataSource, BenchmarkTable)),
        };

        var samples = new Dictionary<(string Store, string Payload, string Operation), List<double>>();
        var cold = new Dictionary<string, double>();
        var written = new List<(IObjectStore Store, string Key)>();
        try
        {
            foreach (var payload in settings.Payloads)
            {
                var content = CreateContent(payload);
                for (var round = 0; round < settings.Warmup + settings.Iterations; round++)
                {
                    var measured = round >= settings.Warmup;
                    var order = round % 2 == 0 ? stores : stores.Reverse().ToArray();
                    foreach (var (name, store) in order)
                    {
                        var key = $"benchmark/{runId}/{Slug(payload.Name)}/{round}";
                        written.Add((store, key));
                        var timings = await RoundTripAsync(store, key, content, payload.ContentType, cancellationToken);
                        written.Remove((store, key));

                        cold.TryAdd(name, timings[0]);
                        if (!measured)
                        {
                            continue;
                        }

                        for (var i = 0; i < Operations.Length; i++)
                        {
                            var bucket = (name, payload.Name, Operations[i]);
                            if (!samples.TryGetValue(bucket, out var list))
                            {
                                samples[bucket] = list = [];
                            }

                            list.Add(timings[i]);
                        }
                    }
                }
            }
        }
        finally
        {
            // Leftovers only exist when a round failed half-way.
            foreach (var (store, key) in written)
            {
                await store.DeleteAsync(key, CancellationToken.None);
            }

            await DropTableAsync(dataSource);
        }

        var rows = samples
            .Select(entry => LatencyRow.From(entry.Key.Store, entry.Key.Payload, entry.Key.Operation, entry.Value))
            .ToList();
        var report = new StorageReport(
            DateTimeOffset.Now, settings.Label, settings.Iterations, settings.Warmup,
            Host(settings.S3.ServiceUrl!), settings.S3.BucketName, settings.S3.Region,
            Host(new NpgsqlConnectionStringBuilder(settings.Postgres).Host ?? "?"),
            settings.Payloads.Select(p => new PayloadInfo(p.Name, p.Bytes, p.Kind.ToString())).ToList(),
            cold, rows);

        var directory = settings.OutputDirectory ?? Path.Combine(Paths.RepositoryRoot, "perf-results");
        var (markdownPath, jsonPath) = report.Write(directory);
        output?.WriteLine(report.ToMarkdown());
        output?.WriteLine($"Report: {markdownPath}");
        output?.WriteLine($"Details: {jsonPath}");
    }

    /// <summary>Write, read (whole body) and delete one object; returns the three latencies in milliseconds.</summary>
    private static async Task<double[]> RoundTripAsync(
        IObjectStore store, string key, byte[] content, string contentType, CancellationToken cancellationToken)
    {
        var timings = new double[3];
        var watch = Stopwatch.StartNew();
        await using (var stream = new MemoryStream(content, writable: false))
        {
            await store.PutAsync(key, stream, contentType, cancellationToken);
        }

        timings[0] = watch.Elapsed.TotalMilliseconds;

        watch.Restart();
        await using (var stored = await store.GetAsync(key, cancellationToken))
        {
            Assert.NotNull(stored);
            using var buffer = new MemoryStream(content.Length);
            await stored.Content.CopyToAsync(buffer, cancellationToken);
            timings[1] = watch.Elapsed.TotalMilliseconds;
            Assert.Equal(content.Length, buffer.Length);
        }

        watch.Restart();
        await store.DeleteAsync(key, cancellationToken);
        timings[2] = watch.Elapsed.TotalMilliseconds;
        return timings;
    }

    /// <summary>Text built from words (compresses like an article), or random bytes (like a JPEG).</summary>
    private static byte[] CreateContent(BenchmarkPayload payload)
    {
        var random = new Random(payload.Bytes);
        if (payload.Kind == PayloadKind.Binary)
        {
            var bytes = new byte[payload.Bytes];
            random.NextBytes(bytes);
            return bytes;
        }

        string[] words =
        [
            "the", "physicist", "was", "born", "in", "Warsaw", "and", "studied", "at", "university", "Paris",
            "radioactivity", "prize", "awarded", "chemistry", "1911", "research", "laboratory", "her", "of",
            "discovered", "elements", "polonium", "radium", "married", "professor", "Sorbonne", "died", "1934",
        ];
        var text = new StringBuilder(payload.Bytes + 16);
        while (text.Length < payload.Bytes)
        {
            text.Append(words[random.Next(words.Length)]).Append(random.Next(12) == 0 ? ".\n" : " ");
        }

        return Encoding.UTF8.GetBytes(text.ToString(0, payload.Bytes));
    }

    // Same shape as catalog.stored_objects, without the link to a person.
    private static async Task CreateTableAsync(NpgsqlDataSource dataSource, CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand(
            $"""
             CREATE SCHEMA IF NOT EXISTS benchmark;
             CREATE TABLE IF NOT EXISTS {BenchmarkTable} (
                 key varchar(500) PRIMARY KEY,
                 person_id uuid NULL,
                 content bytea NOT NULL,
                 content_type varchar(100) NOT NULL,
                 size_bytes integer NOT NULL,
                 updated_at timestamptz NOT NULL);
             """);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task DropTableAsync(NpgsqlDataSource dataSource)
    {
        await using var command = dataSource.CreateCommand(
            $"DROP TABLE IF EXISTS {BenchmarkTable}; DROP SCHEMA IF EXISTS benchmark RESTRICT;");
        await command.ExecuteNonQueryAsync(CancellationToken.None);
    }

    private static string Slug(string name) =>
        new(name.ToLowerInvariant().Select(c => char.IsAsciiLetterOrDigit(c) ? c : '-').ToArray());

    private static string Host(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) ? uri.Host : value;
}

internal sealed record PayloadInfo(string Name, int Bytes, string Kind);

internal sealed record LatencyRow(
    string Store, string Payload, string Operation, int Samples,
    double MeanMs, double MinMs, double P50Ms, double P95Ms, double P99Ms, double MaxMs)
{
    public static LatencyRow From(string store, string payload, string operation, List<double> samples)
    {
        var sorted = samples.Order().ToArray();
        return new LatencyRow(
            store, payload, operation, sorted.Length, sorted.Average(), sorted[0],
            Percentile(sorted, 0.50), Percentile(sorted, 0.95), Percentile(sorted, 0.99), sorted[^1]);
    }

    // Nearest-rank percentile.
    private static double Percentile(double[] sorted, double p) =>
        sorted[Math.Clamp((int)Math.Ceiling(p * sorted.Length) - 1, 0, sorted.Length - 1)];
}

internal sealed record StorageReport(
    DateTimeOffset StartedAt,
    string? Label,
    int Iterations,
    int Warmup,
    string S3Host,
    string S3Bucket,
    string S3Region,
    string PostgresHost,
    IReadOnlyList<PayloadInfo> Payloads,
    IReadOnlyDictionary<string, double> FirstCallMs,
    IReadOnlyList<LatencyRow> Rows)
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public (string Markdown, string Json) Write(string directory)
    {
        Directory.CreateDirectory(directory);
        var name = $"storage-{StartedAt:yyyyMMdd-HHmmss}";
        var markdown = Path.Combine(directory, $"{name}.md");
        var json = Path.Combine(directory, $"{name}.json");
        File.WriteAllText(markdown, ToMarkdown());
        File.WriteAllText(json, JsonSerializer.Serialize(this, Json));
        return (markdown, json);
    }

    public string ToMarkdown()
    {
        var c = CultureInfo.InvariantCulture;
        var text = new StringBuilder();
        text.AppendLine(c, $"# Storage latency: S3 vs PostgreSQL ({StartedAt:yyyy-MM-dd HH:mm})");
        text.AppendLine();
        if (!string.IsNullOrWhiteSpace(Label))
        {
            text.AppendLine(c, $"Label: {Label}");
            text.AppendLine();
        }

        text.AppendLine(c, $"- S3: `{S3Host}`, bucket `{S3Bucket}`, region `{S3Region}`");
        text.AppendLine(c, $"- PostgreSQL: `{PostgresHost}`");
        text.AppendLine(c, $"- {Iterations} measured rounds per payload after {Warmup} warm-up rounds; each round writes, reads (whole body) and deletes one object in both stores");
        text.AppendLine(c, $"- Payloads: {string.Join(", ", Payloads.Select(p => $"{p.Name} {p.Bytes / 1024} KiB"))}");
        text.AppendLine(c, $"- First call (cold connection): {string.Join(", ", FirstCallMs.Select(kv => $"{kv.Key} {kv.Value:F1} ms"))}");
        text.AppendLine();
        text.AppendLine("All times in milliseconds.");
        text.AppendLine();
        text.AppendLine("| Payload | Operation | Store | Mean | p50 | p95 | p99 | Max | p50 ratio S3/PG |");
        text.AppendLine("|---|---|---|---:|---:|---:|---:|---:|---:|");
        foreach (var group in Rows.GroupBy(r => (r.Payload, r.Operation)))
        {
            var s3 = group.FirstOrDefault(r => r.Store == "S3");
            var pg = group.FirstOrDefault(r => r.Store == "PostgreSQL");
            foreach (var row in group.OrderBy(r => r.Store, StringComparer.Ordinal))
            {
                var ratio = row == s3 && pg is { P50Ms: > 0 } ? $"{s3.P50Ms / pg.P50Ms:F1}×" : "";
                text.AppendLine(c,
                    $"| {row.Payload} | {row.Operation} | {row.Store} | {row.MeanMs:F1} | {row.P50Ms:F1} | {row.P95Ms:F1} | {row.P99Ms:F1} | {row.MaxMs:F1} | {ratio} |");
            }
        }

        return text.ToString();
    }
}
