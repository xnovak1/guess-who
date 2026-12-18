using GuessWho.Catalog.Domain.Imports;

namespace GuessWho.Catalog.Application.Imports;

/// <summary>A background import job as admins see it; also the payload of the import status events.</summary>
/// <param name="Error">Why the job failed; <c>null</c> unless <see cref="Status"/> is <see cref="ImportJobStatus.Failed"/>.</param>
public sealed record ImportJobDetails(
    Guid Id,
    Guid PersonId,
    ImportJobKind Kind,
    ImportJobStatus Status,
    int Attempts,
    ImportJobError? Error,
    DateTimeOffset CreatedAt,
    DateTimeOffset? StartedAt,
    DateTimeOffset? FinishedAt)
{
    public static ImportJobDetails From(PersonImportJob job)
    {
        ArgumentNullException.ThrowIfNull(job);

        return new ImportJobDetails(
            job.Id,
            job.PersonId,
            job.Kind,
            job.Status,
            job.Attempts,
            job.ErrorCode is null ? null : new ImportJobError(job.ErrorCode, job.ErrorDescription ?? string.Empty),
            job.CreatedAt,
            job.StartedAt,
            job.FinishedAt);
    }
}

public sealed record ImportJobError(string Code, string Description);
