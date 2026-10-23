using GuessWho.Billing.Contracts;
using GuessWho.Identity.Contracts;
using GuessWho.SharedKernel;
using GuessWho.Statistics.Application;
using GuessWho.Statistics.Domain;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;

namespace GuessWho.Statistics.UnitTests.Application;

public class StatisticsServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 14, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = DateOnly.FromDateTime(Now.UtcDateTime);

    private readonly IPlayerResultStore _store = Substitute.For<IPlayerResultStore>();
    private readonly IUserDirectory _users = Substitute.For<IUserDirectory>();
    private readonly ISupporterDirectory _supporters = Substitute.For<ISupporterDirectory>();
    private readonly Dictionary<Guid, string> _usernames = [];
    private readonly HashSet<Guid> _supporterIds = [];

    public StatisticsServiceTests()
    {
        _users.GetUsernamesAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(call => (IReadOnlyDictionary<Guid, string>)call.Arg<IReadOnlyCollection<Guid>>()
                .Where(_usernames.ContainsKey)
                .ToDictionary(id => id, id => _usernames[id]));
        _supporters.GetSupportersAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(call => (IReadOnlySet<Guid>)call.Arg<IReadOnlyCollection<Guid>>().Where(_supporterIds.Contains).ToHashSet());
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private StatisticsService Service => new(_store, _users, _supporters, new SystemClock(new FakeTimeProvider(Now)));

    private Guid Registered(string username)
    {
        var id = Guid.NewGuid();
        _usernames[id] = username;
        return id;
    }

    private void SolvedToday(params (Guid Player, int Questions)[] results) =>
        _store.GetSolvedAsync(Today, Today, Arg.Any<CancellationToken>())
            .Returns(results.Select(r => new PlayerDailyResult(r.Player, Today, true, r.Questions)).ToList());

    [Fact]
    public async Task PlayerStats_SummarizeTheStoredDays()
    {
        var me = Guid.NewGuid();
        _store.GetByPlayerAsync(me, Arg.Any<CancellationToken>())
            .Returns([new PlayerDailyResult(me, Today, true, 4), new PlayerDailyResult(me, Today.AddDays(-1), true, 6)]);

        var stats = await Service.GetPlayerStatsAsync(me, Ct);

        stats.Played.ShouldBe(2);
        stats.CurrentStreak.ShouldBe(2);
        stats.AverageQuestions.ShouldBe(5);
    }

    [Fact]
    public async Task Compare_RanksRegisteredPlayers_AndComparesWithEveryone()
    {
        var me = Registered("me");
        var quick = Registered("quickwit");
        var slow = Registered("slowpoke");
        var anonymous = Guid.NewGuid();
        SolvedToday((me, 5), (quick, 3), (slow, 9), (anonymous, 2));

        var comparison = await Service.CompareAsync(me, ComparisonPeriod.Today, Ct);

        comparison.PlayerCount.ShouldBe(4);
        comparison.FasterThan.ShouldBe(33); // only the slow one of three others needed more
        comparison.Leaderboard.Select(e => (e.Rank, e.Username, e.Score, e.IsYou)).ShouldBe(
        [
            (1, "quickwit", 3.0, false),
            (2, "me", 5.0, true),
            (3, "slowpoke", 9.0, false),
        ]);
        comparison.You!.Rank.ShouldBe(2);
    }

    [Fact]
    public async Task Compare_KeepsYourRowWhenOutsideTheTopTen()
    {
        var me = Registered("me");
        var others = Enumerable.Range(1, 12).Select(i => (Registered($"p{i}"), i)).ToArray();
        SolvedToday([.. others, (me, 50)]);

        var comparison = await Service.CompareAsync(me, ComparisonPeriod.Today, Ct);

        comparison.Leaderboard.Count.ShouldBe(StatisticsService.LeaderboardSize);
        comparison.Leaderboard.ShouldNotContain(e => e.IsYou);
        comparison.You.ShouldBe(new LeaderboardEntry(13, "me", 50, 1, true, false));
        comparison.FasterThan.ShouldBe(0);
    }

    [Fact]
    public async Task Compare_MarksSupporters()
    {
        var me = Registered("me");
        var donor = Registered("donor");
        _supporterIds.Add(donor);
        SolvedToday((me, 5), (donor, 3));

        var comparison = await Service.CompareAsync(me, ComparisonPeriod.Today, Ct);

        comparison.Leaderboard.Select(e => (e.Username, e.IsSupporter)).ShouldBe([("donor", true), ("me", false)]);
        comparison.You!.IsSupporter.ShouldBeFalse();
    }

    [Fact]
    public async Task Compare_WithoutASolve_HasNoPercentile()
    {
        var me = Registered("me");
        SolvedToday((Registered("other"), 4));

        var comparison = await Service.CompareAsync(me, ComparisonPeriod.Today, Ct);

        comparison.FasterThan.ShouldBeNull();
        comparison.You.ShouldBeNull();
        comparison.Leaderboard.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Compare_AllTime_ReadsEveryDay()
    {
        var me = Registered("me");
        _store.GetSolvedAsync(null, Today, Arg.Any<CancellationToken>())
            .Returns([new PlayerDailyResult(me, Today.AddDays(-100), true, 4), new PlayerDailyResult(me, Today, true, 7)]);

        var comparison = await Service.CompareAsync(me, ComparisonPeriod.All, Ct);

        comparison.You!.Score.ShouldBe(5.5);
        comparison.You.SolvedDays.ShouldBe(2);
    }
}
