using GuessWho.Game.Contracts;
using GuessWho.Game.Domain;
using Microsoft.Extensions.Logging;

namespace GuessWho.Game.Application;

public sealed partial class GameApi(
    IGameSessionRepository sessions,
    IGameUnitOfWork unitOfWork,
    StatisticsReporter statistics,
    ILogger<GameApi> logger) : IGameApi
{
    public async Task<int> MergePlayerAsync(Guid anonymousPlayerId, Guid userId, CancellationToken cancellationToken)
    {
        if (anonymousPlayerId == userId || anonymousPlayerId == Guid.Empty || userId == Guid.Empty)
        {
            return 0;
        }

        var anonymous = await sessions.ListByPlayerAsync(anonymousPlayerId, cancellationToken);
        if (anonymous.Count == 0)
        {
            return 0;
        }

        var owned = (await sessions.ListByPlayerAsync(userId, cancellationToken)).ToDictionary(s => s.PuzzleDate);
        var moved = new List<GameSession>();
        foreach (var session in anonymous)
        {
            if (owned.TryGetValue(session.PuzzleDate, out var existing))
            {
                if (!session.IsFurtherThan(existing))
                {
                    sessions.Remove(session);
                    continue;
                }

                sessions.Remove(existing);
            }

            session.TransferTo(userId);
            moved.Add(session);
        }

        if (!await unitOfWork.TrySaveChangesAsync(cancellationToken))
        {
            // The user played at the same moment from another device; their own games win.
            LogMergeConflict(logger, userId);
            return 0;
        }

        await statistics.ReportMergeAsync(anonymousPlayerId, userId, moved, cancellationToken);
        LogMerged(logger, moved.Count, userId);
        return moved.Count;
    }

    public Task<IReadOnlyList<GameResultDto>> ExportResultsAsync(CancellationToken cancellationToken) =>
        sessions.ExportResultsAsync(cancellationToken);

    public Task<IReadOnlyList<DailyGameSummaryDto>> GetDailySummariesAsync(
        DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        sessions.GetDailySummariesAsync(from, to, cancellationToken);

    [LoggerMessage(Level = LogLevel.Information, Message = "Moved {Count} anonymous game(s) to user {UserId}")]
    private static partial void LogMerged(ILogger logger, int count, Guid userId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Merging anonymous games into user {UserId} conflicted with a concurrent change")]
    private static partial void LogMergeConflict(ILogger logger, Guid userId);
}
