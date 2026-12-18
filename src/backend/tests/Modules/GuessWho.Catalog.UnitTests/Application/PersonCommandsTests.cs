using GuessWho.Catalog.Application.Abstractions;
using GuessWho.Catalog.Application.Persons;
using GuessWho.Catalog.Domain.Imports;
using GuessWho.Catalog.Domain.Persons;
using GuessWho.Catalog.Domain.Puzzles;
using GuessWho.SharedKernel;
using NSubstitute;

namespace GuessWho.Catalog.UnitTests.Application;

public class PersonCommandsTests
{
    private readonly CatalogTestContext _context = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static PersonInput Input(string name = "Marie Curie", string title = "Marie_Curie", bool isActive = true) =>
        new(name, ["Madame Curie"], "en", title, isActive);

    [Fact]
    public async Task Create_SavesPersonAndQueuedImportTogether_WithoutWaitingForTheImport()
    {
        _context.ArticleReturns("# Marie Curie\n", revisionId: 5);

        var result = await _context.PersonCommands.CreateAsync(Input(), Ct);

        result.IsSuccess.ShouldBeTrue();
        var person = _context.Persons.Items.ShouldHaveSingleItem();
        result.Value.Person.Id.ShouldBe(person.Id);
        result.Value.Person.DisplayName.ShouldBe("Marie Curie");
        result.Value.Person.Aliases.ShouldBe(["Madame Curie"]);
        result.Value.Person.WikipediaUrl.ShouldBe("https://en.wikipedia.org/wiki/Marie_Curie");
        result.Value.Person.IsPlayable.ShouldBeFalse();
        result.Value.Person.Knowledge.ShouldBeNull();

        var job = _context.ImportJobs.Items.ShouldHaveSingleItem();
        result.Value.Import!.Id.ShouldBe(job.Id);
        result.Value.Import.Kind.ShouldBe(ImportJobKind.Import);
        result.Value.Import.Status.ShouldBe(ImportJobStatus.Queued);
        result.Value.Person.Import.ShouldBe(result.Value.Import);
        _context.UnitOfWork.SaveCount.ShouldBe(1);
        _context.Dispatcher.Dispatched.ShouldBe([job.Id]);
        await _context.Wikipedia.DidNotReceive().GetArticleAsync(Arg.Any<WikipediaArticle>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Create_QueuedImport_ImportsKnowledgeWhenTheWorkerRunsIt()
    {
        _context.ArticleReturns("# Marie Curie\n", revisionId: 5);
        await _context.PersonCommands.CreateAsync(Input(), Ct);

        await _context.RunDispatchedJobsAsync(Ct);

        var person = _context.Persons.Items.ShouldHaveSingleItem();
        person.IsPlayable.ShouldBeTrue();
        person.Knowledge!.RevisionId.ShouldBe(5);
        _context.ImportJobs.Items.ShouldHaveSingleItem().Status.ShouldBe(ImportJobStatus.Succeeded);
    }

    [Fact]
    public async Task Create_WhenImportFails_KeepsPersonAndRecordsTheErrorOnTheJob()
    {
        _context.Wikipedia.GetArticleAsync(Arg.Any<WikipediaArticle>(), Arg.Any<CancellationToken>())
            .Returns(Result.Failure<WikipediaArticleContent>(WikipediaErrors.Unavailable));

        var result = await _context.PersonCommands.CreateAsync(Input(), Ct);
        await _context.RunDispatchedJobsAsync(Ct);

        result.IsSuccess.ShouldBeTrue();
        _context.Persons.Items.ShouldHaveSingleItem().IsPlayable.ShouldBeFalse();
        var job = _context.ImportJobs.Items.ShouldHaveSingleItem();
        job.Status.ShouldBe(ImportJobStatus.Failed);
        job.ErrorCode.ShouldBe(WikipediaErrors.Unavailable.Code);
    }

    [Fact]
    public async Task Create_WithInvalidInput_ReturnsValidationError()
    {
        (await _context.PersonCommands.CreateAsync(Input(name: " "), Ct)).Error.ShouldBe(PersonErrors.DisplayNameInvalid);
        (await _context.PersonCommands.CreateAsync(Input(title: "a|b"), Ct)).Error.ShouldBe(PersonErrors.WikipediaTitleInvalid);
        _context.Persons.Items.ShouldBeEmpty();
    }

    [Fact]
    public async Task CreateFromWikipedia_ReadsTheArticleFromTheLinkAndImportsIt()
    {
        _context.ArticleReturns("# Prince\n", revisionId: 7);

        var result = await _context.PersonCommands.CreateFromWikipediaAsync(
            new PersonFromWikipediaInput("https://en.wikipedia.org/wiki/Prince_(musician)", null, ["Prince Rogers Nelson"]), Ct);
        await _context.RunDispatchedJobsAsync(Ct);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Person.DisplayName.ShouldBe("Prince");
        result.Value.Person.Aliases.ShouldBe(["Prince Rogers Nelson"]);
        result.Value.Person.WikipediaLanguage.ShouldBe("en");
        result.Value.Person.WikipediaTitle.ShouldBe("Prince_(musician)");
        _context.Persons.Items.ShouldHaveSingleItem().Knowledge!.RevisionId.ShouldBe(7);
    }

    [Fact]
    public async Task CreateFromWikipedia_KeepsAGivenDisplayName()
    {
        _context.ArticleReturns("# Marie Curie\n", revisionId: 5);

        var result = await _context.PersonCommands.CreateFromWikipediaAsync(
            new PersonFromWikipediaInput("https://en.wikipedia.org/wiki/Marie_Curie", "Madame Curie"), Ct);

        result.Value.Person.DisplayName.ShouldBe("Madame Curie");
        result.Value.Person.Aliases.ShouldBeEmpty();
    }

    [Fact]
    public async Task CreateFromWikipedia_RejectsInvalidLinksAndKnownArticles()
    {
        _context.ArticleReturns("# Marie Curie\n", revisionId: 5);
        (await _context.PersonCommands.CreateAsync(Input(), Ct)).IsSuccess.ShouldBeTrue();

        (await _context.PersonCommands.CreateFromWikipediaAsync(new PersonFromWikipediaInput("https://example.com/Marie_Curie"), Ct))
            .Error.ShouldBe(PersonErrors.WikipediaUrlInvalid);
        (await _context.PersonCommands.CreateFromWikipediaAsync(new PersonFromWikipediaInput("https://en.m.wikipedia.org/wiki/Marie_Curie"), Ct))
            .Error.ShouldBe(PersonErrors.AlreadyExists);
        _context.Persons.Items.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Update_ChangesDetailsAndActivity()
    {
        var person = _context.AddPerson();

        var result = await _context.PersonCommands.UpdateAsync(
            person.Id, Input(name: "Marie Skłodowska-Curie", title: "Marie Curie", isActive: false), Ct);

        result.Value.Person.DisplayName.ShouldBe("Marie Skłodowska-Curie");
        result.Value.Person.IsActive.ShouldBeFalse();
        result.Value.Person.Knowledge.ShouldNotBeNull();
        result.Value.Import.ShouldBeNull();
        _context.Dispatcher.Dispatched.ShouldBeEmpty();
        await _context.Wikipedia.DidNotReceive().GetArticleAsync(Arg.Any<WikipediaArticle>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Update_WithNewArticle_ReimportsAndDeletesStaleText()
    {
        var person = _context.AddPerson();
        var staleKey = person.Knowledge!.ObjectKey;
        var staleSummaryKey = person.Summary!.ObjectKey;
        _context.ArticleReturns("# Pierre\n", revisionId: 9);

        var result = await _context.PersonCommands.UpdateAsync(person.Id, Input("Pierre Curie", "Pierre_Curie"), Ct);

        result.Value.Person.Knowledge.ShouldBeNull();
        result.Value.Import!.Status.ShouldBe(ImportJobStatus.Queued);
        _context.Storage.Deleted.ShouldContain(staleKey);
        _context.Storage.Deleted.ShouldContain(staleSummaryKey);

        await _context.RunDispatchedJobsAsync(Ct);

        person.Knowledge!.RevisionId.ShouldBe(9);
        person.Summary!.RevisionId.ShouldBe(9);
    }

    [Fact]
    public async Task QueueImport_ReusesAJobStillQueuedForTheSameWork()
    {
        var person = _context.AddPerson();

        var first = await _context.PersonCommands.QueueImportAsync(person.Id, ImportJobKind.Import, Ct);
        var again = await _context.PersonCommands.QueueImportAsync(person.Id, ImportJobKind.Import, Ct);
        var summary = await _context.PersonCommands.QueueImportAsync(person.Id, ImportJobKind.Summarize, Ct);

        again.Value.Id.ShouldBe(first.Value.Id);
        summary.Value.Id.ShouldBe(first.Value.Id, "a queued import summarizes too");
        _context.ImportJobs.Items.ShouldHaveSingleItem();
        _context.Dispatcher.Dispatched.ShouldBe([first.Value.Id]);
    }

    [Fact]
    public async Task QueueImport_AddsANewJobWhenTheQueuedOneDoesLessOrAlreadyRuns()
    {
        var person = _context.AddPerson();

        var summary = await _context.PersonCommands.QueueImportAsync(person.Id, ImportJobKind.Summarize, Ct);
        var import = await _context.PersonCommands.QueueImportAsync(person.Id, ImportJobKind.Import, Ct);
        await _context.ImportJobs.TryClaimAsync(import.Value.Id, CatalogTestContext.Now, Ct);
        var importAgain = await _context.PersonCommands.QueueImportAsync(person.Id, ImportJobKind.Import, Ct);

        import.Value.Id.ShouldNotBe(summary.Value.Id);
        importAgain.Value.Id.ShouldNotBe(import.Value.Id);
        _context.Dispatcher.Dispatched.ShouldBe([summary.Value.Id, import.Value.Id, importAgain.Value.Id]);
    }

    [Fact]
    public async Task QueueImport_RejectsUnknownPeopleAndSummariesWithoutAnArticle()
    {
        var person = _context.AddPerson(playable: false);

        (await _context.PersonCommands.QueueImportAsync(Guid.NewGuid(), ImportJobKind.Import, Ct))
            .Error.ShouldBe(PersonErrors.NotFound);
        (await _context.PersonCommands.QueueImportAsync(person.Id, ImportJobKind.Summarize, Ct))
            .Error.ShouldBe(PersonErrors.KnowledgeMissing);
        _context.ImportJobs.Items.ShouldBeEmpty();
    }

    [Fact]
    public async Task Update_UnknownPerson_ReturnsNotFound()
    {
        (await _context.PersonCommands.UpdateAsync(Guid.NewGuid(), Input(), Ct)).Error.ShouldBe(PersonErrors.NotFound);
    }

    [Fact]
    public async Task Delete_RemovesUnscheduledPersonAndStoredObjects()
    {
        var person = _context.AddPerson();
        person.AttachImage(new PersonImage("images/p.jpg", "image/jpeg"));
        var knowledgeKey = person.Knowledge!.ObjectKey;
        var summaryKey = person.Summary!.ObjectKey;

        var result = await _context.PersonCommands.DeleteAsync(person.Id, Ct);

        result.IsSuccess.ShouldBeTrue();
        _context.Persons.Items.ShouldBeEmpty();
        _context.Storage.Deleted.ShouldBe([knowledgeKey, summaryKey, "images/p.jpg"], ignoreOrder: true);
    }

    [Fact]
    public async Task Delete_ScheduledPerson_IsRejected()
    {
        var person = _context.AddPerson();
        _context.Puzzles.Add(DailyPuzzle.Create(_context.Today, person).Value);

        (await _context.PersonCommands.DeleteAsync(person.Id, Ct)).Error.ShouldBe(PersonErrors.UsedInPuzzles);
        _context.Persons.Items.ShouldHaveSingleItem();
    }

    [Theory]
    [InlineData("image/jpeg", ".jpg")]
    [InlineData("image/png", ".png")]
    [InlineData("image/webp", ".webp")]
    public async Task UploadImage_StoresImageAndReplacesPrevious(string contentType, string extension)
    {
        var person = _context.AddPerson();
        person.AttachImage(new PersonImage("images/old.jpg", "image/jpeg"));

        var result = await _context.PersonCommands.UploadImageAsync(
            person.Id, new MemoryStream([9, 8, 7]), contentType, Ct);

        result.IsSuccess.ShouldBeTrue();
        person.Image!.ContentType.ShouldBe(contentType);
        person.Image.ObjectKey.ShouldEndWith(extension);
        _context.Storage.Objects[person.Image.ObjectKey].Content.ShouldBe(new byte[] { 9, 8, 7 });
        _context.Storage.Deleted.ShouldBe(["images/old.jpg"]);
    }

    [Fact]
    public async Task UploadImage_WithUnsupportedType_IsRejected()
    {
        var person = _context.AddPerson();

        var result = await _context.PersonCommands.UploadImageAsync(person.Id, new MemoryStream([1]), "image/gif", Ct);

        result.Error.ShouldBe(PersonImageErrors.UnsupportedType);
        _context.Storage.Objects.Keys.ShouldNotContain(k => k.StartsWith("images/", StringComparison.Ordinal));
    }

    [Fact]
    public async Task UploadImage_TooLarge_IsRejected()
    {
        var person = _context.AddPerson();
        _context.Options.MaxImageBytes = 2;

        var result = await _context.PersonCommands.UploadImageAsync(person.Id, new MemoryStream([1, 2, 3]), "image/png", Ct);

        result.Error.ShouldBe(PersonImageErrors.TooLarge);
        person.Image.ShouldBeNull();
    }

    [Fact]
    public async Task UploadImage_Empty_IsRejected()
    {
        var person = _context.AddPerson();

        var result = await _context.PersonCommands.UploadImageAsync(person.Id, new MemoryStream(), "image/png", Ct);

        result.Error.ShouldBe(PersonImageErrors.Empty);
    }
}
