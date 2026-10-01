using GuessWho.Statistics.Contracts;
using GuessWho.Statistics.Domain;

namespace GuessWho.Statistics.Application;

public sealed class StatisticsApi(IPlayerResultStore store) : IStatisticsApi
{
    public Task RecordResultAsync(PlayerResultDto result, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(result);

        return store.RecordAsync(ToDomain(result), cancellationToken);
    }

    public Task MergePlayerAsync(
        Guid anonymousPlayerId,
        Guid userId,
        IReadOnlyList<PlayerResultDto> userResults,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(userResults);
        if (userResults.Any(r => r.PlayerId != userId))
        {
            throw new ArgumentException("Merged results must belong to the user.", nameof(userResults));
        }

        return store.MergeAsync(anonymousPlayerId, userResults.Select(ToDomain).ToList(), cancellationToken);
    }

    private static PlayerDailyResult ToDomain(PlayerResultDto dto) =>
        new(dto.PlayerId, dto.Date, dto.Solved, dto.QuestionCount);
}
