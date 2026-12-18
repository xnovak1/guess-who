using GuessWho.Catalog.Domain.Imports;

namespace GuessWho.Catalog.Application.Abstractions;

/// <summary>The stored background import jobs (<c>catalog.person_import_jobs</c>).</summary>
public interface IImportJobRepository
{
    Task<PersonImportJob?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>The person's most recently created job, finished or not.</summary>
    Task<PersonImportJob?> GetLatestAsync(Guid personId, CancellationToken cancellationToken);

    /// <summary>The person's queued and running jobs, oldest first.</summary>
    Task<IReadOnlyList<PersonImportJob>> ListUnfinishedAsync(Guid personId, CancellationToken cancellationToken);

    /// <summary>Ids of every queued job, oldest first.</summary>
    Task<IReadOnlyList<Guid>> ListQueuedIdsAsync(CancellationToken cancellationToken);

    /// <summary>People with at least one queued or running job.</summary>
    Task<IReadOnlySet<Guid>> GetPersonsWithUnfinishedJobsAsync(CancellationToken cancellationToken);

    void Add(PersonImportJob job);

    /// <summary>
    /// Moves a queued job to running in one atomic statement, saved at once, so two workers never run the same
    /// job. Returns <c>false</c> when the job is gone or no longer queued.
    /// </summary>
    Task<bool> TryClaimAsync(Guid id, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Queues again every job left running by a process that stopped; returns how many.</summary>
    Task<int> RequeueRunningAsync(CancellationToken cancellationToken);
}
