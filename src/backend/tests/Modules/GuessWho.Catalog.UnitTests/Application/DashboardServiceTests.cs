using GuessWho.Catalog.Application.Dashboard;
using GuessWho.Catalog.Domain.Persons;
using GuessWho.Catalog.Domain.Puzzles;
using GuessWho.Game.Contracts;
using GuessWho.SharedKernel.Paging;
using NSubstitute;

namespace GuessWho.Catalog.UnitTests.Application;

public class DashboardServiceTests
{
    private readonly CatalogTestContext _context = new();
    private readonly IGameApi _games = Substitute.For<IGameApi>();
    private readonly IPersonOverviewReader _personOverview = Substitute.For<IPersonOverviewReader>();
    private readonly List<DailyGameSummaryDto> _summaries = [];

    public DashboardServiceTests()
    {
        _games.GetDailySummariesAsync(Arg.Any<DateOnly>(), Arg.Any<DateOnly>(), Arg.Any<CancellationToken>())
            .Returns(call => (IReadOnlyList<DailyGameSummaryDto>)_summaries
                .Where(s => s.Date >= call.ArgAt<DateOnly>(0) && s.Date <= call.ArgAt<DateOnly>(1))
                .ToList());
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private DateOnly Today => _context.Today;

    private DashboardService Service => new(
        _context.Persons, _context.Puzzles, _context.PuzzleService, _personOverview, _games, _context.Clock);

    private void Schedule(int dayOffset, Person person) =>
        _context.Puzzles.Add(DailyPuzzle.Create(Today.AddDays(dayOffset), person).Value);

    private async Task<PagedResult<GameDayRow>> GamesAsync(
        bool includePast = false, string? search = null, string? sort = null, bool desc = false, int pageSize = 100)
    {
        var result = await Service.GetGamesAsync(
            new GameOverviewFilter(includePast, search, null, null), PageRequest.Create(1, pageSize, sort, desc), Ct);
        return result.Value;
    }

    [Fact]
    public async Task Games_ListTodayFirst_ThenTheUpcomingDays()
    {
        var curie = _context.AddPerson();
        Schedule(0, curie);
        Schedule(-1, curie);

        var games = await GamesAsync();

        games.Total.ShouldBe(DashboardService.UpcomingDays + 1);
        games.Items[0].Date.ShouldBe(Today);
        games.Items[0].State.ShouldBe(GameDayState.Today);
        games.Items[0].PersonName.ShouldBe("Marie Curie");
        games.Items[1].Date.ShouldBe(Today.AddDays(1));
        games.Items[1].State.ShouldBe(GameDayState.Upcoming);
        games.Items[1].PersonId.ShouldBeNull();
        games.Items.ShouldNotContain(r => r.State == GameDayState.Past);
    }

    [Fact]
    public async Task Games_IncludeScheduledDaysBeyondTheUpcomingWindow()
    {
        Schedule(DashboardService.UpcomingDays + 10, _context.AddPerson());

        var games = await GamesAsync();

        games.Total.ShouldBe(DashboardService.UpcomingDays + 2);
        games.Items[^1].Date.ShouldBe(Today.AddDays(DashboardService.UpcomingDays + 10));
    }

    [Fact]
    public async Task Games_WithPast_ListPastDaysLatestFirst_AfterTheFuture()
    {
        var curie = _context.AddPerson();
        Schedule(-3, curie);
        Schedule(-1, curie);
        _summaries.Add(new DailyGameSummaryDto(Today.AddDays(-1), 4, 3, 5.3));

        var games = await GamesAsync(includePast: true);

        games.Items[^2].Date.ShouldBe(Today.AddDays(-1));
        games.Items[^1].Date.ShouldBe(Today.AddDays(-3));
        var yesterday = games.Items[^2];
        yesterday.State.ShouldBe(GameDayState.Past);
        yesterday.Players.ShouldBe(4);
        yesterday.Solved.ShouldBe(3);
        yesterday.SolveRate.ShouldBe(75);
        yesterday.AverageQuestions.ShouldBe(5.3);
        games.Items[^1].Players.ShouldBe(0);
        games.Items[^1].SolveRate.ShouldBeNull();
    }

    [Fact]
    public async Task Games_SearchMatchesThePersonName()
    {
        Schedule(2, _context.AddPerson("Ada Lovelace"));
        Schedule(3, _context.AddPerson("Alan Turing"));

        var games = await GamesAsync(search: "love");

        games.Items.ShouldHaveSingleItem().PersonName.ShouldBe("Ada Lovelace");
    }

    [Fact]
    public async Task Games_SortByPlayers_Descending()
    {
        var curie = _context.AddPerson();
        Schedule(-2, curie);
        Schedule(-1, curie);
        _summaries.Add(new DailyGameSummaryDto(Today.AddDays(-2), 9, 1, 4));
        _summaries.Add(new DailyGameSummaryDto(Today.AddDays(-1), 2, 2, 7));

        var games = await GamesAsync(includePast: true, sort: "players", desc: true);

        games.Items[0].Date.ShouldBe(Today.AddDays(-2));
        games.Items[1].Date.ShouldBe(Today.AddDays(-1));
    }

    [Fact]
    public async Task Games_PagesTheRows()
    {
        var games = await GamesAsync(pageSize: 7);

        games.Items.Count.ShouldBe(7);
        games.Total.ShouldBe(DashboardService.UpcomingDays + 1);
    }

    [Fact]
    public async Task Games_RejectUnknownSort()
    {
        var result = await Service.GetGamesAsync(
            new GameOverviewFilter(false, null, null, null), PageRequest.Create(sort: "password"), Ct);

        result.Error.ShouldBe(PageRequest.InvalidSort);
    }

    [Fact]
    public async Task Persons_RejectUnknownSort_WithoutReading()
    {
        var result = await Service.GetPersonsAsync(
            new PersonOverviewFilter(null, null, null, null), PageRequest.Create(sort: "nope"), Ct);

        result.Error.ShouldBe(PageRequest.InvalidSort);
        await _personOverview.DidNotReceive().ReadAsync(
            Arg.Any<PersonOverviewFilter>(), Arg.Any<PageRequest>(), Arg.Any<DateOnly>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Today_ResolvesThePuzzle_AndSummarizesTheDay()
    {
        var curie = _context.AddPerson();
        _summaries.Add(new DailyGameSummaryDto(Today, 3, 1, 8));

        var today = await Service.GetTodayAsync(Ct);

        today.Date.ShouldBe(Today);
        today.Person.ShouldNotBeNull().Id.ShouldBe(curie.Id);
        today.Summary.Players.ShouldBe(3);
        _context.Puzzles.Items.ShouldHaveSingleItem().Date.ShouldBe(Today);
    }

    [Fact]
    public async Task Today_WithoutPlayablePeople_HasNoPerson()
    {
        _context.AddPerson(playable: false);

        var today = await Service.GetTodayAsync(Ct);

        today.Person.ShouldBeNull();
        today.Summary.Players.ShouldBe(0);
    }
}
