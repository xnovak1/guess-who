using GuessWho.Catalog.Domain.Persons;
using GuessWho.Catalog.Domain.Puzzles;

namespace GuessWho.Catalog.UnitTests.Domain;

public class DailyPuzzleTests
{
    private static readonly DateOnly Date = new(2026, 10, 1);

    private static Person PlayablePerson()
    {
        var person = Person.Create("Marie Curie", [], WikipediaArticle.Create("en", "Marie_Curie").Value).Value;
        person.AttachKnowledge("k", 1, 10, DateTimeOffset.UnixEpoch);
        person.AttachSummary(new PersonKnowledgeSummary("s", 1, 10, DateTimeOffset.UnixEpoch));
        return person;
    }

    [Fact]
    public void Create_ForPlayablePerson_AssignsPersonToDate()
    {
        var person = PlayablePerson();

        var puzzle = DailyPuzzle.Create(Date, person);

        puzzle.IsSuccess.ShouldBeTrue();
        puzzle.Value.Date.ShouldBe(Date);
        puzzle.Value.PersonId.ShouldBe(person.Id);
    }

    [Fact]
    public void Create_ForUnplayablePerson_Fails()
    {
        var person = PlayablePerson();
        person.Deactivate();

        DailyPuzzle.Create(Date, person).Error.ShouldBe(PuzzleErrors.PersonNotPlayable);
    }

    [Fact]
    public void Reassign_ChangesPersonWhenPlayable()
    {
        var puzzle = DailyPuzzle.Create(Date, PlayablePerson()).Value;
        var other = PlayablePerson();

        puzzle.Reassign(other).IsSuccess.ShouldBeTrue();

        puzzle.PersonId.ShouldBe(other.Id);
    }

    [Fact]
    public void Reassign_ToUnplayablePerson_FailsAndKeepsPerson()
    {
        var original = PlayablePerson();
        var puzzle = DailyPuzzle.Create(Date, original).Value;
        var other = PlayablePerson();
        other.Deactivate();

        puzzle.Reassign(other).Error.ShouldBe(PuzzleErrors.PersonNotPlayable);
        puzzle.PersonId.ShouldBe(original.Id);
    }
}
