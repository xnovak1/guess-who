using GuessWho.Catalog.Application.Abstractions;
using GuessWho.Catalog.Application.Caching;
using GuessWho.Catalog.Application.Persons;
using GuessWho.Catalog.Application.Puzzles;
using GuessWho.Catalog.Contracts;

namespace GuessWho.Catalog.Application;

/// <summary>Implementation of the Catalog contract used by other modules.</summary>
/// <remarks>
/// The game reads the same puzzle, summary and photo for every player and question of a day, so these come from
/// <see cref="CatalogCache"/>.
/// </remarks>
public sealed class CatalogApi(
    IPersonRepository persons,
    IDailyPuzzleRepository schedule,
    DailyPuzzleService puzzles,
    IObjectStore storage,
    CatalogCache cache) : ICatalogApi
{
    public async Task<PuzzleDto?> GetPuzzleAsync(DateOnly date, CancellationToken cancellationToken) =>
        await cache.GetPuzzleAsync(date, token => LoadPuzzleAsync(date, token), cancellationToken);

    public async Task<string?> GetPersonKnowledgeAsync(Guid personId, CancellationToken cancellationToken) =>
        await cache.GetSummaryAsync(personId, token => LoadSummaryAsync(personId, token), cancellationToken);

    public async Task<PersonImageContent?> OpenPersonImageAsync(Guid personId, CancellationToken cancellationToken)
    {
        var image = await cache.GetImageAsync(personId, token => LoadImageAsync(personId, token), cancellationToken);
        return image is null
            ? null
            : new PersonImageContent(new MemoryStream(image.Content, writable: false), image.ContentType);
    }

    public async Task<CatalogSummaryDto> GetSummaryAsync(DateOnly today, CancellationToken cancellationToken)
    {
        var all = await persons.ListAsync(cancellationToken);
        var ahead = await schedule.ListAsync(today.AddDays(1), DateOnly.MaxValue, cancellationToken);
        return new CatalogSummaryDto(all.Count, all.Count(p => p.IsPlayable), ahead.Count);
    }

    private async ValueTask<PuzzleDto?> LoadPuzzleAsync(DateOnly date, CancellationToken cancellationToken)
    {
        var puzzle = await puzzles.GetOrCreateAsync(date, cancellationToken);
        if (puzzle.IsFailure)
        {
            return null;
        }

        var person = await persons.GetAsync(puzzle.Value.PersonId, cancellationToken);
        return person is null
            ? null
            : new PuzzleDto(puzzle.Value.Date, person.Id, person.DisplayName, person.Aliases);
    }

    private async ValueTask<string?> LoadSummaryAsync(Guid personId, CancellationToken cancellationToken)
    {
        var person = await persons.GetAsync(personId, cancellationToken);
        return person is null ? null : await KnowledgeReader.ReadSummaryAsync(storage, person, cancellationToken);
    }

    private async ValueTask<CachedImage?> LoadImageAsync(Guid personId, CancellationToken cancellationToken)
    {
        var person = await persons.GetAsync(personId, cancellationToken);
        if (person?.Image is null)
        {
            return null;
        }

        await using var stored = await storage.GetAsync(person.Image.ObjectKey, cancellationToken);
        if (stored is null)
        {
            return null;
        }

        using var buffer = new MemoryStream();
        await stored.Content.CopyToAsync(buffer, cancellationToken);
        return new CachedImage(buffer.ToArray(), person.Image.ContentType);
    }
}
