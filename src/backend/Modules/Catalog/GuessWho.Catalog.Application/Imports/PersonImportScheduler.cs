using GuessWho.Catalog.Application.Abstractions;
using GuessWho.Catalog.Domain.Imports;
using GuessWho.SharedKernel;
using Microsoft.Extensions.Logging;

namespace GuessWho.Catalog.Application.Imports;

/// <summary>
/// Stores background import jobs and hands them to the workers. A job is saved together with the caller's other
/// pending changes (such as a new person) in one transaction, and queued only after that commit.
/// </summary>
public sealed partial class PersonImportScheduler(
    IImportJobRepository jobs,
    IPersonRepository persons,
    ICatalogUnitOfWork unitOfWork,
    IImportJobDispatcher dispatcher,
    ImportJobNotifier notifier,
    IClock clock,
    ILogger<PersonImportScheduler> logger)
{
    /// <summary>
    /// Saves all pending changes together with a job of <paramref name="kind"/> for the person, and queues it.
    /// A job that is still queued and would do the same work is reused instead of adding another.
    /// </summary>
    public async Task<ImportJobDetails> ScheduleAsync(Guid personId, ImportJobKind kind, CancellationToken cancellationToken)
    {
        var pending = await jobs.ListUnfinishedAsync(personId, cancellationToken);
        var existing = pending.FirstOrDefault(job => job.Covers(kind));
        if (existing is not null)
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
            return ImportJobDetails.From(existing);
        }

        var job = PersonImportJob.Create(personId, kind, clock.UtcNow);
        jobs.Add(job);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        var details = ImportJobDetails.From(job);
        dispatcher.Dispatch(job.Id);
        notifier.Publish(details);
        LogScheduled(job.Id, kind, personId);
        return details;
    }

    /// <summary>
    /// Queues a summary for every person whose article is stored but not summarized and who has no unfinished
    /// job: people imported before summaries existed, and those whose summary failed. Returns how many.
    /// </summary>
    public async Task<int> ScheduleMissingSummariesAsync(CancellationToken cancellationToken)
    {
        var busy = await jobs.GetPersonsWithUnfinishedJobsAsync(cancellationToken);
        var missing = (await persons.ListAsync(cancellationToken))
            .Where(p => p.Knowledge is not null && p.Summary is null && !busy.Contains(p.Id))
            .Select(p => p.Id)
            .ToList();

        foreach (var personId in missing)
        {
            await ScheduleAsync(personId, ImportJobKind.Summarize, cancellationToken);
        }

        return missing.Count;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Queued {Kind} job {JobId} for person {PersonId}")]
    private partial void LogScheduled(Guid jobId, ImportJobKind kind, Guid personId);
}
