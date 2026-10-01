namespace GuessWho.Statistics.Domain;

/// <summary>Summarizes one player's daily results.</summary>
public static class PlayerStatsCalculator
{
    public const int RecentDayCount = 14;

    /// <summary>Questions-to-solve buckets, as on the stats screen.</summary>
    private static readonly (string Label, int Min, int? Max)[] Buckets =
    [
        ("1–5", 1, 5),
        ("6–10", 6, 10),
        ("11–20", 11, 20),
        ("21+", 21, null),
    ];

    public static PlayerStats Summarize(IEnumerable<PlayerDailyResult> results, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(results);

        var byDate = results
            .Where(r => r.QuestionCount > 0 && r.Date <= today)
            .GroupBy(r => r.Date)
            .ToDictionary(g => g.Key, g => g.First());
        var solved = byDate.Values.Where(r => r.Solved).ToList();

        return new PlayerStats(
            Played: byDate.Count,
            Solved: solved.Count,
            WinRate: byDate.Count == 0 ? 0 : (int)Math.Round(100.0 * solved.Count / byDate.Count, MidpointRounding.AwayFromZero),
            CurrentStreak: CurrentStreak(byDate, today),
            MaxStreak: MaxStreak(solved.Select(r => r.Date)),
            AverageQuestions: solved.Count == 0 ? null : Math.Round(solved.Average(r => r.QuestionCount), 1, MidpointRounding.AwayFromZero),
            Distribution: Buckets
                .Select(b => new DistributionBucket(
                    b.Label,
                    b.Min,
                    b.Max,
                    solved.Count(r => r.QuestionCount >= b.Min && (b.Max is null || r.QuestionCount <= b.Max))))
                .ToList(),
            RecentDays: Enumerable.Range(0, RecentDayCount)
                .Select(i => today.AddDays(i - RecentDayCount + 1))
                .Select(date => new CalendarDay(date, Outcome(byDate, date)))
                .ToList());
    }

    /// <summary>
    /// Consecutive solved days up to today. Today still counts as open while it is not solved, so a streak
    /// that ended yesterday is current until the day is over.
    /// </summary>
    private static int CurrentStreak(Dictionary<DateOnly, PlayerDailyResult> byDate, DateOnly today)
    {
        var day = IsSolved(byDate, today) ? today : today.AddDays(-1);
        var streak = 0;
        while (IsSolved(byDate, day))
        {
            streak++;
            day = day.AddDays(-1);
        }

        return streak;
    }

    private static int MaxStreak(IEnumerable<DateOnly> solvedDates)
    {
        int best = 0, run = 0;
        DateOnly? previous = null;
        foreach (var date in solvedDates.Order())
        {
            run = previous is { } p && p.AddDays(1) == date ? run + 1 : 1;
            best = Math.Max(best, run);
            previous = date;
        }

        return best;
    }

    private static bool IsSolved(Dictionary<DateOnly, PlayerDailyResult> byDate, DateOnly date) =>
        byDate.TryGetValue(date, out var result) && result.Solved;

    private static DayOutcome Outcome(Dictionary<DateOnly, PlayerDailyResult> byDate, DateOnly date) =>
        byDate.TryGetValue(date, out var result)
            ? result.Solved ? DayOutcome.Solved : DayOutcome.Unsolved
            : DayOutcome.None;
}
