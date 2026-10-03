namespace GuessWho.Game.Contracts;

/// <summary>What other modules may ask of the Game module.</summary>
public interface IGameApi
{
    /// <summary>
    /// Moves an anonymous player's games to a signed-in user. Where both played the same day, the further
    /// game is kept (solved beats unsolved, then more questions; a tie keeps the user's).
    /// </summary>
    /// <returns>How many games now belong to the user that did not before.</returns>
    Task<int> MergePlayerAsync(Guid anonymousPlayerId, Guid userId, CancellationToken cancellationToken);

    /// <summary>Every game played so far, e.g. to rebuild statistics.</summary>
    Task<IReadOnlyList<GameResultDto>> ExportResultsAsync(CancellationToken cancellationToken);

    /// <summary>How each day between <paramref name="from"/> and <paramref name="to"/> was played; days nobody played are left out.</summary>
    Task<IReadOnlyList<DailyGameSummaryDto>> GetDailySummariesAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken);
}

/// <param name="QuestionCount">Questions asked that day, including the correct guess.</param>
public sealed record GameResultDto(Guid PlayerId, DateOnly Date, bool Solved, int QuestionCount);

/// <param name="Players">Players who asked at least one question that day.</param>
/// <param name="AverageQuestions">Average questions of the solved games; <c>null</c> when nobody solved the day.</param>
public sealed record DailyGameSummaryDto(DateOnly Date, int Players, int Solved, double? AverageQuestions);
