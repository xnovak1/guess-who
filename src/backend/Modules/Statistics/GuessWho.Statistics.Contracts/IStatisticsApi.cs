namespace GuessWho.Statistics.Contracts;

/// <summary>How a player did on a day, as reported by the Game module.</summary>
public sealed record PlayerResultDto(Guid PlayerId, DateOnly Date, bool Solved, int QuestionCount);

/// <summary>What other modules may tell the Statistics module.</summary>
public interface IStatisticsApi
{
    /// <summary>
    /// Records the latest state of a player's day. Safe to repeat and to receive out of order: the question
    /// count never decreases and a solved day stays solved.
    /// </summary>
    Task RecordResultAsync(PlayerResultDto result, CancellationToken cancellationToken);

    /// <summary>
    /// After an anonymous player signs in: drops the anonymous player's results and stores the user's results
    /// for the given days exactly as passed (they replace whatever the user had for those days).
    /// </summary>
    Task MergePlayerAsync(
        Guid anonymousPlayerId,
        Guid userId,
        IReadOnlyList<PlayerResultDto> userResults,
        CancellationToken cancellationToken);
}
