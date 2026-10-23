using GuessWho.Billing.Contracts;
using GuessWho.Identity.Contracts;
using GuessWho.SharedKernel;
using GuessWho.Statistics.Domain;

namespace GuessWho.Statistics.Application;

/// <summary>A row of the leaderboard.</summary>
/// <param name="Score">Average questions on solved days in the period (for today: the questions it took).</param>
/// <param name="IsSupporter">Whether the player has donated (shown as a supporter badge).</param>
public sealed record LeaderboardEntry(int Rank, string Username, double Score, int SolvedDays, bool IsYou, bool IsSupporter);

/// <param name="FasterThan">Percentage of all players (anonymous ones too) who needed more questions.</param>
/// <param name="PlayerCount">Players who solved at least one day in the period.</param>
/// <param name="Leaderboard">The best registered players.</param>
/// <param name="You">The player's own row; also present when they are outside the leaderboard.</param>
public sealed record Comparison(
    ComparisonPeriod Period,
    int? FasterThan,
    int PlayerCount,
    IReadOnlyList<LeaderboardEntry> Leaderboard,
    LeaderboardEntry? You);

public sealed class StatisticsService(
    IPlayerResultStore store, IUserDirectory users, ISupporterDirectory supporters, IClock clock)
{
    public const int LeaderboardSize = 10;

    public async Task<PlayerStats> GetPlayerStatsAsync(Guid playerId, CancellationToken cancellationToken)
    {
        var results = await store.GetByPlayerAsync(playerId, cancellationToken);
        return PlayerStatsCalculator.Summarize(results, clock.Today);
    }

    public async Task<Comparison> CompareAsync(Guid playerId, ComparisonPeriod period, CancellationToken cancellationToken)
    {
        var today = clock.Today;
        var solved = await store.GetSolvedAsync(Ranking.PeriodStart(period, today), today, cancellationToken);
        var scores = Ranking.Order(Ranking.Scores(solved));

        // The leaderboard lists registered players only; anonymous ids have no username.
        var usernames = await users.GetUsernamesAsync(scores.Select(s => s.PlayerId).ToList(), cancellationToken);
        var registered = scores.Where(s => usernames.ContainsKey(s.PlayerId)).ToList();
        var top = registered.Take(LeaderboardSize).ToList();
        var mine = registered.FirstOrDefault(s => s.PlayerId == playerId);
        var supporting = await supporters.GetSupportersAsync(
            top.Append(mine).OfType<PlayerScore>().Select(s => s.PlayerId).ToHashSet(), cancellationToken);

        LeaderboardEntry Entry(PlayerScore score) => new(
            Ranking.RankOf(score, registered),
            usernames[score.PlayerId],
            score.Score,
            score.SolvedDays,
            score.PlayerId == playerId,
            supporting.Contains(score.PlayerId));

        return new Comparison(
            period,
            Ranking.FasterThan(playerId, scores),
            scores.Count,
            top.Select(Entry).ToList(),
            mine is null ? null : Entry(mine));
    }
}
