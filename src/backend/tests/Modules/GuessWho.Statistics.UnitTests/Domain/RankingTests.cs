using GuessWho.Statistics.Domain;

namespace GuessWho.Statistics.UnitTests.Domain;

public class RankingTests
{
    private static readonly DateOnly Today = new(2026, 10, 14);
    private static readonly Guid A = Guid.Parse("00000000-0000-0000-0000-00000000000a");
    private static readonly Guid B = Guid.Parse("00000000-0000-0000-0000-00000000000b");
    private static readonly Guid C = Guid.Parse("00000000-0000-0000-0000-00000000000c");
    private static readonly Guid D = Guid.Parse("00000000-0000-0000-0000-00000000000d");

    [Theory]
    [InlineData(ComparisonPeriod.Today, 0)]
    [InlineData(ComparisonPeriod.Week, 6)]
    public void PeriodStart(ComparisonPeriod period, int daysBack)
    {
        Ranking.PeriodStart(period, Today).ShouldBe(Today.AddDays(-daysBack));
        Ranking.PeriodStart(ComparisonPeriod.All, Today).ShouldBeNull();
    }

    [Fact]
    public void Scores_AverageSolvedDaysPerPlayer()
    {
        var scores = Ranking.Scores(
        [
            new PlayerDailyResult(A, Today, true, 4),
            new PlayerDailyResult(A, Today.AddDays(-1), true, 7),
            new PlayerDailyResult(A, Today.AddDays(-2), false, 30),
            new PlayerDailyResult(B, Today, false, 2),
        ]);

        scores.ShouldBe([new PlayerScore(A, 5.5, 2)]);
    }

    [Fact]
    public void Order_PrefersFewerQuestionsThenMoreSolvedDays()
    {
        var ordered = Ranking.Order(
        [
            new PlayerScore(A, 6, 1),
            new PlayerScore(B, 4, 1),
            new PlayerScore(C, 4, 3),
        ]);

        ordered.Select(s => s.PlayerId).ShouldBe([C, B, A]);
    }

    [Fact]
    public void RankOf_SharesRanksForEqualScores()
    {
        PlayerScore[] all = [new(A, 3, 1), new(B, 4, 1), new(C, 4, 1), new(D, 9, 1)];

        all.Select(s => Ranking.RankOf(s, all)).ShouldBe([1, 2, 2, 4]);
    }

    [Fact]
    public void FasterThan_IsTheShareOfOthersWhoNeededMoreQuestions()
    {
        PlayerScore[] all = [new(A, 3, 1), new(B, 5, 1), new(C, 5, 1), new(D, 9, 1)];

        Ranking.FasterThan(A, all).ShouldBe(100);
        Ranking.FasterThan(B, all).ShouldBe(33);
        Ranking.FasterThan(D, all).ShouldBe(0);
    }

    [Fact]
    public void FasterThan_NeedsAScoreAndSomeoneToCompareWith()
    {
        Ranking.FasterThan(A, [new PlayerScore(A, 3, 1)]).ShouldBeNull();
        Ranking.FasterThan(A, [new PlayerScore(B, 3, 1)]).ShouldBeNull();
    }
}
