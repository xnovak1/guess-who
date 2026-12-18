using GuessWho.Catalog.Application.Abstractions;
using GuessWho.Catalog.Application.Persons;
using GuessWho.Catalog.Domain.Imports;
using GuessWho.SharedKernel;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GuessWho.Catalog.Application.Imports;

/// <summary>
/// Runs one stored import job: claims it, does the work with <see cref="PersonKnowledgeImporter"/> and records
/// the outcome. Each step that writes uses a scope of its own, so a failed import never leaves half-saved changes
/// behind that would be saved together with the job's outcome.
/// </summary>
public sealed partial class ImportJobProcessor(
    IServiceScopeFactory scopes,
    ImportJobNotifier notifier,
    IClock clock,
    ILogger<ImportJobProcessor> logger)
{
    public static readonly Error Unexpected = Error.Unexpected(
        "import.unexpected", "The import stopped with an unexpected error; see the backend log.");

    /// <summary>
    /// Runs the job unless another worker has it or it no longer waits (finished, or its person was deleted).
    /// When <paramref name="cancellationToken"/> stops the work, the job stays running and is queued again on the
    /// next startup.
    /// </summary>
    public async Task ProcessAsync(Guid jobId, CancellationToken cancellationToken)
    {
        PersonImportJob? job;
        await using (var scope = scopes.CreateAsyncScope())
        {
            var jobs = scope.ServiceProvider.GetRequiredService<IImportJobRepository>();
            if (!await jobs.TryClaimAsync(jobId, clock.UtcNow, cancellationToken))
            {
                return;
            }

            job = await jobs.GetAsync(jobId, cancellationToken);
        }

        if (job is null)
        {
            return;
        }

        notifier.Publish(ImportJobDetails.From(job));
        LogStarted(job.Id, job.Kind, job.PersonId, job.Attempts);

        Error? error;
        try
        {
            error = await RunAsync(job, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            LogInterrupted(job.Id);
            throw;
        }
#pragma warning disable CA1031 // A broken job must fail on its own, not stop the worker.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            LogCrashed(exception, job.Id);
            error = Unexpected;
        }

        await CompleteAsync(job.Id, error, cancellationToken);
    }

    private async Task<Error?> RunAsync(PersonImportJob job, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var importer = scope.ServiceProvider.GetRequiredService<PersonKnowledgeImporter>();

        if (job.Kind == ImportJobKind.Summarize)
        {
            var summary = await importer.SummarizeAsync(job.PersonId, cancellationToken);
            return summary.IsFailure ? summary.Error : null;
        }

        // The article is stored even when its summary fails; the job still failed, since the person is not playable.
        var import = await importer.ImportAsync(job.PersonId, cancellationToken);
        return import.IsFailure ? import.Error : import.Value.SummaryError;
    }

    private async Task CompleteAsync(Guid jobId, Error? error, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var jobs = scope.ServiceProvider.GetRequiredService<IImportJobRepository>();

        // Gone when the person was deleted while the job ran.
        var job = await jobs.GetAsync(jobId, cancellationToken);
        if (job is null)
        {
            return;
        }

        if (error is null)
        {
            job.Succeed(clock.UtcNow);
            LogSucceeded(job.Id);
        }
        else
        {
            job.Fail(error, clock.UtcNow);
            LogFailed(job.Id, error.Code);
        }

        await scope.ServiceProvider.GetRequiredService<ICatalogUnitOfWork>().SaveChangesAsync(cancellationToken);
        notifier.Publish(ImportJobDetails.From(job));
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Started {Kind} job {JobId} for person {PersonId} (attempt {Attempt})")]
    private partial void LogStarted(Guid jobId, ImportJobKind kind, Guid personId, int attempt);

    [LoggerMessage(Level = LogLevel.Information, Message = "Import job {JobId} succeeded")]
    private partial void LogSucceeded(Guid jobId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Import job {JobId} failed: {ErrorCode}")]
    private partial void LogFailed(Guid jobId, string errorCode);

    [LoggerMessage(Level = LogLevel.Error, Message = "Import job {JobId} crashed")]
    private partial void LogCrashed(Exception exception, Guid jobId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Import job {JobId} interrupted by shutdown; it runs again after the next start")]
    private partial void LogInterrupted(Guid jobId);
}
