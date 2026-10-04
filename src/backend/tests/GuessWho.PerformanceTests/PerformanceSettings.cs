using GuessWho.Catalog.Infrastructure.Summaries;
using GuessWho.Game.Infrastructure.AnswerEngines;
using Microsoft.Extensions.Configuration;

namespace GuessWho.PerformanceTests;

/// <summary>
/// Settings of one evaluation run. Read from <c>perfsettings.local.json</c> next to this project (git-ignored)
/// and then from environment variables, which win: <c>AnswerEngine__*</c> and <c>Catalog__Summarizer__*</c> as in
/// the app, plus <c>Performance__*</c> for the run itself.
/// </summary>
internal sealed class PerformanceSettings
{
    public const string SectionName = "Performance";

    /// <summary>Opt-in switch, so a normal test run never spends money.</summary>
    public bool Enabled { get; set; }

    /// <summary>How many times every question is asked in this run.</summary>
    public int Repeat { get; set; } = 1;

    /// <summary>Free-text label stored with the results, e.g. "reasoning low".</summary>
    public string? Label { get; set; }

    /// <summary>Where results go; defaults to <c>perf-results</c> at the repository root.</summary>
    public string? OutputDirectory { get; set; }

    public static (PerformanceSettings Run, AnswerEngineOptions Engine, KnowledgeSummarizerOptions Summarizer) Load()
    {
        var configuration = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(Paths.ProjectDirectory, "perfsettings.local.json"), optional: true)
            .AddEnvironmentVariables()
            .Build();

        var run = configuration.GetSection(SectionName).Get<PerformanceSettings>() ?? new PerformanceSettings();
        var engine = configuration.GetSection(AnswerEngineOptions.SectionName).Get<AnswerEngineOptions>()
                     ?? new AnswerEngineOptions();
        var summarizer = configuration.GetSection(KnowledgeSummarizerOptions.SectionName).Get<KnowledgeSummarizerOptions>()
                         ?? new KnowledgeSummarizerOptions();
        return (run, engine, summarizer);
    }
}

internal static class Paths
{
    public static string RepositoryRoot { get; } = FindRepositoryRoot();

    public static string ProjectDirectory { get; } =
        Path.Combine(RepositoryRoot, "src", "backend", "tests", "GuessWho.PerformanceTests");

    public static string DataDirectory { get; } = Path.Combine(ProjectDirectory, "Data");

    private static string FindRepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "GuessWho.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("Run the performance test from the repository (GuessWho.slnx not found).");
    }
}
