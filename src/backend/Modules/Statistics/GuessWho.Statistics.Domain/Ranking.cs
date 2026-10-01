namespace GuessWho.Statistics.Domain;

/// <summary>Which days a comparison covers.</summary>
public enum ComparisonPeriod
{
    Today,

    /// <summary>The last seven days, today included.</summary>
    Week,
    All,
}

/// <summary>A player's score in a period: the average questions on solved days (lower is better).</summary>
public sealed record PlayerScore(Guid PlayerId, double Score, int SolvedDays);

/// <summary>Ranks players by how few questions they needed.</summary>
public static class Ranking
{
    /// <summary>First day of the period, or <c>null</c> for all time.</summary>
    public static DateOnly? PeriodStart(ComparisonPeriod period, DateOnly today) => period switch
    {
        ComparisonPeriod.Today => today,
        ComparisonPeriod.Week => today.AddDays(-6),
        _ => null,
    };

    /// <summary>One score per player who solved at least one day of the results.</summary>
    public static IReadOnlyList<PlayerScore> Scores(IEnumerable<PlayerDailyResult> results)
    {
        ArgumentNullException.ThrowIfNull(results);

        return results
            .Where(r => r.Solved && r.QuestionCount > 0)
            .GroupBy(r => r.PlayerId)
            .Select(g => new PlayerScore(
                g.Key,
                Math.Round(g.Average(r => r.QuestionCount), 1, MidpointRounding.AwayFromZero),
                g.Count()))
            .ToList();
    }

    /// <summary>Best first: fewer questions, then more solved days; the id keeps the order stable.</summary>
    public static IReadOnlyList<PlayerScore> Order(IEnumerable<PlayerScore> scores) =>
        scores
            .OrderBy(s => s.Score)
            .ThenByDescending(s => s.SolvedDays)
            .ThenBy(s => s.PlayerId)
            .ToList();

    /// <summary>Competition ranking ("1, 2, 2, 4"): one more than the number of strictly better scores.</summary>
    public static int RankOf(PlayerScore score, IEnumerable<PlayerScore> all)
    {
        ArgumentNullException.ThrowIfNull(score);

        return 1 + all.Count(s => s.Score < score.Score);
    }

    /// <summary>
    /// Percentage of the other players who needed more questions; <c>null</c> when there is nobody to compare
    /// with or the player has no score.
    /// </summary>
    public static int? FasterThan(Guid playerId, IReadOnlyCollection<PlayerScore> scores)
    {
        ArgumentNullException.ThrowIfNull(scores);

        var mine = scores.FirstOrDefault(s => s.PlayerId == playerId);
        var others = scores.Where(s => s.PlayerId != playerId).ToList();
        if (mine is null || others.Count == 0)
        {
            return null;
        }

        return (int)Math.Round(100.0 * others.Count(s => s.Score > mine.Score) / others.Count, MidpointRounding.AwayFromZero);
    }
}
