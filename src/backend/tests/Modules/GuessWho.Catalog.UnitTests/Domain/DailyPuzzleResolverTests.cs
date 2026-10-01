using GuessWho.Catalog.Domain.Puzzles;

namespace GuessWho.Catalog.UnitTests.Domain;

public class DailyPuzzleResolverTests
{
    private static readonly DateOnly Date = new(2026, 10, 1);

    private static readonly Guid[] People = Enumerable.Range(1, 10)
        .Select(i => new Guid($"00000000-0000-0000-0000-{i:D12}"))
        .ToArray();

    private static readonly Dictionary<Guid, DateOnly> NeverUsed = [];

    [Fact]
    public void Choose_WithoutPlayablePeople_Fails()
    {
        DailyPuzzleResolver.Choose(Date, [], NeverUsed).Error.ShouldBe(PuzzleErrors.NoPlayablePeople);
    }

    [Fact]
    public void Choose_IsDeterministicForSameInputs()
    {
        var first = DailyPuzzleResolver.Choose(Date, People, NeverUsed).Value;
        var second = DailyPuzzleResolver.Choose(Date, People, NeverUsed).Value;

        second.ShouldBe(first);
        People.ShouldContain(first);
    }

    [Fact]
    public void Choose_DoesNotDependOnInputOrder()
    {
        var shuffled = People.Reverse().ToArray();

        DailyPuzzleResolver.Choose(Date, shuffled, NeverUsed).Value
            .ShouldBe(DailyPuzzleResolver.Choose(Date, People, NeverUsed).Value);
    }

    [Fact]
    public void Choose_VariesAcrossDates()
    {
        var picks = Enumerable.Range(0, 30)
            .Select(offset => DailyPuzzleResolver.Choose(Date.AddDays(offset), People, NeverUsed).Value)
            .Distinct()
            .Count();

        picks.ShouldBeGreaterThan(3);
    }

    [Fact]
    public void Choose_PrefersPeopleNeverUsed()
    {
        var lastUsed = People.Take(9).ToDictionary(id => id, _ => Date.AddDays(-5));

        DailyPuzzleResolver.Choose(Date, People, lastUsed).Value.ShouldBe(People[9]);
    }

    [Fact]
    public void Choose_WhenEveryoneWasUsed_PicksAmongLeastRecentlyUsed()
    {
        var lastUsed = People.Select((id, i) => (id, i)).ToDictionary(x => x.id, x => Date.AddDays(-x.i - 1));

        // People[9] was used 10 days ago, the longest time.
        DailyPuzzleResolver.Choose(Date, People, lastUsed).Value.ShouldBe(People[9]);
    }

    [Fact]
    public void Choose_IgnoresUsageOfPeopleWhoAreNoLongerPlayable()
    {
        var lastUsed = new Dictionary<Guid, DateOnly> { [Guid.NewGuid()] = Date.AddDays(-1) };

        People.ShouldContain(DailyPuzzleResolver.Choose(Date, People, lastUsed).Value);
    }
}
