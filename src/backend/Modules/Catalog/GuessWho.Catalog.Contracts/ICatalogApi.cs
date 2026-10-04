namespace GuessWho.Catalog.Contracts;

/// <summary>What the Catalog module offers to other modules (in-process calls).</summary>
public interface ICatalogApi
{
    /// <summary>
    /// The famous person of the given game day. A day without a schedule gets a person chosen and stored
    /// on first access. Returns <c>null</c> when no person is ready to be played.
    /// </summary>
    Task<PuzzleDto?> GetPuzzleAsync(DateOnly date, CancellationToken cancellationToken);

    /// <summary>
    /// The knowledge of a person as a compact JSON fact sheet summarizing their Wikipedia article, or <c>null</c>
    /// if it has not been created yet.
    /// </summary>
    Task<string?> GetPersonKnowledgeAsync(Guid personId, CancellationToken cancellationToken);

    /// <summary>Opens the face photo of a person, or returns <c>null</c> if there is none.</summary>
    Task<PersonImageContent?> OpenPersonImageAsync(Guid personId, CancellationToken cancellationToken);

    /// <summary>Display names and aliases of every person in the catalog.</summary>
    Task<IReadOnlyList<string>> GetAllPersonNamesAsync(CancellationToken cancellationToken);

    /// <summary>Size of the catalog and of the puzzle schedule ahead of <paramref name="today"/>.</summary>
    Task<CatalogSummaryDto> GetSummaryAsync(DateOnly today, CancellationToken cancellationToken);
}

/// <param name="Playable">Active people with imported knowledge.</param>
/// <param name="ScheduledAhead">Days after today that already have a person assigned.</param>
public sealed record CatalogSummaryDto(int People, int Playable, int ScheduledAhead);

/// <param name="Aliases">Alternative names that also count as a correct guess.</param>
public sealed record PuzzleDto(DateOnly Date, Guid PersonId, string DisplayName, IReadOnlyList<string> Aliases);

/// <summary>An open image stream; dispose it when done.</summary>
public sealed class PersonImageContent(Stream content, string contentType) : IAsyncDisposable
{
    public Stream Content { get; } = content;

    public string ContentType { get; } = contentType;

    public ValueTask DisposeAsync() => Content.DisposeAsync();
}
