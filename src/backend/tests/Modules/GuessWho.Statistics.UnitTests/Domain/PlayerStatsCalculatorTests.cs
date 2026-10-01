using GuessWho.Statistics.Domain;

namespace GuessWho.Statistics.UnitTests.Domain;

public class PlayerStatsCalculatorTests
{
    private static readonly DateOnly Today = new(2026, 10, 14);
    private static readonly Guid Player = Guid.NewGuid();

    private static PlayerDailyResult Solved(int daysAgo, int questions) => new(Player, Today.AddDays(-daysAgo), true, questions);

    private static PlayerDailyResult Unsolved(int daysAgo, int questions = 3) => new(Player, Today.AddDays(-daysAgo), false, questions);

    private static PlayerStats Summarize(params PlayerDailyResult[] results) => PlayerStatsCalculator.Summarize(results, Today);

    [Fact]
    public void NoGames_GiveEmptyStats()
    {
        var stats = Summarize();

        stats.Played.ShouldBe(0);
        stats.Solved.ShouldBe(0);
        stats.WinRate.ShouldBe(0);
        stats.CurrentStreak.ShouldBe(0);
        stats.MaxStreak.ShouldBe(0);
        stats.AverageQuestions.ShouldBeNull();
        stats.Distribution.Select(b => b.Count).ShouldBe([0, 0, 0, 0]);
        stats.RecentDays.Count.ShouldBe(14);
        stats.RecentDays.ShouldAllBe(d => d.Outcome == DayOutcome.None);
    }

    [Fact]
    public void CountsPlayedSolvedAndWinRate()
    {
        var stats = Summarize(Solved(0, 4), Solved(1, 9), Unsolved(2));

        stats.Played.ShouldBe(3);
        stats.Solved.ShouldBe(2);
        stats.WinRate.ShouldBe(67);
        stats.AverageQuestions.ShouldBe(6.5);
    }

    [Fact]
    public void AverageQuestions_IsRoundedToOneDecimal()
    {
        Summarize(Solved(0, 10), Solved(1, 11), Solved(2, 13)).AverageQuestions.ShouldBe(11.3);
    }

    [Fact]
    public void DaysWithoutQuestions_DoNotCount()
    {
        Summarize(new PlayerDailyResult(Player, Today, false, 0)).Played.ShouldBe(0);
    }

    [Fact]
    public void CurrentStreak_CountsBackFromToday()
    {
        Summarize(Solved(0, 3), Solved(1, 3), Solved(2, 3), Unsolved(3), Solved(4, 3)).CurrentStreak.ShouldBe(3);
    }

    [Fact]
    public void CurrentStreak_StaysAliveWhileTodayIsOpen()
    {
        Summarize(Solved(1, 3), Solved(2, 3)).CurrentStreak.ShouldBe(2);
        Summarize(Unsolved(0), Solved(1, 3), Solved(2, 3)).CurrentStreak.ShouldBe(2);
    }

    [Fact]
    public void CurrentStreak_EndsWithAMissedDay()
    {
        Summarize(Solved(2, 3), Solved(3, 3)).CurrentStreak.ShouldBe(0);
    }

    [Fact]
    public void MaxStreak_IsTheLongestRunOfConsecutiveSolvedDays()
    {
        var stats = Summarize(Solved(0, 3), Unsolved(1), Solved(2, 3), Solved(3, 3), Solved(4, 3), Solved(6, 3));

        stats.MaxStreak.ShouldBe(3);
        stats.CurrentStreak.ShouldBe(1);
    }

    [Fact]
    public void Distribution_BucketsSolvedDaysByQuestions()
    {
        var stats = Summarize(Solved(0, 1), Solved(1, 5), Solved(2, 6), Solved(3, 10), Solved(4, 11), Solved(5, 20), Solved(6, 21), Solved(7, 99), Unsolved(8, 4));

        stats.Distribution.Select(b => (b.Label, b.Count)).ShouldBe([("1–5", 2), ("6–10", 2), ("11–20", 2), ("21+", 2)]);
    }

    [Fact]
    public void RecentDays_ShowTheLastTwoWeeksOldestFirst()
    {
        var stats = Summarize(Solved(0, 3), Unsolved(2), Solved(13, 3), Solved(14, 3));

        stats.RecentDays[0].ShouldBe(new CalendarDay(Today.AddDays(-13), DayOutcome.Solved));
        stats.RecentDays[11].ShouldBe(new CalendarDay(Today.AddDays(-2), DayOutcome.Unsolved));
        stats.RecentDays[12].Outcome.ShouldBe(DayOutcome.None);
        stats.RecentDays[13].ShouldBe(new CalendarDay(Today, DayOutcome.Solved));
    }

    [Fact]
    public void FutureDays_AreIgnored()
    {
        Summarize(Solved(-1, 3)).Played.ShouldBe(0);
    }
}
