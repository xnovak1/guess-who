using GuessWho.Catalog.Contracts;
using GuessWho.Game.Application;
using GuessWho.Game.Contracts;
using GuessWho.Game.Domain;
using GuessWho.SharedKernel;
using GuessWho.Statistics.Contracts;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;

namespace GuessWho.Game.UnitTests.Application;

public class GameServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = DateOnly.FromDateTime(Now.UtcDateTime);
    private static readonly Guid Player = Guid.NewGuid();
    private static readonly Guid PersonId = Guid.NewGuid();
    private const string Knowledge = "# Marie Curie\n\nPhysicist and chemist.\n";

    private readonly FakeTimeProvider _time = new(Now);
    private readonly InMemoryGameSessionRepository _sessions = new();
    private readonly ICatalogApi _catalog = Substitute.For<ICatalogApi>();
    private readonly IAnswerEngine _engine = Substitute.For<IAnswerEngine>();
    private readonly IStatisticsApi _statistics = Substitute.For<IStatisticsApi>();

    public GameServiceTests()
    {
        _catalog.GetPuzzleAsync(Arg.Any<DateOnly>(), Arg.Any<CancellationToken>())
            .Returns(call => new PuzzleDto(call.Arg<DateOnly>(), PersonId, "Marie Curie", ["Madame Curie"]));
        _catalog.GetPersonKnowledgeAsync(PersonId, Arg.Any<CancellationToken>()).Returns(Knowledge);
        _catalog.GetAllPersonNamesAsync(Arg.Any<CancellationToken>())
            .Returns(["Marie Curie", "Madame Curie", "Albert Einstein"]);
        EngineReturns("""{"answer":"yes"}""");
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private GameService Service => new(
        _sessions,
        _sessions,
        _catalog,
        _engine,
        new SystemClock(_time),
        new StatisticsReporter(_statistics, NullLogger<StatisticsReporter>.Instance),
        NullLogger<GameService>.Instance);

    private void EngineReturns(string? raw) =>
        _engine.AnswerAsync(Arg.Any<AnswerRequest>(), Arg.Any<CancellationToken>())
            .Returns(raw is null ? EngineAnswer.Failed("timeout") : EngineAnswer.Success(raw));

    [Fact]
    public async Task GetToday_WithoutQuestions_IsNotStarted()
    {
        var state = (await Service.GetTodayAsync(Player, Ct)).Value;

        state.ShouldBe(new GameState(Today, GameProgress.NotStarted, [], GameSession.MaxQuestions, null));
        _sessions.Items.ShouldBeEmpty();
    }

    [Fact]
    public async Task GetToday_WithoutPuzzle_Fails()
    {
        _catalog.GetPuzzleAsync(Arg.Any<DateOnly>(), Arg.Any<CancellationToken>()).Returns((PuzzleDto?)null);

        (await Service.GetTodayAsync(Player, Ct)).Error.ShouldBe(GameErrors.NoPuzzleToday);
    }

    [Fact]
    public async Task Ask_StartsTodaysSession_AndStoresTheVerifiedEngineAnswer()
    {
        var result = await Service.AskAsync(Player, "  Is she a scientist? ", Ct);

        result.Value.Question.ShouldBe(new QuestionView(1, "Is she a scientist?", Answer.Yes, Now));
        result.Value.State.Progress.ShouldBe(GameProgress.InProgress);
        result.Value.State.QuestionsLeft.ShouldBe(GameSession.MaxQuestions - 1);

        var session = _sessions.Items.ShouldHaveSingleItem();
        (session.PlayerId, session.PuzzleDate, session.PersonId).ShouldBe((Player, Today, PersonId));
        _sessions.SaveCount.ShouldBe(1);
        await _engine.Received(1).AnswerAsync(
            new AnswerRequest("Is she a scientist?", "Marie Curie", Knowledge), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Ask_ListsQuestionsNewestFirst()
    {
        await Service.AskAsync(Player, "First?", Ct);
        EngineReturns("no");

        var state = (await Service.AskAsync(Player, "Second?", Ct)).Value.State;

        state.Questions.Select(q => (q.Number, q.Answer)).ShouldBe([(2, Answer.No), (1, Answer.Yes)]);
    }

    [Fact]
    public async Task Ask_CorrectName_SolvesWithoutAskingTheEngine()
    {
        var result = await Service.AskAsync(Player, "Is it Madame Curie?", Ct);

        result.Value.Question.Answer.ShouldBe(Answer.Correct);
        result.Value.State.Progress.ShouldBe(GameProgress.Solved);
        result.Value.State.RevealedName.ShouldBe("Marie Curie");
        await _engine.DidNotReceive().AnswerAsync(Arg.Any<AnswerRequest>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Ask_AfterSolving_IsRejectedWithoutWork()
    {
        await Service.AskAsync(Player, "Marie Curie", Ct);

        (await Service.AskAsync(Player, "Is she alive?", Ct)).Error.ShouldBe(GameErrors.AlreadySolved);
        await _engine.DidNotReceive().AnswerAsync(Arg.Any<AnswerRequest>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Ask_EmptyQuestion_IsRejectedBeforeStartingASession()
    {
        (await Service.AskAsync(Player, "   ", Ct)).Error.ShouldBe(GameErrors.QuestionEmpty);
        _sessions.Items.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Yes, she won two Nobel prizes.", Answer.DontKnow)]
    [InlineData(null, Answer.DontKnow)]
    [InlineData("""{"answer":"yes","note":"Curie"}""", Answer.DontKnow)]
    public async Task Ask_StoresWhatTheVerifierDecides(string? raw, Answer expected)
    {
        EngineReturns(raw);

        (await Service.AskAsync(Player, "Did she win a Nobel prize?", Ct)).Value.Question.Answer.ShouldBe(expected);
    }

    [Fact]
    public async Task Ask_GuessOfAnotherPerson_IsNo()
    {
        EngineReturns("yes");

        (await Service.AskAsync(Player, "Is it Albert Einstein?", Ct)).Value.Question.Answer.ShouldBe(Answer.No);
    }

    [Fact]
    public async Task Ask_WhenKnowledgeIsMissing_AnswersDontKnowWithoutTheEngine()
    {
        _catalog.GetPersonKnowledgeAsync(PersonId, Arg.Any<CancellationToken>()).Returns((string?)null);

        (await Service.AskAsync(Player, "Is she alive?", Ct)).Value.Question.Answer.ShouldBe(Answer.DontKnow);
        await _engine.DidNotReceive().AnswerAsync(Arg.Any<AnswerRequest>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Ask_WhenAConcurrentRequestWins_AsksToRetry()
    {
        _sessions.FailNextSave = true;

        (await Service.AskAsync(Player, "Is she alive?", Ct)).Error.ShouldBe(GameErrors.ConcurrentRequest);
    }

    [Fact]
    public async Task Ask_ReportsTheDayToStatistics()
    {
        await Service.AskAsync(Player, "Is she alive?", Ct);
        await Service.AskAsync(Player, "Is it Marie Curie?", Ct);

        await _statistics.Received(1).RecordResultAsync(new PlayerResultDto(Player, Today, false, 1), Arg.Any<CancellationToken>());
        await _statistics.Received(1).RecordResultAsync(new PlayerResultDto(Player, Today, true, 2), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Ask_StillSucceeds_WhenStatisticsFail()
    {
        _statistics.RecordResultAsync(Arg.Any<PlayerResultDto>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException(new InvalidOperationException("db down")));

        var outcome = await Service.AskAsync(Player, "Is she alive?", Ct);

        outcome.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task Ask_ConflictingSave_IsNotReported()
    {
        _sessions.FailNextSave = true;

        await Service.AskAsync(Player, "Is she alive?", Ct);

        await _statistics.DidNotReceiveWithAnyArgs().RecordResultAsync(default!, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task NewUtcDay_StartsANewSession()
    {
        await Service.AskAsync(Player, "Marie Curie", Ct);
        _time.SetUtcNow(new DateTimeOffset(2026, 10, 2, 0, 1, 0, TimeSpan.Zero));

        var state = (await Service.GetTodayAsync(Player, Ct)).Value;

        state.Date.ShouldBe(Today.AddDays(1));
        state.Progress.ShouldBe(GameProgress.NotStarted);
    }

    [Fact]
    public async Task PlayersHaveSeparateSessions()
    {
        await Service.AskAsync(Player, "Marie Curie", Ct);

        (await Service.GetTodayAsync(Guid.NewGuid(), Ct)).Value.Progress.ShouldBe(GameProgress.NotStarted);
    }

    [Fact]
    public async Task OpenSolvedImage_BeforeSolving_IsRefused()
    {
        await Service.AskAsync(Player, "Is she alive?", Ct);

        (await Service.OpenSolvedImageAsync(Player, Ct)).Error.ShouldBe(GameErrors.NotSolved);
        await _catalog.DidNotReceive().OpenPersonImageAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task OpenSolvedImage_AfterSolving_StreamsThePersonPhoto()
    {
        await using var photo = new PersonImageContent(new MemoryStream([1]), "image/jpeg");
        _catalog.OpenPersonImageAsync(PersonId, Arg.Any<CancellationToken>()).Returns(photo);
        await Service.AskAsync(Player, "Marie Curie", Ct);

        (await Service.OpenSolvedImageAsync(Player, Ct)).Value.ShouldBeSameAs(photo);
    }

    [Fact]
    public async Task OpenSolvedImage_WithoutPhoto_IsNotFound()
    {
        await Service.AskAsync(Player, "Marie Curie", Ct);

        (await Service.OpenSolvedImageAsync(Player, Ct)).Error.ShouldBe(GameErrors.ImageMissing);
    }
}

internal sealed class InMemoryGameSessionRepository : IGameSessionRepository, IGameUnitOfWork
{
    public List<GameSession> Items { get; } = [];

    public int SaveCount { get; private set; }

    public bool FailNextSave { get; set; }

    public Task<GameSession?> GetAsync(Guid playerId, DateOnly date, CancellationToken cancellationToken) =>
        Task.FromResult(Items.SingleOrDefault(s => s.PlayerId == playerId && s.PuzzleDate == date));

    public Task<IReadOnlyList<GameSession>> ListByPlayerAsync(Guid playerId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<GameSession>>(Items.Where(s => s.PlayerId == playerId).ToList());

    public void Add(GameSession session) => Items.Add(session);

    public void Remove(GameSession session) => Items.Remove(session);

    public Task<IReadOnlyList<GameResultDto>> ExportResultsAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<GameResultDto>>(Items
            .Select(s => new GameResultDto(s.PlayerId, s.PuzzleDate, s.Status == GameStatus.Solved, s.Questions.Count))
            .ToList());

    public Task<IReadOnlyList<DailyGameSummaryDto>> GetDailySummariesAsync(
        DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<DailyGameSummaryDto>>(Items
            .Where(s => s.PuzzleDate >= from && s.PuzzleDate <= to && s.Questions.Count > 0)
            .GroupBy(s => s.PuzzleDate)
            .OrderBy(g => g.Key)
            .Select(g =>
            {
                var solved = g.Where(s => s.Status == GameStatus.Solved).ToList();
                return new DailyGameSummaryDto(
                    g.Key, g.Count(), solved.Count, solved.Count == 0 ? null : Math.Round(solved.Average(s => s.Questions.Count), 1));
            })
            .ToList());

    public Task<bool> TrySaveChangesAsync(CancellationToken cancellationToken)
    {
        if (FailNextSave)
        {
            FailNextSave = false;
            return Task.FromResult(false);
        }

        SaveCount++;
        return Task.FromResult(true);
    }
}
