using GuessWho.Catalog.Application.Abstractions;
using GuessWho.Catalog.Application.Imports;
using GuessWho.Catalog.Infrastructure.Summaries;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GuessWho.Catalog.Infrastructure.Imports;

/// <summary>
/// Runs the stored import jobs in the background. On startup it queues again the jobs a stopped process left
/// running, picks up every queued job and (with <c>Catalog:Summarizer:BackfillOnStartup</c>) queues a summary for
/// each stored article without one. Then <see cref="ImportQueueOptions.Workers"/> loops take job ids from the
/// in-process channel, while a sweep re-reads the queued jobs from the database every
/// <see cref="ImportQueueOptions.SweepInterval"/>.
/// </summary>
internal sealed partial class ImportWorker(
    IServiceScopeFactory scopes,
    ChannelImportJobDispatcher dispatcher,
    ImportJobProcessor processor,
    IOptions<ImportQueueOptions> options,
    IOptions<KnowledgeSummarizerOptions> summarizerOptions,
    ILogger<ImportWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var workers = Math.Max(1, options.Value.Workers);
        var loops = Enumerable.Range(0, workers)
            .Select(_ => ConsumeAsync(stoppingToken))
            .Append(SweepAsync(stoppingToken));

        try
        {
            await Task.WhenAll(loops);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Shutting down; jobs still running are queued again on the next start.
        }
    }

    private async Task ConsumeAsync(CancellationToken stoppingToken)
    {
        await foreach (var jobId in dispatcher.ReadAllAsync(stoppingToken))
        {
            try
            {
                await processor.ProcessAsync(jobId, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                throw;
            }
#pragma warning disable CA1031 // e.g. the database is briefly unreachable: the job stays stored, the sweep retries it.
            catch (Exception exception)
#pragma warning restore CA1031
            {
                LogProcessingFailed(exception, jobId);
            }
        }
    }

    /// <summary>Recovers once (retrying until the database answers), then hands queued jobs over periodically.</summary>
    private async Task SweepAsync(CancellationToken stoppingToken)
    {
        var recovered = false;
        while (true)
        {
            try
            {
                if (!recovered)
                {
                    await RecoverAsync(stoppingToken);
                    recovered = true;
                }
                else
                {
                    await DispatchQueuedAsync(stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                throw;
            }
#pragma warning disable CA1031 // Try again at the next sweep.
            catch (Exception exception)
#pragma warning restore CA1031
            {
                LogSweepFailed(exception);
            }

            await Task.Delay(options.Value.SweepInterval, stoppingToken);
        }
    }

    private async Task RecoverAsync(CancellationToken cancellationToken)
    {
        await using (var scope = scopes.CreateAsyncScope())
        {
            var requeued = await scope.ServiceProvider.GetRequiredService<IImportJobRepository>()
                .RequeueRunningAsync(cancellationToken);
            if (requeued > 0)
            {
                LogRequeued(requeued);
            }
        }

        var queued = await DispatchQueuedAsync(cancellationToken);
        if (queued > 0)
        {
            LogResumed(queued);
        }

        if (summarizerOptions.Value.BackfillOnStartup)
        {
            await using var scope = scopes.CreateAsyncScope();
            var missing = await scope.ServiceProvider.GetRequiredService<PersonImportScheduler>()
                .ScheduleMissingSummariesAsync(cancellationToken);
            if (missing > 0)
            {
                LogBackfillQueued(missing);
            }
        }
    }

    private async Task<int> DispatchQueuedAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var queued = await scope.ServiceProvider.GetRequiredService<IImportJobRepository>()
            .ListQueuedIdsAsync(cancellationToken);
        foreach (var jobId in queued)
        {
            dispatcher.Dispatch(jobId);
        }

        return queued.Count;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Queued {Count} import jobs again that were running when the app stopped")]
    private partial void LogRequeued(int count);

    [LoggerMessage(Level = LogLevel.Information, Message = "Resuming {Count} queued import jobs")]
    private partial void LogResumed(int count);

    [LoggerMessage(Level = LogLevel.Information, Message = "Queued the missing knowledge summaries of {Count} people")]
    private partial void LogBackfillQueued(int count);

    [LoggerMessage(Level = LogLevel.Error, Message = "Processing import job {JobId} failed; it stays stored and is retried")]
    private partial void LogProcessingFailed(Exception exception, Guid jobId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Reading the queued import jobs failed; trying again later")]
    private partial void LogSweepFailed(Exception exception);
}
