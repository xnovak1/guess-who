namespace GuessWho.Catalog.Infrastructure.Persistence;

/// <summary>
/// A knowledge text, knowledge summary or photo of a person (<c>catalog.stored_objects</c>). The key is the one
/// <c>persons.*_object_key</c> refers to.
/// </summary>
internal sealed class StoredObjectRecord
{
    public required string Key { get; init; }

    public Guid PersonId { get; init; }

    public required byte[] Content { get; init; }

    public required string ContentType { get; init; }

    public int SizeBytes { get; init; }

    public DateTimeOffset UpdatedAt { get; init; }
}
