using GuessWho.Catalog.Application.Abstractions;
using GuessWho.Catalog.Application.Caching;
using GuessWho.Catalog.Domain.Persons;
using GuessWho.Catalog.Domain.Puzzles;
using GuessWho.SharedKernel;

namespace GuessWho.Catalog.Application.Puzzles;

public sealed record ScheduledPuzzle(DateOnly Date, Guid PersonId, string DisplayName);

/// <summary>Resolves and schedules the famous person of each game day.</summary>
public sealed class DailyPuzzleService(
    IPersonRepository persons,
    IDailyPuzzleRepository puzzles,
    ICatalogUnitOfWork unitOfWork,
    CatalogCache cache,
    IClock clock)
{
    /// <summary>
    /// Returns the puzzle of a day. An unscheduled day gets a person chosen and stored, so the choice
    /// never changes afterwards, even if people are added or deactivated later.
    /// </summary>
    public async Task<Result<DailyPuzzle>> GetOrCreateAsync(DateOnly date, CancellationToken cancellationToken)
    {
        var existing = await puzzles.GetAsync(date, cancellationToken);
        if (existing is not null)
        {
            return existing;
        }

        var playable = await persons.GetPlayableIdsAsync(cancellationToken);
        var lastUsed = await puzzles.GetLastUsedAsync(cancellationToken);
        var chosen = DailyPuzzleResolver.Choose(date, playable, lastUsed);
        if (chosen.IsFailure)
        {
            return chosen.Error;
        }

        var person = await persons.GetAsync(chosen.Value, cancellationToken);
        var puzzle = DailyPuzzle.Create(date, person!);
        if (puzzle.IsFailure)
        {
            return puzzle.Error;
        }

        if (await puzzles.TryAddAndSaveAsync(puzzle.Value, cancellationToken))
        {
            return puzzle.Value;
        }

        // Another request resolved the same day first; everyone must get the same person.
        return (await puzzles.GetAsync(date, cancellationToken))!;
    }

    /// <summary>
    /// Assigns a person to a day. Past days are history; today can only be set before anyone has played it.
    /// </summary>
    public async Task<Result> ScheduleAsync(DateOnly date, Guid personId, CancellationToken cancellationToken)
    {
        var today = clock.Today;
        if (date < today)
        {
            return Result.Failure(PuzzleErrors.DateInPast);
        }

        var person = await persons.GetAsync(personId, cancellationToken);
        if (person is null)
        {
            return Result.Failure(PersonErrors.NotFound);
        }

        var existing = await puzzles.GetAsync(date, cancellationToken);
        if (existing is not null)
        {
            if (date == today)
            {
                return Result.Failure(PuzzleErrors.AlreadyStarted);
            }

            var reassigned = existing.Reassign(person);
            if (reassigned.IsFailure)
            {
                return reassigned;
            }
        }
        else
        {
            var created = DailyPuzzle.Create(date, person);
            if (created.IsFailure)
            {
                return Result.Failure(created.Error);
            }

            puzzles.Add(created.Value);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        await cache.InvalidatePuzzleAsync(date, cancellationToken);
        return Result.Success();
    }

    public async Task<IReadOnlyList<ScheduledPuzzle>> ListAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        var scheduled = await puzzles.ListAsync(from, to, cancellationToken);
        var names = (await persons.ListAsync(cancellationToken)).ToDictionary(p => p.Id, p => p.DisplayName);

        return scheduled
            .Select(p => new ScheduledPuzzle(p.Date, p.PersonId, names.GetValueOrDefault(p.PersonId, "?")))
            .ToList();
    }
}
