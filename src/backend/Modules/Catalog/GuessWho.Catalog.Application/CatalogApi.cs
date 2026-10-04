using GuessWho.Catalog.Application.Abstractions;
using GuessWho.Catalog.Application.Persons;
using GuessWho.Catalog.Application.Puzzles;
using GuessWho.Catalog.Contracts;

namespace GuessWho.Catalog.Application;

/// <summary>Implementation of the Catalog contract used by other modules.</summary>
public sealed class CatalogApi(
    IPersonRepository persons,
    IDailyPuzzleRepository schedule,
    DailyPuzzleService puzzles,
    IObjectStore storage) : ICatalogApi
{
    public async Task<PuzzleDto?> GetPuzzleAsync(DateOnly date, CancellationToken cancellationToken)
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

    public async Task<string?> GetPersonKnowledgeAsync(Guid personId, CancellationToken cancellationToken)
    {
        var person = await persons.GetAsync(personId, cancellationToken);
        return person is null ? null : await KnowledgeReader.ReadSummaryAsync(storage, person, cancellationToken);
    }

    public async Task<PersonImageContent?> OpenPersonImageAsync(Guid personId, CancellationToken cancellationToken)
    {
        var person = await persons.GetAsync(personId, cancellationToken);
        if (person?.Image is null)
        {
            return null;
        }

        var stored = await storage.GetAsync(person.Image.ObjectKey, cancellationToken);
        return stored is null ? null : new PersonImageContent(stored.Content, person.Image.ContentType);
    }

    public async Task<IReadOnlyList<string>> GetAllPersonNamesAsync(CancellationToken cancellationToken) =>
        (await persons.ListAsync(cancellationToken)).SelectMany(p => p.AllNames).ToList();

    public async Task<CatalogSummaryDto> GetSummaryAsync(DateOnly today, CancellationToken cancellationToken)
    {
        var all = await persons.ListAsync(cancellationToken);
        var ahead = await schedule.ListAsync(today.AddDays(1), DateOnly.MaxValue, cancellationToken);
        return new CatalogSummaryDto(all.Count, all.Count(p => p.IsPlayable), ahead.Count);
    }
}
