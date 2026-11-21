using GuessWho.Catalog.Application.Abstractions;
using GuessWho.Catalog.Domain.Persons;
using Microsoft.Extensions.Logging;

namespace GuessWho.Catalog.Infrastructure.Storage;

/// <summary>
/// One-time move of the catalog's objects from the old S3 bucket into PostgreSQL. Copies every knowledge text,
/// summary and photo a person refers to that PostgreSQL does not have yet, under the same key, so the persons'
/// metadata stays valid. Idempotent, and it never deletes anything from the bucket.
/// </summary>
internal sealed partial class S3ObjectImport(ILogger<S3ObjectImport> logger)
{
    public async Task<S3ImportResult> RunAsync(
        IReadOnlyCollection<Person> persons, IObjectStore source, IObjectStore target, CancellationToken cancellationToken)
    {
        var keys = persons
            .SelectMany(p => new[] { p.Knowledge?.ObjectKey, p.Summary?.ObjectKey, p.Image?.ObjectKey })
            .OfType<string>()
            .Distinct(StringComparer.Ordinal)
            .ToList();
        LogStarted(keys.Count, persons.Count);

        int copied = 0, present = 0, missing = 0;
        long bytes = 0;
        foreach (var key in keys)
        {
            await using (var existing = await target.GetAsync(key, cancellationToken))
            {
                if (existing is not null)
                {
                    present++;
                    continue;
                }
            }

            await using var stored = await source.GetAsync(key, cancellationToken);
            if (stored is null)
            {
                missing++;
                LogMissing(key);
                continue;
            }

            using var buffer = new MemoryStream();
            await stored.Content.CopyToAsync(buffer, cancellationToken);
            buffer.Position = 0;
            await target.PutAsync(key, buffer, stored.ContentType, cancellationToken);
            copied++;
            bytes += buffer.Length;
        }

        LogFinished(copied, bytes, present, missing);
        return new S3ImportResult(copied, present, missing);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "S3 import: checking {KeyCount} objects of {PersonCount} people")]
    private partial void LogStarted(int keyCount, int personCount);

    [LoggerMessage(Level = LogLevel.Warning, Message = "S3 import: object {ObjectKey} is not in the bucket")]
    private partial void LogMissing(string objectKey);

    [LoggerMessage(Level = LogLevel.Information, Message = "S3 import finished: {Copied} objects copied ({Bytes} bytes), {Present} already in PostgreSQL, {Missing} missing in the bucket")]
    private partial void LogFinished(int copied, long bytes, int present, int missing);
}

internal sealed record S3ImportResult(int Copied, int AlreadyPresent, int Missing);
