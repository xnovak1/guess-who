using GuessWho.Catalog.Domain.Persons;
using GuessWho.Catalog.Domain.Puzzles;

namespace GuessWho.Catalog.UnitTests.Application;

public class CatalogApiTests
{
    private readonly CatalogTestContext _context = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task GetPuzzle_ReturnsNamesOfTheDailyPerson()
    {
        var person = _context.AddPerson("Marie Curie", true, "Madame Curie");
        _context.Puzzles.Add(DailyPuzzle.Create(_context.Today, person).Value);

        var puzzle = await _context.Api.GetPuzzleAsync(_context.Today, Ct);

        puzzle.ShouldNotBeNull();
        puzzle.Date.ShouldBe(_context.Today);
        puzzle.PersonId.ShouldBe(person.Id);
        puzzle.DisplayName.ShouldBe("Marie Curie");
        puzzle.Aliases.ShouldBe(["Madame Curie"]);
    }

    [Fact]
    public async Task GetPuzzle_WithoutPlayablePeople_ReturnsNull()
    {
        (await _context.Api.GetPuzzleAsync(_context.Today, Ct)).ShouldBeNull();
    }

    [Fact]
    public async Task GetPersonKnowledge_ReadsStoredSummary_NotTheArticle()
    {
        var person = _context.AddPerson();

        (await _context.Api.GetPersonKnowledgeAsync(person.Id, Ct)).ShouldBe(CatalogTestContext.SummaryOf("# Marie Curie\n"));
    }

    [Fact]
    public async Task GetPersonKnowledge_WithoutKnowledge_ReturnsNull()
    {
        var person = _context.AddPerson(playable: false);

        (await _context.Api.GetPersonKnowledgeAsync(person.Id, Ct)).ShouldBeNull();
        (await _context.Api.GetPersonKnowledgeAsync(Guid.NewGuid(), Ct)).ShouldBeNull();
    }

    [Fact]
    public async Task OpenPersonImage_StreamsStoredImage()
    {
        var person = _context.AddPerson();
        _context.Storage.Objects["images/p.png"] = ([4, 2], "image/png");
        person.AttachImage(new PersonImage("images/p.png", "image/png"));

        await using var image = await _context.Api.OpenPersonImageAsync(person.Id, Ct);

        image.ShouldNotBeNull();
        image.ContentType.ShouldBe("image/png");
        using var buffer = new MemoryStream();
        await image.Content.CopyToAsync(buffer, Ct);
        buffer.ToArray().ShouldBe(new byte[] { 4, 2 });
    }

    [Fact]
    public async Task OpenPersonImage_WithoutImage_ReturnsNull()
    {
        var person = _context.AddPerson();

        (await _context.Api.OpenPersonImageAsync(person.Id, Ct)).ShouldBeNull();
    }

    [Fact]
    public async Task GetAllPersonNames_IncludesAliasesOfEveryone()
    {
        _context.AddPerson("Marie Curie", true, "Madame Curie");
        _context.AddPerson("Isaac Newton", false, "Newton");

        var names = await _context.Api.GetAllPersonNamesAsync(Ct);

        names.ShouldBe(["Isaac Newton", "Newton", "Marie Curie", "Madame Curie"], ignoreOrder: true);
    }
}
