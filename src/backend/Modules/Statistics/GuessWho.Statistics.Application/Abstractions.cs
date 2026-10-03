using GuessWho.Statistics.Domain;

namespace GuessWho.Statistics.Application;

/// <summary>Storage of players' daily results.</summary>
public interface IPlayerResultStore
{
    /// <summary>Inserts or updates a day; never lowers the question count or un-solves a day.</summary>
    Task RecordAsync(PlayerDailyResult result, CancellationToken cancellationToken);

    /// <summary>Removes all of the player's days and stores the given ones as they are.</summary>
    Task MergeAsync(Guid removedPlayerId, IReadOnlyList<PlayerDailyResult> replacements, CancellationToken cancellationToken);

    Task<IReadOnlyList<PlayerDailyResult>> GetByPlayerAsync(Guid playerId, CancellationToken cancellationToken);

    /// <summary>Solved days of all players, from <paramref name="from"/> on (all time when <c>null</c>).</summary>
    Task<IReadOnlyList<PlayerDailyResult>> GetSolvedAsync(DateOnly? from, DateOnly to, CancellationToken cancellationToken);

    /// <summary>Every player's days from <paramref name="from"/> to <paramref name="to"/>.</summary>
    Task<IReadOnlyList<PlayerDailyResult>> GetRangeAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken);

    /// <summary>Totals over all players and days.</summary>
    Task<ResultTotals> GetTotalsAsync(CancellationToken cancellationToken);
}

/// <param name="Players">Distinct players (anonymous ones too).</param>
/// <param name="Games">Player days with at least one question.</param>
public sealed record ResultTotals(int Players, int Games, int Solved);
