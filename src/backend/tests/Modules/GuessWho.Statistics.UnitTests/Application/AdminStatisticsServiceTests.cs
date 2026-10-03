using GuessWho.Catalog.Contracts;
using GuessWho.Identity.Contracts;
using GuessWho.SharedKernel;
using GuessWho.SharedKernel.Paging;
using GuessWho.Statistics.Application;
using GuessWho.Statistics.Domain;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;

namespace GuessWho.Statistics.UnitTests.Application;

public class AdminStatisticsServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 14, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = DateOnly.FromDateTime(Now.UtcDateTime);

    private readonly IPlayerResultStore _store = Substitute.For<IPlayerResultStore>();
    private readonly IUserDirectory _users = Substitute.For<IUserDirectory>();
    private readonly ICatalogApi _catalog = Substitute.For<ICatalogApi>();
    private readonly Dictionary<Guid, string> _usernames = [];
    private readonly List<PlayerDailyResult> _results = [];

    public AdminStatisticsServiceTests()
    {
        _users.GetUsernamesAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(call => (IReadOnlyDictionary<Guid, string>)call.Arg<IReadOnlyCollection<Guid>>()
                .Where(_usernames.ContainsKey)
                .ToDictionary(id => id, id => _usernames[id]));
        _users.GetCountsAsync(Now.AddDays(-7), Arg.Any<CancellationToken>()).Returns(new UserCounts(12, 3));
        _store.GetRangeAsync(Arg.Any<DateOnly>(), Arg.Any<DateOnly>(), Arg.Any<CancellationToken>())
            .Returns(call => (IReadOnlyList<PlayerDailyResult>)_results
                .Where(r => r.Date >= call.ArgAt<DateOnly>(0) && r.Date <= call.ArgAt<DateOnly>(1))
                .ToList());
        _store.GetTotalsAsync(Arg.Any<CancellationToken>()).Returns(new ResultTotals(40, 90, 60));
        _catalog.GetSummaryAsync(Today, Arg.Any<CancellationToken>()).Returns(new CatalogSummaryDto(30, 28, 5));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private AdminStatisticsService Service =>
        new(_store, _users, _catalog, new SystemClock(new FakeTimeProvider(Now)));

    private Guid Played(DateOnly date, bool solved, int questions, string? username = null)
    {
        var id = Guid.NewGuid();
        if (username is not null)
        {
            _usernames[id] = username;
        }

        _results.Add(new PlayerDailyResult(id, date, solved, questions));
        return id;
    }

    [Fact]
    public async Task Overview_SplitsTodaysPlayers_IntoRegisteredAndAnonymous()
    {
        Played(Today, solved: true, 6, "slowpoke");
        Played(Today, solved: true, 3, "quickwit");
        Played(Today, solved: false, 9, "stuck");
        Played(Today, solved: true, 4);
        Played(Today.AddDays(-1), solved: true, 2, "yesterday");

        var overview = await Service.GetOverviewAsync(Ct);

        var today = overview.TodayActivity;
        today.Players.ShouldBe(4);
        today.Registered.ShouldBe(3);
        today.Anonymous.ShouldBe(1);
        today.Solved.ShouldBe(3);
        today.AverageQuestions.ShouldBe(4.3);
    }

    [Fact]
    public async Task TodayPlayers_ListRegisteredPlayers_BestFirst()
    {
        Played(Today, solved: true, 6, "slowpoke");
        Played(Today, solved: true, 3, "quickwit");
        Played(Today, solved: false, 2, "early");
        Played(Today, solved: false, 9, "stuck");
        Played(Today, solved: true, 1);
        Played(Today.AddDays(-1), solved: true, 2, "yesterday");

        var page = (await Service.GetTodayPlayersAsync(new TodayPlayersFilter(null, null), PageRequest.Create(), Ct)).Value;

        page.Total.ShouldBe(4);
        page.Items.Select(p => p.Username).ShouldBe(["quickwit", "slowpoke", "stuck", "early"]);
    }

    [Fact]
    public async Task TodayPlayers_FilterSortAndPage()
    {
        Played(Today, solved: true, 6, "Anna");
        Played(Today, solved: true, 3, "annabel");
        Played(Today, solved: false, 2, "bob");

        var page = (await Service.GetTodayPlayersAsync(
            new TodayPlayersFilter("ANN", Solved: true), PageRequest.Create(1, 1, "questions", descending: true), Ct)).Value;

        page.Total.ShouldBe(2);
        page.Items.ShouldHaveSingleItem().Username.ShouldBe("Anna");
    }

    [Fact]
    public async Task TodayPlayers_RejectUnknownSort()
    {
        var result = await Service.GetTodayPlayersAsync(new TodayPlayersFilter(null, null), PageRequest.Create(sort: "id"), Ct);

        result.Error.ShouldBe(PageRequest.InvalidSort);
    }

    [Fact]
    public async Task Overview_ReportsUsersTotalsAndCatalog()
    {
        var overview = await Service.GetOverviewAsync(Ct);

        overview.Today.ShouldBe(Today);
        overview.Users.ShouldBe(new UsersOverview(12, 3));
        overview.AllTime.ShouldBe(new AllTimeActivity(40, 90, 60, 67));
        overview.Catalog.ShouldBe(new CatalogSummaryDto(30, 28, 5));
        overview.TodayActivity.AverageQuestions.ShouldBeNull();
    }

    [Fact]
    public async Task Overview_ListsTheRecentDays_IncludingDaysNobodyPlayed()
    {
        Played(Today.AddDays(-2), solved: true, 5);
        Played(Today.AddDays(-2), solved: false, 5);

        var overview = await Service.GetOverviewAsync(Ct);

        overview.RecentDays.Count.ShouldBe(AdminStatisticsService.RecentDayCount);
        overview.RecentDays[^1].Date.ShouldBe(Today);
        overview.RecentDays[^3].ShouldBe(new DailyActivity(Today.AddDays(-2), 2, 1));
        overview.RecentDays[0].Players.ShouldBe(0);
    }
}
