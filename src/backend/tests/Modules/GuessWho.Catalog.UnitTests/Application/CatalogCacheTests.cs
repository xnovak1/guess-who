using GuessWho.Catalog.Application.Persons;
using GuessWho.Catalog.Domain.Persons;
using GuessWho.Catalog.Domain.Puzzles;
using NSubstitute;

namespace GuessWho.Catalog.UnitTests.Application;

/// <summary>
/// What the game reads every question (puzzle, summary, photo) is cached for the day, and every admin change is
/// seen right away.
/// </summary>
public class CatalogCacheTests
{
    private readonly CatalogTestContext _context = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Puzzle_IsCached()
    {
        var person = _context.AddPerson("Marie Curie");
        _context.Puzzles.Add(DailyPuzzle.Create(_context.Today, person).Value);
        await _context.Api.GetPuzzleAsync(_context.Today, Ct);

        // Changed behind the catalog's back: the cached puzzle is still served.
        person.Update("Changed Directly", [], person.Article);

        (await _context.Api.GetPuzzleAsync(_context.Today, Ct))!.DisplayName.ShouldBe("Marie Curie");
    }

    [Fact]
    public async Task Puzzle_AfterThePersonIsRenamed_CarriesTheNewNames()
    {
        var person = _context.AddPerson("Marie Curie");
        _context.Puzzles.Add(DailyPuzzle.Create(_context.Today, person).Value);
        await _context.Api.GetPuzzleAsync(_context.Today, Ct);

        (await _context.PersonCommands.UpdateAsync(
            person.Id,
            new PersonInput("Maria Sklodowska", ["Madame Curie"], person.Article.Language, person.Article.Title),
            Ct)).IsSuccess.ShouldBeTrue();

        var puzzle = await _context.Api.GetPuzzleAsync(_context.Today, Ct);
        puzzle!.DisplayName.ShouldBe("Maria Sklodowska");
        puzzle.Aliases.ShouldBe(["Madame Curie"]);
    }

    [Fact]
    public async Task Puzzle_AfterTheDayIsRescheduled_IsTheNewPerson()
    {
        var first = _context.AddPerson("Marie Curie");
        var second = _context.AddPerson("Albert Einstein");
        var tomorrow = _context.Today.AddDays(1);
        var resolved = await _context.Api.GetPuzzleAsync(tomorrow, Ct);
        var other = resolved!.PersonId == first.Id ? second : first;

        (await _context.PuzzleService.ScheduleAsync(tomorrow, other.Id, Ct)).IsSuccess.ShouldBeTrue();

        (await _context.Api.GetPuzzleAsync(tomorrow, Ct))!.PersonId.ShouldBe(other.Id);
    }

    [Fact]
    public async Task Puzzle_IsCachedPerDay()
    {
        var person = _context.AddPerson();
        _context.Puzzles.Add(DailyPuzzle.Create(_context.Today, person).Value);
        await _context.Api.GetPuzzleAsync(_context.Today, Ct);

        var next = _context.AddPerson("Albert Einstein");
        _context.Puzzles.Add(DailyPuzzle.Create(_context.Today.AddDays(1), next).Value);

        (await _context.Api.GetPuzzleAsync(_context.Today.AddDays(1), Ct))!.PersonId.ShouldBe(next.Id);
    }

    [Fact]
    public async Task Puzzle_WithoutPlayablePeople_IsNotCached()
    {
        (await _context.Api.GetPuzzleAsync(_context.Today, Ct)).ShouldBeNull();

        var person = _context.AddPerson();

        (await _context.Api.GetPuzzleAsync(_context.Today, Ct))!.PersonId.ShouldBe(person.Id);
    }

    [Fact]
    public async Task Knowledge_IsReadFromStorageOnce()
    {
        var person = _context.AddPerson();

        for (var i = 0; i < 3; i++)
        {
            (await _context.Api.GetPersonKnowledgeAsync(person.Id, Ct)).ShouldBe(CatalogTestContext.SummaryOf("# Marie Curie\n"));
        }

        _context.Storage.Reads.ShouldBe([person.Summary!.ObjectKey]);
    }

    [Fact]
    public async Task Knowledge_ReadAtTheSameMoment_IsReadFromStorageOnce()
    {
        var person = _context.AddPerson();
        _context.Storage.ReadGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var reads = Enumerable.Range(0, 10)
            .Select(_ => Task.Run(() => _context.Api.GetPersonKnowledgeAsync(person.Id, Ct), Ct))
            .ToList();
        while (_context.Storage.Reads.IsEmpty)
        {
            await Task.Delay(10, Ct);
        }

        _context.Storage.ReadGate.SetResult();

        (await Task.WhenAll(reads)).ShouldAllBe(summary => summary == CatalogTestContext.SummaryOf("# Marie Curie\n"));
        _context.Storage.Reads.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Knowledge_AfterSummarizingTheSameRevisionAgain_IsTheNewSummary()
    {
        var person = _context.AddPerson();
        var key = person.Summary!.ObjectKey;
        await _context.Api.GetPersonKnowledgeAsync(person.Id, Ct);
        _context.Summarizer.SummarizeAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(SharedKernel.Result.Success("""{"summary":"better"}"""));

        (await _context.Importer.SummarizeAsync(person.Id, Ct)).IsSuccess.ShouldBeTrue();

        // The new summary overwrote the same object: only invalidation, not the key, can tell.
        person.Summary!.ObjectKey.ShouldBe(key);
        (await _context.Api.GetPersonKnowledgeAsync(person.Id, Ct)).ShouldBe("""{"summary":"better"}""");
    }

    [Fact]
    public async Task Knowledge_AfterReimport_IsTheNewSummary()
    {
        var person = _context.AddPerson();
        await _context.Api.GetPersonKnowledgeAsync(person.Id, Ct);
        _context.ArticleReturns("Newer article", revisionId: 43);

        (await _context.Importer.ImportAsync(person.Id, Ct)).IsSuccess.ShouldBeTrue();

        (await _context.Api.GetPersonKnowledgeAsync(person.Id, Ct)).ShouldBe(CatalogTestContext.SummaryOf("Newer article"));
    }

    [Fact]
    public async Task Knowledge_Missing_IsNotCached()
    {
        var person = _context.AddPerson(playable: false);
        (await _context.Api.GetPersonKnowledgeAsync(person.Id, Ct)).ShouldBeNull();

        // Added without the catalog knowing, so only a cached "missing" could hide it.
        _context.Storage.Objects["knowledge/s.json"] = ("{}"u8.ToArray(), "application/json");
        person.AttachSummary(new PersonKnowledgeSummary("knowledge/s.json", 1, 2, CatalogTestContext.Now));

        (await _context.Api.GetPersonKnowledgeAsync(person.Id, Ct)).ShouldBe("{}");
    }

    [Fact]
    public async Task Image_IsReadFromStorageOnce_AndServedWholeEveryTime()
    {
        var person = AddPersonWithImage([4, 2]);

        for (var i = 0; i < 2; i++)
        {
            (await ReadImageAsync(person.Id)).ShouldBe(new byte[] { 4, 2 });
        }

        _context.Storage.Reads.ShouldBe([person.Image!.ObjectKey]);
    }

    [Fact]
    public async Task Image_AfterUpload_IsTheNewPhoto()
    {
        var person = AddPersonWithImage([4, 2]);
        await ReadImageAsync(person.Id);

        await using (var upload = new MemoryStream([7, 7, 7]))
        {
            (await _context.PersonCommands.UploadImageAsync(person.Id, upload, "image/jpeg", Ct)).IsSuccess.ShouldBeTrue();
        }

        await using var image = await _context.Api.OpenPersonImageAsync(person.Id, Ct);
        image!.ContentType.ShouldBe("image/jpeg");
        (await ReadImageAsync(person.Id)).ShouldBe(new byte[] { 7, 7, 7 });
    }

    [Fact]
    public async Task Image_AfterThePersonIsDeleted_IsGone()
    {
        var person = AddPersonWithImage([4, 2]);
        await ReadImageAsync(person.Id);

        (await _context.PersonCommands.DeleteAsync(person.Id, Ct)).IsSuccess.ShouldBeTrue();

        (await _context.Api.OpenPersonImageAsync(person.Id, Ct)).ShouldBeNull();
    }

    [Fact]
    public async Task Invalidation_OnlyAffectsTheChangedPerson()
    {
        var changed = AddPersonWithImage([1]);
        var other = AddPersonWithImage([2]);
        await ReadImageAsync(changed.Id);
        await ReadImageAsync(other.Id);

        await _context.Cache.InvalidatePersonAsync(changed.Id, Ct);
        await ReadImageAsync(changed.Id);
        await ReadImageAsync(other.Id);

        _context.Storage.Reads.Count(key => key == changed.Image!.ObjectKey).ShouldBe(2);
        _context.Storage.Reads.Count(key => key == other.Image!.ObjectKey).ShouldBe(1);
    }

    private Person AddPersonWithImage(byte[] content)
    {
        var person = _context.AddPerson($"Person {Guid.NewGuid():N}");
        var key = $"images/{person.Id}.png";
        _context.Storage.Objects[key] = (content, "image/png");
        person.AttachImage(new PersonImage(key, "image/png"));
        return person;
    }

    private async Task<byte[]> ReadImageAsync(Guid personId)
    {
        await using var image = await _context.Api.OpenPersonImageAsync(personId, Ct);
        image.ShouldNotBeNull();
        using var buffer = new MemoryStream();
        await image.Content.CopyToAsync(buffer, Ct);
        return buffer.ToArray();
    }
}
