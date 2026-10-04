using GuessWho.Game.Contracts;
using GuessWho.Game.Domain;

namespace GuessWho.Game.Application;

public interface IGameSessionRepository
{
    Task<GameSession?> GetAsync(Guid playerId, DateOnly date, CancellationToken cancellationToken);

    Task<IReadOnlyList<GameSession>> ListByPlayerAsync(Guid playerId, CancellationToken cancellationToken);

    void Add(GameSession session);

    void Remove(GameSession session);

    Task<IReadOnlyList<GameResultDto>> ExportResultsAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<DailyGameSummaryDto>> GetDailySummariesAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken);
}

public interface IGameUnitOfWork
{
    /// <summary>
    /// Saves pending changes. Returns <c>false</c> when a concurrent request already stored a conflicting
    /// change (e.g. both started the same session or numbered a question the same).
    /// </summary>
    Task<bool> TrySaveChangesAsync(CancellationToken cancellationToken);
}

/// <summary>
/// Answers a yes/no question about a person from their knowledge text. Implementations may use any
/// strategy (an LLM, rules, retrieval); the output is always checked by <see cref="AnswerVerifier"/>.
/// </summary>
public interface IAnswerEngine
{
    Task<EngineAnswer> AnswerAsync(AnswerRequest request, CancellationToken cancellationToken);
}

/// <param name="KnowledgeText">
/// The only source of truth the answer may be based on: a JSON fact sheet summarizing the person's Wikipedia article.
/// </param>
public sealed record AnswerRequest(string Question, string PersonName, string KnowledgeText);

/// <param name="RawOutput">What the engine produced, verbatim; <c>null</c> when it failed.</param>
/// <param name="FailureReason">Why the engine failed, for logs.</param>
public sealed record EngineAnswer(string? RawOutput, string? FailureReason)
{
    public static EngineAnswer Success(string rawOutput) => new(rawOutput, null);

    public static EngineAnswer Failed(string reason) => new(null, reason);
}
