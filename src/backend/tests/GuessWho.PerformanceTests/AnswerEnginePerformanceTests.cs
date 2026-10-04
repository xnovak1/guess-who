using System.Diagnostics;
using GuessWho.Catalog.Infrastructure.Summaries;
using GuessWho.Game.Application;
using GuessWho.Game.Domain;
using GuessWho.Game.Infrastructure.AnswerEngines;

namespace GuessWho.PerformanceTests;

/// <summary>
/// Evaluates one answer engine configuration on the knowledge summary of Marie Curie's Wikipedia article (what
/// the game sends, never the full article): accuracy against
/// expected answers, latency, tokens and cost. It runs every question through the same engine and verifier as
/// the game and writes the results to <c>perf-results/</c>. It calls a paid API, so it only runs when
/// <c>Performance__Enabled=true</c>; see this project's README.md.
/// </summary>
public sealed class AnswerEnginePerformanceTests
{
    private const string QuestionFile = "marie-curie.questions.json";

    [Fact]
    public async Task EvaluateAnswerEngine()
    {
        var (run, options, summarizer) = PerformanceSettings.Load();
        if (!run.Enabled)
        {
            Assert.Skip("Set Performance__Enabled=true and the AnswerEngine__* settings to evaluate a model (costs money).");
        }

        // The fake summarizer only passes the start of the article on; a real model would be judged on the wrong text.
        Assert.True(
            summarizer.Provider != KnowledgeSummarizerProvider.Fake || options.Provider == AnswerEngineProvider.Fake,
            "Set the Catalog__Summarizer__* settings: real answer engines are evaluated on a real knowledge summary.");

        var cancellationToken = TestContext.Current.CancellationToken;
        var output = TestContext.Current.TestOutputHelper;
        var set = QuestionSet.Load(QuestionFile);
        var knowledge = await KnowledgeSource.GetAsync(set.Person, summarizer, cancellationToken);
        var catalogNames = CatalogNames.Load();

        var info = new RunInfo(
            DateTimeOffset.Now, options.Provider.ToString(), options.Model, options.Endpoint,
            options.ReasoningEffort?.ToString(), options.Temperature, options.UseJsonSchema, options.MaxOutputTokens,
            options.TimeoutSeconds, run.Label, Math.Max(run.Repeat, 1), set.Person.DisplayName, knowledge.RevisionId,
            knowledge.Text.Length, knowledge.Summarizer, knowledge.ArticleChars);
        output?.WriteLine(
            $"Knowledge: {knowledge.Path} ({knowledge.Text.Length:N0} chars, article {knowledge.ArticleChars:N0} chars)");

        using var engine = new EngineUnderTest(options);
        var results = new List<QuestionResult>();
        for (var round = 1; round <= info.Repeat; round++)
        {
            foreach (var question in set.Questions)
            {
                var result = await AskAsync(engine, set.Person, knowledge.Text, catalogNames, question, round, cancellationToken);
                results.Add(result);
                output?.WriteLine(
                    $"[{round}] {question.Id} {result.Outcome,-10} {result.Answer,-9} {result.LatencyMs,7:F0} ms  {question.Question}");
            }
        }

        var summary = RunSummary.From(results);
        var directory = run.OutputDirectory ?? Path.Combine(Paths.RepositoryRoot, "perf-results");
        var files = RunReportWriter.Write(directory, info, summary, results);
        output?.WriteLine(RunReportWriter.Headline(info, summary));
        output?.WriteLine($"Report: {files.Markdown}");
        output?.WriteLine($"Details: {files.Json}");
        output?.WriteLine($"All runs: {files.Csv}");

        // Accuracy is for the report; only a run where nothing worked (bad key, model id, endpoint) fails.
        Assert.True(
            summary.EngineFailures < summary.Questions,
            $"Every call failed; see {files.Markdown} for the provider's error.");
    }

    private static async Task<QuestionResult> AskAsync(
        EngineUnderTest engine,
        QuestionSetPerson person,
        string knowledge,
        IReadOnlyCollection<string> catalogNames,
        EvaluationQuestion question,
        int round,
        CancellationToken cancellationToken)
    {
        string[] accepted = [.. question.Accepted ?? []];

        // The game answers a guess of the person itself, without the engine (see GameService).
        if (NameGuessMatcher.IsGuessOf(question.Question, person.Names))
        {
            return new QuestionResult(
                round, question.Id, question.Category, question.Question, question.Expected, accepted, "correct",
                "name_guess", Outcomes.Skipped, false, 0, null, null, new CallUsage(null, null, null, null, null, null, null, null));
        }

        engine.Reset();
        var stopwatch = Stopwatch.StartNew();
        var answer = await engine.Engine.AnswerAsync(
            new AnswerRequest(question.Question, person.DisplayName, knowledge), cancellationToken);
        stopwatch.Stop();

        var verdict = AnswerVerifier.Verify(new AnswerCandidate(question.Question, answer.RawOutput), person.Names, catalogNames);
        var given = Label(verdict.Answer);
        var outcome = given == question.Expected ? Outcomes.Correct
            : question.Accepts(given) ? Outcomes.Acceptable
            : Outcomes.Wrong;

        return new QuestionResult(
            round, question.Id, question.Category, question.Question, question.Expected, accepted, given, verdict.Rule,
            outcome, Harmful: outcome == Outcomes.Wrong && verdict.Answer is Answer.Yes or Answer.No,
            stopwatch.Elapsed.TotalMilliseconds, answer.RawOutput, answer.FailureReason, engine.LastUsage());
    }

    private static string Label(Answer answer) => answer switch
    {
        Answer.Yes => "yes",
        Answer.No => "no",
        Answer.DontKnow => "dont_know",
        _ => "correct",
    };
}
