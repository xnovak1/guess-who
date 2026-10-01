using GuessWho.Catalog.Domain.Persons;
using GuessWho.Catalog.Domain.Puzzles;

namespace GuessWho.Catalog.Application.Abstractions;

public interface IPersonRepository
{
    Task<Person?> GetAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<Person>> ListAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<Guid>> GetPlayableIdsAsync(CancellationToken cancellationToken);

    void Add(Person person);

    void Remove(Person person);
}

public interface IDailyPuzzleRepository
{
    Task<DailyPuzzle?> GetAsync(DateOnly date, CancellationToken cancellationToken);

    Task<IReadOnlyList<DailyPuzzle>> ListAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken);

    /// <summary>The latest date each person has been (or is) scheduled for.</summary>
    Task<IReadOnlyDictionary<Guid, DateOnly>> GetLastUsedAsync(CancellationToken cancellationToken);

    Task<bool> IsPersonScheduledAsync(Guid personId, CancellationToken cancellationToken);

    void Add(DailyPuzzle puzzle);

    /// <summary>
    /// Stores the puzzle immediately. Returns <c>false</c> when a puzzle for that date already exists,
    /// e.g. because a concurrent request resolved the same day first.
    /// </summary>
    Task<bool> TryAddAndSaveAsync(DailyPuzzle puzzle, CancellationToken cancellationToken);
}

public interface ICatalogUnitOfWork
{
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
