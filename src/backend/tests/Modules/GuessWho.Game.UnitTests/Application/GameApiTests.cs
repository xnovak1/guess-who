using GuessWho.Game.Application;
using GuessWho.Game.Contracts;
using GuessWho.Game.Domain;
using GuessWho.Statistics.Contracts;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace GuessWho.Game.UnitTests.Application;

public class GameApiTests
{
    private static readonly DateOnly Today = new(2026, 10, 1);
    private static readonly DateOnly Yesterday = Today.AddDays(-1);
    private static readonly DateTimeOffset Now = new(2026, 10, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly Guid Person = Guid.NewGuid();

    private readonly Guid _anonymous = Guid.NewGuid();
    private readonly Guid _user = Guid.NewGuid();
    private readonly InMemoryGameSessionRepository _sessions = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly IStatisticsApi _statistics = Substitute.For<IStatisticsApi>();

    private GameApi Api => new(
        _sessions,
        _sessions,
        new StatisticsReporter(_statistics, NullLogger<StatisticsReporter>.Instance),
        NullLogger<GameApi>.Instance);

    private GameSession Play(Guid player, DateOnly date, int questions, bool solve = false)
    {
        var session = GameSession.Start(player, date, Person);
        for (var i = 0; i < questions; i++)
        {
            session.Ask($"Question {i}?", Answer.No, Now);
        }

        if (solve)
        {
            session.Ask("Is it Marie Curie?", Answer.Correct, Now);
        }

        _sessions.Add(session);
        return session;
    }

    [Fact]
    public async Task MovesAnonymousGamesToTheUser()
    {
        var today = Play(_anonymous, Today, 3);
        var yesterday = Play(_anonymous, Yesterday, 1, solve: true);

        var moved = await Api.MergePlayerAsync(_anonymous, _user, Ct);

        moved.ShouldBe(2);
        today.PlayerId.ShouldBe(_user);
        yesterday.PlayerId.ShouldBe(_user);
        _sessions.SaveCount.ShouldBe(1);
        await _statistics.Received(1).MergePlayerAsync(
            _anonymous,
            _user,
            Arg.Is<IReadOnlyList<PlayerResultDto>>(r => r.SequenceEqual(new[]
            {
                new PlayerResultDto(_user, Today, false, 3),
                new PlayerResultDto(_user, Yesterday, true, 2),
            })),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Export_ListsEveryGame()
    {
        Play(_anonymous, Today, 2);
        Play(_user, Yesterday, 0, solve: true);

        var results = await Api.ExportResultsAsync(Ct);

        results.ShouldBe([
            new GameResultDto(_anonymous, Today, false, 2),
            new GameResultDto(_user, Yesterday, true, 1),
        ], ignoreOrder: true);
    }

    [Fact]
    public async Task SameDay_KeepsTheSolvedGame()
    {
        var anonymous = Play(_anonymous, Today, 2, solve: true);
        var users = Play(_user, Today, 10);

        (await Api.MergePlayerAsync(_anonymous, _user, Ct)).ShouldBe(1);

        _sessions.Items.ShouldBe([anonymous]);
        anonymous.PlayerId.ShouldBe(_user);
        users.PlayerId.ShouldBe(_user);
    }

    [Fact]
    public async Task SameDay_KeepsTheGameWithMoreQuestions()
    {
        Play(_anonymous, Today, 2);
        var users = Play(_user, Today, 5);

        (await Api.MergePlayerAsync(_anonymous, _user, Ct)).ShouldBe(0);

        _sessions.Items.ShouldBe([users]);
    }

    [Fact]
    public async Task SameDay_TieKeepsTheUsersGame()
    {
        Play(_anonymous, Today, 1, solve: true);
        var users = Play(_user, Today, 4, solve: true);

        await Api.MergePlayerAsync(_anonymous, _user, Ct);

        _sessions.Items.ShouldBe([users]);
    }

    [Fact]
    public async Task NothingToMerge_DoesNotSave()
    {
        Play(_user, Today, 1);

        (await Api.MergePlayerAsync(_anonymous, _user, Ct)).ShouldBe(0);
        (await Api.MergePlayerAsync(_user, _user, Ct)).ShouldBe(0);

        _sessions.SaveCount.ShouldBe(0);
    }

    [Fact]
    public async Task ConflictingSave_ReportsNothingMoved()
    {
        Play(_anonymous, Today, 1);
        _sessions.FailNextSave = true;

        (await Api.MergePlayerAsync(_anonymous, _user, Ct)).ShouldBe(0);
        await _statistics.DidNotReceiveWithAnyArgs().MergePlayerAsync(default, default, default!, Arg.Any<CancellationToken>());
    }
}
