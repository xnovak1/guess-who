namespace GuessWho.Catalog.Application.Abstractions;

/// <summary>
/// Hands stored import jobs to the background workers. Only the job id travels through the queue; the job itself
/// is in the database, so a job is never lost when the process stops before a worker picks it up.
/// </summary>
public interface IImportJobDispatcher
{
    /// <summary>Hands a job that is already saved to the workers. Never blocks; the same id twice is harmless.</summary>
    void Dispatch(Guid jobId);
}
