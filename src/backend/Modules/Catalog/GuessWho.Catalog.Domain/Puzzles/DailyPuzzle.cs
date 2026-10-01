using GuessWho.Catalog.Domain.Persons;
using GuessWho.SharedKernel;

namespace GuessWho.Catalog.Domain.Puzzles;

/// <summary>The famous person assigned to one game day (UTC date). Everyone plays the same puzzle that day.</summary>
public sealed class DailyPuzzle : Entity<DateOnly>
{
    private DailyPuzzle(DateOnly date, Guid personId)
        : base(date)
    {
        PersonId = personId;
    }

    // Used by EF Core.
    private DailyPuzzle()
        : base(default)
    {
    }

    public DateOnly Date => Id;

    public Guid PersonId { get; private set; }

    public static Result<DailyPuzzle> Create(DateOnly date, Person person)
    {
        ArgumentNullException.ThrowIfNull(person);

        return person.IsPlayable
            ? new DailyPuzzle(date, person.Id)
            : PuzzleErrors.PersonNotPlayable;
    }

    public Result Reassign(Person person)
    {
        ArgumentNullException.ThrowIfNull(person);

        if (!person.IsPlayable)
        {
            return Result.Failure(PuzzleErrors.PersonNotPlayable);
        }

        PersonId = person.Id;
        return Result.Success();
    }
}
