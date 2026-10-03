using GuessWho.Catalog.Application.Abstractions;
using GuessWho.Catalog.Application.Persons;
using GuessWho.Catalog.Application.Puzzles;
using GuessWho.Game.Contracts;
using GuessWho.SharedKernel;
using GuessWho.SharedKernel.Paging;

namespace GuessWho.Catalog.Application.Dashboard;

public enum GameDayState
{
    Past,
    Today,
    Upcoming,
}

/// <summary>A game day as listed in the admin dashboard.</summary>
/// <param name="PersonId">The scheduled person; <c>null</c> when nobody is assigned yet.</param>
/// <param name="SolveRate">Percentage of players who solved the day (0–100); <c>null</c> when nobody played.</param>
/// <param name="AverageQuestions">Average questions of the solved games.</param>
public sealed record GameDayRow(
    DateOnly Date,
    GameDayState State,
    Guid? PersonId,
    string? PersonName,
    int Players,
    int Solved,
    int? SolveRate,
    double? AverageQuestions);

/// <param name="IncludePast">Whether days before today are listed.</param>
/// <param name="Search">Matches the person's name, ignoring case.</param>
public sealed record GameOverviewFilter(bool IncludePast, string? Search, DateOnly? From, DateOnly? To);

/// <summary>Today's puzzle with how it is being played.</summary>
/// <param name="Person">The person of the day; <c>null</c> when no person can be played.</param>
public sealed record TodayOverview(DateOnly Date, PersonDetails? Person, DailyGameSummaryDto Summary);

public static class GameOverviewSort
{
    public const string Date = "date";
    public const string Person = "person";
    public const string Players = "players";
    public const string Solved = "solved";
    public const string SolveRate = "solveRate";
    public const string AverageQuestions = "averageQuestions";

    public static readonly IReadOnlySet<string> Keys =
        new HashSet<string>([Date, Person, Players, Solved, SolveRate, AverageQuestions], StringComparer.OrdinalIgnoreCase);
}

/// <summary>The admin dashboard's view of the schedule: today's puzzle, the game days and the people.</summary>
public sealed class DashboardService(
    IPersonRepository persons,
    IDailyPuzzleRepository schedule,
    DailyPuzzleService puzzles,
    IPersonOverviewReader personOverview,
    IGameApi games,
    IClock clock)
{
    /// <summary>Days after today that are always listed, so they can be scheduled even when nothing is planned yet.</summary>
    public const int UpcomingDays = 30;

    public async Task<TodayOverview> GetTodayAsync(CancellationToken cancellationToken)
    {
        var today = clock.Today;

        // Resolves the day exactly like the first game of the day would, so the admin sees who it is.
        var puzzle = await puzzles.GetOrCreateAsync(today, cancellationToken);
        var person = puzzle.IsSuccess ? await persons.GetAsync(puzzle.Value.PersonId, cancellationToken) : null;
        var summary = (await games.GetDailySummariesAsync(today, today, cancellationToken)).SingleOrDefault()
            ?? new DailyGameSummaryDto(today, 0, 0, null);

        return new TodayOverview(today, person is null ? null : PersonDetails.From(person), summary);
    }

    public async Task<Result<PagedResult<PersonOverviewRow>>> GetPersonsAsync(
        PersonOverviewFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (page.Sort is not null && !PersonOverviewSort.Keys.Contains(page.Sort))
        {
            return PageRequest.InvalidSort;
        }

        return await personOverview.ReadAsync(filter, page, clock.Today, cancellationToken);
    }

    /// <summary>
    /// Lists today, the next <see cref="UpcomingDays"/> days and every later scheduled day, plus past
    /// scheduled days when asked. Without a sort: today first, then the future ascending, then the past descending.
    /// </summary>
    public async Task<Result<PagedResult<GameDayRow>>> GetGamesAsync(
        GameOverviewFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);
        if (page.Sort is not null && !GameOverviewSort.Keys.Contains(page.Sort))
        {
            return PageRequest.InvalidSort;
        }

        var today = clock.Today;
        var scheduled = (await schedule.ListAsync(filter.IncludePast ? DateOnly.MinValue : today, DateOnly.MaxValue, cancellationToken))
            .ToDictionary(p => p.Date, p => p.PersonId);
        var names = (await persons.ListAsync(cancellationToken)).ToDictionary(p => p.Id, p => p.DisplayName);

        var dates = new SortedSet<DateOnly>(scheduled.Keys);
        for (var day = 0; day <= UpcomingDays; day++)
        {
            dates.Add(today.AddDays(day));
        }

        var playedFrom = filter.IncludePast && dates.Count > 0 ? dates.Min : today;
        var summaries = (await games.GetDailySummariesAsync(playedFrom, today, cancellationToken)).ToDictionary(s => s.Date);

        var rows = dates
            .Where(date => (filter.From is null || date >= filter.From) && (filter.To is null || date <= filter.To))
            .Select(date =>
            {
                Guid? personId = scheduled.TryGetValue(date, out var id) ? id : null;
                var summary = summaries.GetValueOrDefault(date);
                var players = summary?.Players ?? 0;
                var solved = summary?.Solved ?? 0;
                return new GameDayRow(
                    date,
                    date < today ? GameDayState.Past : date == today ? GameDayState.Today : GameDayState.Upcoming,
                    personId,
                    personId is { } pid ? names.GetValueOrDefault(pid, "?") : null,
                    players,
                    solved,
                    players == 0 ? null : (int)Math.Round(100.0 * solved / players),
                    summary?.AverageQuestions);
            });

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var search = filter.Search.Trim();
            rows = rows.Where(r => r.PersonName?.Contains(search, StringComparison.OrdinalIgnoreCase) == true);
        }

        return Sort(rows, page).ToPage(page);
    }

    private static IEnumerable<GameDayRow> Sort(IEnumerable<GameDayRow> rows, PageRequest page)
    {
        if (page.Sort is null)
        {
            // Today, then upcoming days soonest first, then past days latest first.
            return rows
                .OrderBy(r => r.State switch { GameDayState.Today => 0, GameDayState.Upcoming => 1, _ => 2 })
                .ThenBy(r => r.State == GameDayState.Past ? -r.Date.DayNumber : r.Date.DayNumber);
        }

        var ordered = page.Sort.ToUpperInvariant() switch
        {
            "PERSON" => Order(rows, r => r.PersonName, page.Descending, StringComparer.OrdinalIgnoreCase),
            "PLAYERS" => Order(rows, r => r.Players, page.Descending),
            "SOLVED" => Order(rows, r => r.Solved, page.Descending),
            "SOLVERATE" => Order(rows, r => r.SolveRate, page.Descending),
            "AVERAGEQUESTIONS" => Order(rows, r => r.AverageQuestions, page.Descending),
            _ => Order(rows, r => r.Date, page.Descending),
        };

        // Ties keep a stable, predictable order.
        return ordered.ThenBy(r => r.Date);
    }

    private static IOrderedEnumerable<GameDayRow> Order<TKey>(
        IEnumerable<GameDayRow> rows, Func<GameDayRow, TKey> key, bool descending, IComparer<TKey>? comparer = null) =>
        descending ? rows.OrderByDescending(key, comparer) : rows.OrderBy(key, comparer);
}
