using GuessWho.Catalog.Contracts;
using GuessWho.Identity.Contracts;
using GuessWho.SharedKernel;
using GuessWho.SharedKernel.Paging;
using GuessWho.Statistics.Domain;

namespace GuessWho.Statistics.Application;

/// <summary>Key figures for the admin dashboard.</summary>
public sealed record AdminOverview(
    DateOnly Today,
    UsersOverview Users,
    TodayActivity TodayActivity,
    AllTimeActivity AllTime,
    CatalogSummaryDto Catalog,
    IReadOnlyList<DailyActivity> RecentDays);

/// <param name="NewThisWeek">Registered in the last 7 days.</param>
public sealed record UsersOverview(int Registered, int NewThisWeek);

public sealed record TodayActivity(int Players, int Registered, int Anonymous, int Solved, double? AverageQuestions);

/// <summary>How a registered player is doing today.</summary>
public sealed record RegisteredPlayerResult(string Username, bool Solved, int Questions);

/// <param name="Search">Matches the username, ignoring case.</param>
public sealed record TodayPlayersFilter(string? Search, bool? Solved);

public static class TodayPlayersSort
{
    public const string Username = "username";
    public const string Solved = "solved";
    public const string Questions = "questions";

    public static readonly IReadOnlySet<string> Keys =
        new HashSet<string>([Username, Solved, Questions], StringComparer.OrdinalIgnoreCase);
}

/// <param name="Players">Distinct players, anonymous ones included.</param>
/// <param name="WinRate">Percentage of games that were solved (0–100).</param>
public sealed record AllTimeActivity(int Players, int Games, int Solved, int WinRate);

public sealed record DailyActivity(DateOnly Date, int Players, int Solved);

public sealed class AdminStatisticsService(
    IPlayerResultStore store, IUserDirectory users, ICatalogApi catalog, IClock clock)
{
    public const int RecentDayCount = 14;

    public async Task<AdminOverview> GetOverviewAsync(CancellationToken cancellationToken)
    {
        var today = clock.Today;
        var counts = await users.GetCountsAsync(clock.UtcNow.AddDays(-7), cancellationToken);
        var recent = await store.GetRangeAsync(today.AddDays(1 - RecentDayCount), today, cancellationToken);
        var totals = await store.GetTotalsAsync(cancellationToken);
        var catalogSummary = await catalog.GetSummaryAsync(today, cancellationToken);

        var todays = recent.Where(r => r.Date == today).ToList();
        var usernames = await users.GetUsernamesAsync(todays.Select(r => r.PlayerId).ToList(), cancellationToken);
        var solvedToday = todays.Where(r => r.Solved).ToList();
        var registeredToday = todays.Count(r => usernames.ContainsKey(r.PlayerId));

        var byDay = recent.ToLookup(r => r.Date);
        var recentDays = Enumerable.Range(0, RecentDayCount)
            .Select(offset => today.AddDays(offset + 1 - RecentDayCount))
            .Select(date => new DailyActivity(date, byDay[date].Count(), byDay[date].Count(r => r.Solved)))
            .ToList();

        return new AdminOverview(
            today,
            new UsersOverview(counts.Total, counts.NewSince),
            new TodayActivity(
                todays.Count,
                registeredToday,
                todays.Count - registeredToday,
                solvedToday.Count,
                solvedToday.Count == 0 ? null : Math.Round(solvedToday.Average(r => r.QuestionCount), 1)),
            new AllTimeActivity(
                totals.Players,
                totals.Games,
                totals.Solved,
                totals.Games == 0 ? 0 : (int)Math.Round(100.0 * totals.Solved / totals.Games)),
            catalogSummary,
            recentDays);
    }

    /// <summary>
    /// The registered players who played today. Without a sort: solvers first (fewest questions first),
    /// then the others (most questions first).
    /// </summary>
    public async Task<Result<PagedResult<RegisteredPlayerResult>>> GetTodayPlayersAsync(
        TodayPlayersFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);
        if (page.Sort is not null && !TodayPlayersSort.Keys.Contains(page.Sort))
        {
            return PageRequest.InvalidSort;
        }

        var today = clock.Today;
        var todays = await store.GetRangeAsync(today, today, cancellationToken);
        var usernames = await users.GetUsernamesAsync(todays.Select(r => r.PlayerId).ToList(), cancellationToken);

        var rows = todays
            .Where(r => usernames.ContainsKey(r.PlayerId))
            .Select(r => new RegisteredPlayerResult(usernames[r.PlayerId], r.Solved, r.QuestionCount))
            .Where(r => filter.Solved is null || r.Solved == filter.Solved)
            .Where(r => string.IsNullOrWhiteSpace(filter.Search)
                || r.Username.Contains(filter.Search.Trim(), StringComparison.OrdinalIgnoreCase));

        var descending = page.Descending;
        IOrderedEnumerable<RegisteredPlayerResult> ordered = page.Sort?.ToUpperInvariant() switch
        {
            "USERNAME" => descending
                ? rows.OrderByDescending(r => r.Username, StringComparer.OrdinalIgnoreCase)
                : rows.OrderBy(r => r.Username, StringComparer.OrdinalIgnoreCase),
            "SOLVED" => descending ? rows.OrderByDescending(r => r.Solved) : rows.OrderBy(r => r.Solved),
            "QUESTIONS" => descending ? rows.OrderByDescending(r => r.Questions) : rows.OrderBy(r => r.Questions),
            _ => rows.OrderByDescending(r => r.Solved).ThenBy(r => r.Solved ? r.Questions : -r.Questions),
        };

        return ordered.ThenBy(r => r.Username, StringComparer.OrdinalIgnoreCase).ToPage(page);
    }
}
