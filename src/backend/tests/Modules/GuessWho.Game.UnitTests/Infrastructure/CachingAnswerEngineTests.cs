using System.Collections.Concurrent;
using GuessWho.Game.Application;
using GuessWho.Game.Infrastructure;
using GuessWho.Game.Infrastructure.AnswerEngines;
using GuessWho.SharedKernel;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace GuessWho.Game.UnitTests.Infrastructure;

public class CachingAnswerEngineTests
{
    private const string Knowledge = """{"full_name":"Marie Curie","occupations":["physicist"]}""";

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 10, 1, 12, 0, 0, TimeSpan.Zero));
    private readonly CountingEngine _inner = new();
    private readonly CachingAnswerEngine _engine;

    public CachingAnswerEngineTests()
    {
        var services = new ServiceCollection();
        services.AddHybridCache();
        _engine = new CachingAnswerEngine(
            _inner, services.BuildServiceProvider().GetRequiredService<HybridCache>(), new SystemClock(_time));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static AnswerRequest Request(string question, string name = "Marie Curie", string knowledge = Knowledge) =>
        new(question, name, knowledge);

    [Fact]
    public async Task TheSameQuestion_IsAnsweredByTheEngineOncePerDay()
    {
        string[] askedAs = ["Are they a woman?", "are they a woman", "  ARE they   a WOMAN?? ", "Are they a woman."];

        foreach (var question in askedAs)
        {
            (await _engine.AnswerAsync(Request(question), Ct)).ShouldBe(EngineAnswer.Success("answer 1"));
        }

        _inner.Questions.ShouldBe(["Are they a woman?"]);
    }

    [Fact]
    public async Task DifferentQuestions_AreAnsweredSeparately()
    {
        await _engine.AnswerAsync(Request("Are they a woman?"), Ct);
        await _engine.AnswerAsync(Request("Are they alive?"), Ct);

        _inner.Questions.Count.ShouldBe(2);
    }

    [Fact]
    public async Task ANewKnowledgeSummary_GetsFreshAnswers()
    {
        await _engine.AnswerAsync(Request("Are they a woman?"), Ct);

        var answer = await _engine.AnswerAsync(Request("Are they a woman?", knowledge: """{"full_name":"Marie Curie"}"""), Ct);

        answer.ShouldBe(EngineAnswer.Success("answer 2"));
    }

    [Fact]
    public async Task AnotherPerson_GetsFreshAnswers()
    {
        await _engine.AnswerAsync(Request("Are they a woman?"), Ct);

        var answer = await _engine.AnswerAsync(Request("Are they a woman?", name: "Ada Lovelace"), Ct);

        answer.ShouldBe(EngineAnswer.Success("answer 2"));
    }

    [Fact]
    public async Task TheNextDay_GetsFreshAnswers()
    {
        await _engine.AnswerAsync(Request("Are they alive?"), Ct);

        _time.Advance(TimeSpan.FromDays(1));

        (await _engine.AnswerAsync(Request("Are they alive?"), Ct)).ShouldBe(EngineAnswer.Success("answer 2"));
    }

    [Fact]
    public async Task AFailedAnswer_IsNotKept()
    {
        _inner.FailNext = true;
        (await _engine.AnswerAsync(Request("Are they a woman?"), Ct)).RawOutput.ShouldBeNull();

        (await _engine.AnswerAsync(Request("Are they a woman?"), Ct)).ShouldBe(EngineAnswer.Success("answer 2"));
        (await _engine.AnswerAsync(Request("Are they a woman?"), Ct)).ShouldBe(EngineAnswer.Success("answer 2"));
        _inner.Questions.Count.ShouldBe(2);
    }

    [Fact]
    public async Task PlayersAskingAtTheSameMoment_ShareOneEngineCall()
    {
        _inner.Gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var asks = Enumerable.Range(0, 20)
            .Select(_ => Task.Run(() => _engine.AnswerAsync(Request("Are they a woman?"), Ct), Ct))
            .ToList();
        while (_inner.Questions.IsEmpty)
        {
            await Task.Delay(10, Ct);
        }

        _inner.Gate.SetResult();

        (await Task.WhenAll(asks)).ShouldAllBe(answer => answer == EngineAnswer.Success("answer 1"));
        _inner.Questions.Count.ShouldBe(1);
    }

    [Theory]
    [InlineData("Is it Marie Curie?", "IS IT MARIE CURIE")]
    [InlineData("  Born   before 1950 ?! ", "BORN BEFORE 1950")]
    [InlineData("Did she win a Nobel Prize in 1903?", "DID SHE WIN A NOBEL PRIZE IN 1903")]
    public void NormalizeQuestion_IgnoresCaseSpacingAndClosingPunctuation(string question, string expected)
    {
        CachingAnswerEngine.NormalizeQuestion(question).ShouldBe(expected);
    }

    [Fact]
    public void GameModule_PutsTheCacheInFrontOfTheConfiguredEngine()
    {
        var configuration = new ConfigurationBuilder().Build();
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddSingleton<IClock>(new SystemClock(_time));
        services.AddLogging();
        services.AddGameModule(configuration);

        services.BuildServiceProvider().GetRequiredService<IAnswerEngine>().ShouldBeOfType<CachingAnswerEngine>();
    }

    /// <summary>Numbers its answers, so a test can tell a cached answer from a new call.</summary>
    private sealed class CountingEngine : IAnswerEngine
    {
        public ConcurrentQueue<string> Questions { get; } = new();

        public bool FailNext { get; set; }

        /// <summary>When set, calls wait for it, to hold a call in flight.</summary>
        public TaskCompletionSource? Gate { get; set; }

        public async Task<EngineAnswer> AnswerAsync(AnswerRequest request, CancellationToken cancellationToken)
        {
            Questions.Enqueue(request.Question);
            if (Gate is { } gate)
            {
                await gate.Task.WaitAsync(cancellationToken);
            }

            if (FailNext)
            {
                FailNext = false;
                return EngineAnswer.Failed("timeout");
            }

            return EngineAnswer.Success($"answer {Questions.Count}");
        }
    }
}
