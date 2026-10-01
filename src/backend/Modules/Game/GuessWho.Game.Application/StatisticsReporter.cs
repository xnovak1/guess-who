using GuessWho.Game.Domain;
using GuessWho.Statistics.Contracts;
using Microsoft.Extensions.Logging;

namespace GuessWho.Game.Application;

/// <summary>
/// Keeps the Statistics module informed about games. Reporting is best effort: a failure is logged and
/// never fails the game itself; the next question of the day reports the full state again.
/// </summary>
public sealed partial class StatisticsReporter(IStatisticsApi statistics, ILogger<StatisticsReporter> logger)
{
    public static PlayerResultDto ResultOf(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);

        return new PlayerResultDto(session.PlayerId, session.PuzzleDate, session.Status == GameStatus.Solved, session.Questions.Count);
    }

    public async Task ReportAsync(GameSession session, CancellationToken cancellationToken)
    {
        try
        {
            await statistics.RecordResultAsync(ResultOf(session), cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogReportFailed(exception, session.PlayerId, session.PuzzleDate);
        }
    }

    public async Task ReportMergeAsync(
        Guid anonymousPlayerId, Guid userId, IReadOnlyList<GameSession> moved, CancellationToken cancellationToken)
    {
        try
        {
            await statistics.MergePlayerAsync(anonymousPlayerId, userId, moved.Select(ResultOf).ToList(), cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogMergeReportFailed(exception, userId);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Could not report the game of player {PlayerId} on {Date} to statistics")]
    private partial void LogReportFailed(Exception exception, Guid playerId, DateOnly date);

    [LoggerMessage(Level = LogLevel.Error, Message = "Could not report merged games of user {UserId} to statistics")]
    private partial void LogMergeReportFailed(Exception exception, Guid userId);
}
