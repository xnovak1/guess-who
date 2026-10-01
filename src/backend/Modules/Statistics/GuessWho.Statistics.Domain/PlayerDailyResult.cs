namespace GuessWho.Statistics.Domain;

/// <summary>How one player did on one day: whether they guessed the person, and after how many questions.</summary>
/// <param name="QuestionCount">Questions asked that day, including the correct guess.</param>
public sealed record PlayerDailyResult(Guid PlayerId, DateOnly Date, bool Solved, int QuestionCount);

/// <summary>A day in the recent-days calendar.</summary>
public enum DayOutcome
{
    /// <summary>Not played (or no question asked).</summary>
    None,
    Unsolved,
    Solved,
}

/// <param name="Label">E.g. "1–5" or "21+".</param>
public sealed record DistributionBucket(string Label, int Min, int? Max, int Count);

public sealed record CalendarDay(DateOnly Date, DayOutcome Outcome);

/// <param name="WinRate">Percentage of played days that were solved (0–100).</param>
/// <param name="AverageQuestions">Average questions on solved days, one decimal; <c>null</c> before the first solve.</param>
public sealed record PlayerStats(
    int Played,
    int Solved,
    int WinRate,
    int CurrentStreak,
    int MaxStreak,
    double? AverageQuestions,
    IReadOnlyList<DistributionBucket> Distribution,
    IReadOnlyList<CalendarDay> RecentDays);
