using GuessWho.Catalog.Infrastructure.Storage;
using Microsoft.Extensions.Configuration;

namespace GuessWho.PerformanceTests;

/// <summary>
/// Settings of the S3 vs PostgreSQL storage latency benchmark: the <c>StorageBenchmark</c> section of
/// <c>perfsettings.local.json</c>, overridden by <c>StorageBenchmark__*</c> environment variables.
/// </summary>
internal sealed class StorageBenchmarkSettings
{
    public const string SectionName = "StorageBenchmark";

    /// <summary>Opt-in switch: the benchmark talks to a real bucket and database.</summary>
    public bool Enabled { get; set; }

    /// <summary>Measured rounds per payload; each round writes, reads and deletes one object in both stores.</summary>
    public int Iterations { get; set; } = 100;

    /// <summary>Rounds run first and not measured (connection set-up, JIT, TLS).</summary>
    public int Warmup { get; set; } = 10;

    /// <summary>Free-text label stored with the results, e.g. "from the production host".</summary>
    public string? Label { get; set; }

    /// <summary>Where results go; defaults to <c>perf-results</c> at the repository root.</summary>
    public string? OutputDirectory { get; set; }

    /// <summary>The bucket to measure. The benchmark only touches keys under <c>benchmark/{runId}/</c>.</summary>
    public S3Options S3 { get; set; } = new();

    /// <summary>
    /// The PostgreSQL database to measure. The benchmark creates the schema <c>benchmark</c> with one table and
    /// drops it at the end; it never touches the app's tables.
    /// </summary>
    public string? Postgres { get; set; }

    /// <summary>Object sizes to measure; the defaults match the catalog's objects.</summary>
    public List<BenchmarkPayload> Payloads { get; set; } = [];

    public static readonly BenchmarkPayload[] DefaultPayloads =
    [
        new() { Name = "summary (JSON)", Bytes = 6 * 1024, Kind = PayloadKind.Text, ContentType = "application/json; charset=utf-8" },
        new() { Name = "article (text)", Bytes = 150 * 1024, Kind = PayloadKind.Text, ContentType = "text/plain; charset=utf-8" },
        new() { Name = "photo (JPEG)", Bytes = 250 * 1024, Kind = PayloadKind.Binary, ContentType = "image/jpeg" },
    ];

    public static StorageBenchmarkSettings Load()
    {
        var configuration = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(Paths.ProjectDirectory, "perfsettings.local.json"), optional: true)
            .AddEnvironmentVariables()
            .Build();

        var settings = configuration.GetSection(SectionName).Get<StorageBenchmarkSettings>() ?? new StorageBenchmarkSettings();
        if (settings.Payloads.Count == 0)
        {
            settings.Payloads.AddRange(DefaultPayloads);
        }

        return settings;
    }
}

internal enum PayloadKind
{
    /// <summary>Prose-like text, which PostgreSQL compresses (like the articles and summaries).</summary>
    Text,

    /// <summary>Random bytes, which do not compress (like JPEG/PNG/WebP photos).</summary>
    Binary,
}

internal sealed class BenchmarkPayload
{
    public string Name { get; set; } = "";

    public int Bytes { get; set; }

    public PayloadKind Kind { get; set; }

    public string ContentType { get; set; } = "application/octet-stream";
}
