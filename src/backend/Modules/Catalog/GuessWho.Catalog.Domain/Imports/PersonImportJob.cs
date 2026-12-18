using GuessWho.SharedKernel;

namespace GuessWho.Catalog.Domain.Imports;

/// <summary>What a background import job does.</summary>
public enum ImportJobKind
{
    /// <summary>Downloads the Wikipedia article (and the lead photo of a person without one), then summarizes it.</summary>
    Import,

    /// <summary>Summarizes the article already in storage again, without contacting Wikipedia.</summary>
    Summarize,
}

/// <summary>Where a background import job stands. Queued and Running jobs are unfinished.</summary>
public enum ImportJobStatus
{
    Queued,
    Running,
    Succeeded,
    Failed,
}

/// <summary>
/// A unit of slow work for one person (downloading and summarizing their article), stored so it survives restarts.
/// A job runs at most once at a time: a worker claims it by moving it from <see cref="ImportJobStatus.Queued"/>
/// to <see cref="ImportJobStatus.Running"/>; a job still running when the app stops is queued again on startup.
/// </summary>
public sealed class PersonImportJob : Entity<Guid>
{
    public const int MaxErrorCodeLength = 100;
    public const int MaxErrorDescriptionLength = 1000;

    private PersonImportJob(Guid id, Guid personId, ImportJobKind kind, DateTimeOffset createdAt)
        : base(id)
    {
        PersonId = personId;
        Kind = kind;
        Status = ImportJobStatus.Queued;
        CreatedAt = createdAt;
    }

    // Used by EF Core.
    private PersonImportJob()
        : base(Guid.Empty)
    {
    }

    public Guid PersonId { get; private set; }

    public ImportJobKind Kind { get; private set; }

    public ImportJobStatus Status { get; private set; }

    /// <summary>How often a worker has started the job; more than one after a restart interrupted it.</summary>
    public int Attempts { get; private set; }

    public string? ErrorCode { get; private set; }

    public string? ErrorDescription { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? StartedAt { get; private set; }

    public DateTimeOffset? FinishedAt { get; private set; }

    public bool IsFinished => Status is ImportJobStatus.Succeeded or ImportJobStatus.Failed;

    public static PersonImportJob Create(Guid personId, ImportJobKind kind, DateTimeOffset now) =>
        new(Guid.CreateVersion7(now), personId, kind, now);

    /// <summary>Whether a request for <paramref name="kind"/> work is already covered by this job before it starts.</summary>
    /// <remarks>An import summarizes too, so a queued import covers a summary; a running job covers nothing,
    /// because it may already have read what the new request wants changed.</remarks>
    public bool Covers(ImportJobKind kind) =>
        Status == ImportJobStatus.Queued && (Kind == kind || Kind == ImportJobKind.Import);

    public void Start(DateTimeOffset now)
    {
        if (Status != ImportJobStatus.Queued)
        {
            throw new InvalidOperationException($"Only a queued job can start; this one is {Status}.");
        }

        Status = ImportJobStatus.Running;
        Attempts++;
        StartedAt = now;
    }

    /// <summary>Queues a job again whose run was interrupted (the process stopped while it ran).</summary>
    public void Requeue()
    {
        if (Status != ImportJobStatus.Running)
        {
            throw new InvalidOperationException($"Only a running job can be queued again; this one is {Status}.");
        }

        Status = ImportJobStatus.Queued;
        StartedAt = null;
    }

    public void Succeed(DateTimeOffset now) => Finish(ImportJobStatus.Succeeded, null, now);

    public void Fail(Error error, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(error);
        Finish(ImportJobStatus.Failed, error, now);
    }

    private void Finish(ImportJobStatus status, Error? error, DateTimeOffset now)
    {
        if (Status != ImportJobStatus.Running)
        {
            throw new InvalidOperationException($"Only a running job can finish; this one is {Status}.");
        }

        Status = status;
        ErrorCode = Truncate(error?.Code, MaxErrorCodeLength);
        ErrorDescription = Truncate(error?.Description, MaxErrorDescriptionLength);
        FinishedAt = now;
    }

    private static string? Truncate(string? value, int length) =>
        value is null || value.Length <= length ? value : value[..length];
}
