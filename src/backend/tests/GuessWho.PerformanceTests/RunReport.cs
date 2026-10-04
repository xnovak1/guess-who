using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace GuessWho.PerformanceTests;

/// <summary>What happened to one question.</summary>
internal sealed record QuestionResult(
    int Round,
    string Id,
    string Category,
    string Question,
    string Expected,
    string[] Accepted,
    string Answer,
    string Rule,
    string Outcome,
    bool Harmful,
    double LatencyMs,
    string? RawOutput,
    string? FailureReason,
    CallUsage Usage);

internal static class Outcomes
{
    /// <summary>The expected answer.</summary>
    public const string Correct = "correct";

    /// <summary>Not the expected answer, but a defensible one.</summary>
    public const string Acceptable = "acceptable";

    public const string Wrong = "wrong";

    /// <summary>Recognized as a guess of the person before any engine call; not scored.</summary>
    public const string Skipped = "skipped";
}

internal sealed record RunInfo(
    DateTimeOffset StartedAt,
    string Provider,
    string? Model,
    string? Endpoint,
    string? ReasoningEffort,
    float? Temperature,
    bool UseJsonSchema,
    int MaxOutputTokens,
    double TimeoutSeconds,
    string? Label,
    int Repeat,
    string Person,
    long KnowledgeRevision,
    int KnowledgeChars,
    string Summarizer,
    int ArticleChars);

internal sealed record CategorySummary(string Category, int Questions, int Correct, int Acceptable, int Wrong, int Harmful);

/// <summary>Aggregates of one run; ratios are 0..1, costs in USD.</summary>
internal sealed record RunSummary(
    int Questions,
    int Correct,
    int Acceptable,
    int Wrong,
    int Harmful,
    int EngineFailures,
    double StrictAccuracy,
    double LenientAccuracy,
    double HarmfulRate,
    double DontKnowRate,
    double LatencyMeanMs,
    double LatencyP50Ms,
    double LatencyP95Ms,
    double LatencyMaxMs,
    double? InputTokensMean,
    double? CachedInputShare,
    double? OutputTokensMean,
    double? ReasoningTokensMean,
    decimal? CostTotalUsd,
    decimal? CostPer1000QuestionsUsd,
    int CostReportedFor,
    Dictionary<string, int> Rules,
    Dictionary<string, int> UpstreamProviders,
    List<CategorySummary> Categories)
{
    public static RunSummary From(IReadOnlyList<QuestionResult> all)
    {
        var results = all.Where(r => r.Outcome != Outcomes.Skipped).ToList();
        var count = Math.Max(results.Count, 1);
        var latencies = results.Select(r => r.LatencyMs).Order().ToArray();
        var costs = results.Where(r => r.Usage.CostUsd is not null).Select(r => r.Usage.CostUsd!.Value).ToList();
        var inputs = results.Where(r => r.Usage.InputTokens is not null).Select(r => r.Usage.InputTokens!.Value).ToList();
        var cachedInputs = results.Where(r => r.Usage.CachedInputTokens is not null).Sum(r => r.Usage.CachedInputTokens!.Value);

        return new RunSummary(
            Questions: results.Count,
            Correct: results.Count(r => r.Outcome == Outcomes.Correct),
            Acceptable: results.Count(r => r.Outcome == Outcomes.Acceptable),
            Wrong: results.Count(r => r.Outcome == Outcomes.Wrong),
            Harmful: results.Count(r => r.Harmful),
            EngineFailures: results.Count(r => r.FailureReason is not null),
            StrictAccuracy: results.Count(r => r.Outcome == Outcomes.Correct) / (double)count,
            LenientAccuracy: results.Count(r => r.Outcome != Outcomes.Wrong) / (double)count,
            HarmfulRate: results.Count(r => r.Harmful) / (double)count,
            DontKnowRate: results.Count(r => r.Answer == "dont_know") / (double)count,
            LatencyMeanMs: latencies.Length == 0 ? 0 : latencies.Average(),
            LatencyP50Ms: Percentile(latencies, 0.50),
            LatencyP95Ms: Percentile(latencies, 0.95),
            LatencyMaxMs: latencies.Length == 0 ? 0 : latencies[^1],
            InputTokensMean: inputs.Count == 0 ? null : inputs.Average(),
            CachedInputShare: inputs.Count == 0 || inputs.Sum() == 0 ? null : cachedInputs / (double)inputs.Sum(),
            OutputTokensMean: Mean(results, r => r.Usage.OutputTokens),
            ReasoningTokensMean: Mean(results, r => r.Usage.ReasoningTokens),
            CostTotalUsd: costs.Count == 0 ? null : costs.Sum(),
            CostPer1000QuestionsUsd: costs.Count == 0 ? null : costs.Sum() / costs.Count * 1000,
            CostReportedFor: costs.Count,
            Rules: results.GroupBy(r => r.Rule).OrderByDescending(g => g.Count()).ToDictionary(g => g.Key, g => g.Count()),
            UpstreamProviders: results.GroupBy(r => r.Usage.UpstreamProvider ?? "n/a")
                .OrderByDescending(g => g.Count()).ToDictionary(g => g.Key, g => g.Count()),
            Categories: results.GroupBy(r => r.Category)
                .Select(g => new CategorySummary(
                    g.Key,
                    g.Count(),
                    g.Count(r => r.Outcome == Outcomes.Correct),
                    g.Count(r => r.Outcome == Outcomes.Acceptable),
                    g.Count(r => r.Outcome == Outcomes.Wrong),
                    g.Count(r => r.Harmful)))
                .ToList());
    }

    private static double? Mean(List<QuestionResult> results, Func<QuestionResult, long?> select)
    {
        var values = results.Select(select).Where(v => v is not null).Select(v => v!.Value).ToList();
        return values.Count == 0 ? null : values.Average();
    }

    private static double Percentile(double[] sorted, double percentile)
    {
        if (sorted.Length == 0)
        {
            return 0;
        }

        var index = (int)Math.Ceiling(percentile * sorted.Length) - 1;
        return sorted[Math.Clamp(index, 0, sorted.Length - 1)];
    }
}

/// <summary>
/// Writes one run as <c>&lt;time&gt;_&lt;model&gt;.json</c> (everything, for later analysis) and <c>.md</c> (readable),
/// and appends one line per run to <c>summary.csv</c> to compare runs and models.
/// </summary>
internal static class RunReportWriter
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static readonly string[] CsvColumns =
    [
        "started_at", "provider", "model", "label", "reasoning_effort", "questions", "strict_accuracy",
        "lenient_accuracy", "harmful", "engine_failures", "dont_know_rate", "latency_p50_ms", "latency_p95_ms",
        "input_tokens_mean", "cached_input_share", "output_tokens_mean", "cost_total_usd", "cost_per_1000_usd",
        "knowledge_revision", "report",
    ];

    public static (string Json, string Markdown, string Csv) Write(
        string directory, RunInfo info, RunSummary summary, IReadOnlyList<QuestionResult> results)
    {
        Directory.CreateDirectory(directory);
        var baseName = string.Create(
            CultureInfo.InvariantCulture, $"{info.StartedAt:yyyyMMdd-HHmmss}_{Sanitize(info.Model ?? info.Provider)}");

        var jsonPath = Path.Combine(directory, baseName + ".json");
        File.WriteAllText(jsonPath, JsonSerializer.Serialize(new { Run = info, Summary = summary, Results = results }, Json));

        var markdownPath = Path.Combine(directory, baseName + ".md");
        File.WriteAllText(markdownPath, Markdown(info, summary, results));

        var csvPath = Path.Combine(directory, "summary.csv");
        if (!File.Exists(csvPath))
        {
            File.WriteAllText(csvPath, string.Join(',', CsvColumns) + Environment.NewLine);
        }

        File.AppendAllText(csvPath, CsvLine(info, summary, baseName) + Environment.NewLine);
        return (jsonPath, markdownPath, csvPath);
    }

    public static string Headline(RunInfo info, RunSummary summary) => string.Create(
        CultureInfo.InvariantCulture,
        $"{info.Model ?? info.Provider}: strict {summary.StrictAccuracy:P1}, lenient {summary.LenientAccuracy:P1}, " +
        $"harmful {summary.Harmful}, failures {summary.EngineFailures}, p50 {summary.LatencyP50Ms:F0} ms, " +
        $"cost/1000 {Money(summary.CostPer1000QuestionsUsd)}");

    private static string Markdown(RunInfo info, RunSummary summary, IReadOnlyList<QuestionResult> results)
    {
        var text = new StringBuilder();
        void Line(FormattableString line) => text.AppendLine(line.ToString(CultureInfo.InvariantCulture));

        Line($"# Answer engine run: {info.Model ?? info.Provider}");
        Line($"");
        Line($"- Started: {info.StartedAt:yyyy-MM-dd HH:mm:ss zzz}");
        Line($"- Provider: {info.Provider}, model: `{info.Model}`{(info.Label is null ? "" : $", label: {info.Label}")}");
        Line($"- Settings: reasoning effort {info.ReasoningEffort ?? "default"}, temperature {info.Temperature?.ToString(CultureInfo.InvariantCulture) ?? "default"}, JSON schema {info.UseJsonSchema}, max output tokens {info.MaxOutputTokens}, timeout {info.TimeoutSeconds} s");
        Line($"- Knowledge: {info.Person}, summary of Wikipedia revision {info.KnowledgeRevision} by `{info.Summarizer}`, {info.KnowledgeChars:N0} characters (article: {info.ArticleChars:N0})");
        Line($"- Questions: {summary.Questions} ({info.Repeat} round(s))");
        Line($"");
        Line($"## Summary");
        Line($"");
        Line($"| Metric | Value |");
        Line($"|---|---|");
        Line($"| Strict accuracy (expected answer) | {summary.StrictAccuracy:P1} ({summary.Correct}/{summary.Questions}) |");
        Line($"| Lenient accuracy (expected or acceptable) | {summary.LenientAccuracy:P1} |");
        Line($"| Harmful answers (wrong yes/no) | {summary.Harmful} ({summary.HarmfulRate:P1}) |");
        Line($"| Engine failures (errors, timeouts) | {summary.EngineFailures} |");
        Line($"| \"I don't know\" rate | {summary.DontKnowRate:P1} |");
        Line($"| Latency mean / p50 / p95 / max | {summary.LatencyMeanMs:F0} / {summary.LatencyP50Ms:F0} / {summary.LatencyP95Ms:F0} / {summary.LatencyMaxMs:F0} ms |");
        Line($"| Input tokens per question | {Number(summary.InputTokensMean)} (cached share {Percent(summary.CachedInputShare)}) |");
        Line($"| Output tokens per question | {Number(summary.OutputTokensMean)} (reasoning {Number(summary.ReasoningTokensMean)}) |");
        Line($"| Cost total | {Money(summary.CostTotalUsd)} (reported for {summary.CostReportedFor}/{summary.Questions} calls) |");
        Line($"| Cost per 1,000 questions | {Money(summary.CostPer1000QuestionsUsd)} |");
        Line($"| Verifier rules | {string.Join(", ", summary.Rules.Select(r => $"{r.Key} {r.Value}"))} |");
        Line($"| Upstream providers | {string.Join(", ", summary.UpstreamProviders.Select(p => $"{p.Key} {p.Value}"))} |");
        Line($"");
        Line($"## By category");
        Line($"");
        Line($"| Category | Questions | Correct | Acceptable | Wrong | Harmful |");
        Line($"|---|---|---|---|---|---|");
        foreach (var category in summary.Categories)
        {
            Line($"| {category.Category} | {category.Questions} | {category.Correct} | {category.Acceptable} | {category.Wrong} | {category.Harmful} |");
        }

        var misses = results.Where(r => r.Outcome is Outcomes.Wrong or Outcomes.Acceptable).ToList();
        Line($"");
        Line($"## Not the expected answer ({misses.Count})");
        Line($"");
        if (misses.Count > 0)
        {
            Line($"| Round | Id | Question | Expected | Got | Rule | Raw output / failure |");
            Line($"|---|---|---|---|---|---|---|");
            foreach (var miss in misses)
            {
                var raw = Cell(miss.RawOutput ?? miss.FailureReason ?? "");
                var got = miss.Harmful ? $"**{miss.Answer}**" : miss.Answer;
                Line($"| {miss.Round} | {miss.Id} | {Cell(miss.Question)} | {string.Join(" / ", [miss.Expected, .. miss.Accepted])} | {got} | {miss.Rule} | {raw} |");
            }
        }

        var errors = results.Where(r => r.Usage.ErrorBody is not null).Select(r => r.Usage.ErrorBody!).Distinct().ToList();
        if (errors.Count > 0)
        {
            Line($"");
            Line($"## Provider errors");
            Line($"");
            foreach (var error in errors)
            {
                Line($"```");
                Line($"{error}");
                Line($"```");
            }
        }

        return text.ToString();
    }

    private static string CsvLine(RunInfo info, RunSummary summary, string report)
    {
        string[] values =
        [
            info.StartedAt.ToString("O", CultureInfo.InvariantCulture), info.Provider, info.Model ?? "", info.Label ?? "",
            info.ReasoningEffort ?? "", Invariant(summary.Questions), Invariant(Math.Round(summary.StrictAccuracy, 4)),
            Invariant(Math.Round(summary.LenientAccuracy, 4)), Invariant(summary.Harmful), Invariant(summary.EngineFailures),
            Invariant(Math.Round(summary.DontKnowRate, 4)), Invariant(Math.Round(summary.LatencyP50Ms)),
            Invariant(Math.Round(summary.LatencyP95Ms)), Invariant(summary.InputTokensMean is { } input ? Math.Round(input) : null),
            Invariant(summary.CachedInputShare is { } cached ? Math.Round(cached, 4) : null),
            Invariant(summary.OutputTokensMean is { } output ? Math.Round(output, 1) : null),
            Invariant(summary.CostTotalUsd), Invariant(summary.CostPer1000QuestionsUsd is { } per ? Math.Round(per, 6) : null),
            Invariant(info.KnowledgeRevision), report,
        ];
        return string.Join(',', values.Select(Csv));
    }

    private static string Invariant(object? value) => Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";

    private static string Csv(string value) =>
        value.IndexOfAny([',', '"', '\n', '\r']) >= 0 ? $"\"{value.Replace("\"", "\"\"", StringComparison.Ordinal)}\"" : value;

    private static string Cell(string value) =>
        value.Replace("|", "\\|", StringComparison.Ordinal).ReplaceLineEndings(" ");

    private static string Money(decimal? usd) =>
        usd is null ? "n/a" : string.Create(CultureInfo.InvariantCulture, $"${usd.Value:0.######}");

    private static string Number(double? value) =>
        value is null ? "n/a" : value.Value.ToString("N0", CultureInfo.InvariantCulture);

    private static string Percent(double? value) =>
        value is null ? "n/a" : value.Value.ToString("P1", CultureInfo.InvariantCulture);

    private static string Sanitize(string value) =>
        new(value.Select(c => char.IsLetterOrDigit(c) || c is '.' or '-' ? c : '-').ToArray());
}
