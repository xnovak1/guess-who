using GuessWho.Catalog.Application.Abstractions;
using GuessWho.Catalog.Application.Persons;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GuessWho.Catalog.Infrastructure.Summaries;

/// <summary>
/// On startup, creates the summaries of people whose article is stored but not summarized: people imported
/// before summaries existed, and those whose summary failed. Uses the stored articles, not Wikipedia.
/// Runs in the background so startup is not delayed.
/// </summary>
internal sealed partial class KnowledgeSummaryBackfill(
    IServiceProvider services,
    IOptions<KnowledgeSummarizerOptions> options,
    ILogger<KnowledgeSummaryBackfill> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.BackfillOnStartup)
        {
            return;
        }

        List<Guid> pending;
        await using (var scope = services.CreateAsyncScope())
        {
            pending = (await scope.ServiceProvider.GetRequiredService<IPersonRepository>().ListAsync(stoppingToken))
                .Where(p => p.Knowledge is not null && p.Summary is null)
                .Select(p => p.Id)
                .ToList();
        }

        if (pending.Count == 0)
        {
            return;
        }

        LogBackfillStarted(pending.Count);
        int created = 0, failed = 0;
        foreach (var personId in pending)
        {
            stoppingToken.ThrowIfCancellationRequested();
            try
            {
                await using var scope = services.CreateAsyncScope();
                var result = await scope.ServiceProvider.GetRequiredService<PersonKnowledgeImporter>()
                    .SummarizeAsync(personId, stoppingToken);
                if (result.IsSuccess)
                {
                    created++;
                }
                else
                {
                    failed++;
                }
            }
#pragma warning disable CA1031 // One broken person must not stop the others.
            catch (Exception exception) when (exception is not OperationCanceledException)
#pragma warning restore CA1031
            {
                failed++;
                LogPersonFailed(exception, personId);
            }
        }

        LogBackfillFinished(created, failed);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Creating missing knowledge summaries of {Count} people")]
    private partial void LogBackfillStarted(int count);

    [LoggerMessage(Level = LogLevel.Information, Message = "Knowledge summary backfill finished: {Created} created, {Failed} failed")]
    private partial void LogBackfillFinished(int created, int failed);

    [LoggerMessage(Level = LogLevel.Error, Message = "Summarizing the knowledge of person {PersonId} failed")]
    private partial void LogPersonFailed(Exception exception, Guid personId);
}
