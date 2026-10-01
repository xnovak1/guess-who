using GuessWho.Catalog.Application.Puzzles;
using GuessWho.Catalog.Domain.Persons;
using GuessWho.Catalog.Domain.Puzzles;

namespace GuessWho.Catalog.UnitTests.Application;

public class DailyPuzzleServiceTests
{
    private readonly CatalogTestContext _context = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task GetOrCreate_ReturnsScheduledPuzzle()
    {
        var person = _context.AddPerson();
        _context.AddPerson("Isaac Newton");
        _context.Puzzles.Add(DailyPuzzle.Create(_context.Today, person).Value);

        var result = await _context.PuzzleService.GetOrCreateAsync(_context.Today, Ct);

        result.Value.PersonId.ShouldBe(person.Id);
    }

    [Fact]
    public async Task GetOrCreate_WithoutSchedule_ResolvesPlayablePersonAndPersistsIt()
    {
        var playable = _context.AddPerson();
        _context.AddPerson("Not Ready", playable: false);

        var result = await _context.PuzzleService.GetOrCreateAsync(_context.Today, Ct);

        result.Value.PersonId.ShouldBe(playable.Id);
        _context.Puzzles.Items.ShouldHaveSingleItem().Date.ShouldBe(_context.Today);
    }

    [Fact]
    public async Task GetOrCreate_PrefersPeopleNotUsedBefore()
    {
        var used = _context.AddPerson("Used");
        var fresh = _context.AddPerson("Fresh");
        _context.Puzzles.Add(DailyPuzzle.Create(_context.Today.AddDays(-1), used).Value);

        var result = await _context.PuzzleService.GetOrCreateAsync(_context.Today, Ct);

        result.Value.PersonId.ShouldBe(fresh.Id);
    }

    [Fact]
    public async Task GetOrCreate_WithoutPlayablePeople_Fails()
    {
        _context.AddPerson(playable: false);

        var result = await _context.PuzzleService.GetOrCreateAsync(_context.Today, Ct);

        result.Error.ShouldBe(PuzzleErrors.NoPlayablePeople);
    }

    [Fact]
    public async Task GetOrCreate_WhenAnotherRequestWins_ReturnsTheStoredPuzzle()
    {
        _context.AddPerson("A");
        var winner = _context.AddPerson("B");
        _context.Puzzles.ConcurrentWinner = DailyPuzzle.Create(_context.Today, winner).Value;

        var result = await _context.PuzzleService.GetOrCreateAsync(_context.Today, Ct);

        result.Value.PersonId.ShouldBe(winner.Id);
        _context.Puzzles.Items.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Schedule_FutureDate_CreatesOrReassigns()
    {
        var first = _context.AddPerson("First");
        var second = _context.AddPerson("Second");
        var tomorrow = _context.Today.AddDays(1);

        (await _context.PuzzleService.ScheduleAsync(tomorrow, first.Id, Ct)).IsSuccess.ShouldBeTrue();
        (await _context.PuzzleService.ScheduleAsync(tomorrow, second.Id, Ct)).IsSuccess.ShouldBeTrue();

        _context.Puzzles.Items.ShouldHaveSingleItem().PersonId.ShouldBe(second.Id);
        _context.UnitOfWork.SaveCount.ShouldBe(2);
    }

    [Fact]
    public async Task Schedule_Today_IsAllowedOnlyBeforeThePuzzleExists()
    {
        var first = _context.AddPerson("First");
        var second = _context.AddPerson("Second");

        (await _context.PuzzleService.ScheduleAsync(_context.Today, first.Id, Ct)).IsSuccess.ShouldBeTrue();
        (await _context.PuzzleService.ScheduleAsync(_context.Today, second.Id, Ct)).Error.ShouldBe(PuzzleErrors.AlreadyStarted);
    }

    [Fact]
    public async Task Schedule_PastDate_IsRejected()
    {
        var person = _context.AddPerson();

        (await _context.PuzzleService.ScheduleAsync(_context.Today.AddDays(-1), person.Id, Ct))
            .Error.ShouldBe(PuzzleErrors.DateInPast);
    }

    [Fact]
    public async Task Schedule_UnknownOrUnplayablePerson_IsRejected()
    {
        var unplayable = _context.AddPerson(playable: false);
        var tomorrow = _context.Today.AddDays(1);

        (await _context.PuzzleService.ScheduleAsync(tomorrow, Guid.NewGuid(), Ct)).Error.ShouldBe(PersonErrors.NotFound);
        (await _context.PuzzleService.ScheduleAsync(tomorrow, unplayable.Id, Ct)).Error.ShouldBe(PuzzleErrors.PersonNotPlayable);
    }

    [Fact]
    public async Task List_ReturnsScheduledPuzzlesWithNamesInRange()
    {
        var person = _context.AddPerson();
        _context.Puzzles.Add(DailyPuzzle.Create(_context.Today, person).Value);
        _context.Puzzles.Add(DailyPuzzle.Create(_context.Today.AddDays(10), person).Value);

        var list = await _context.PuzzleService.ListAsync(_context.Today, _context.Today.AddDays(7), Ct);

        list.ShouldHaveSingleItem().ShouldBe(new ScheduledPuzzle(_context.Today, person.Id, "Marie Curie"));
    }
}
