using GuessWho.Catalog.Application.Abstractions;
using GuessWho.Catalog.Application.Persons;
using GuessWho.Catalog.Domain.Persons;
using GuessWho.SharedKernel;
using NSubstitute;

namespace GuessWho.Catalog.UnitTests.Application;

public class PersonKnowledgeImporterTests
{
    private readonly CatalogTestContext _context = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task UnknownPerson_ReturnsNotFound_WithoutCallingWikipedia()
    {
        var result = await _context.Importer.ImportAsync(Guid.NewGuid(), Ct);

        result.Error.ShouldBe(PersonErrors.NotFound);
        await _context.Wikipedia.DidNotReceive().GetArticleAsync(Arg.Any<WikipediaArticle>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task StoresArticleTextAndAttachesKnowledge()
    {
        var person = _context.AddPerson(playable: false);
        _context.ArticleReturns("# Marie Curie\n\nPhysicist.\n", revisionId: 77);

        var result = await _context.Importer.ImportAsync(person.Id, Ct);

        result.IsSuccess.ShouldBeTrue();
        result.Value.RevisionId.ShouldBe(77);
        var key = $"knowledge/{person.Id}/77.txt";
        _context.Storage.Text(key).ShouldBe("# Marie Curie\n\nPhysicist.\n");
        _context.Storage.Objects[key].ContentType.ShouldBe("text/plain; charset=utf-8");
        person.Knowledge.ShouldBe(new PersonKnowledge(key, 77, 26, CatalogTestContext.Now));
        person.IsPlayable.ShouldBeTrue();
        // The article is saved before summarizing, the summary after.
        _context.UnitOfWork.SaveCount.ShouldBe(2);
    }

    [Fact]
    public async Task SummarizesArticleAndStoresSummary()
    {
        var person = _context.AddPerson(playable: false);
        _context.ArticleReturns("# Marie Curie\n\nPhysicist.\n", revisionId: 77);

        var result = await _context.Importer.ImportAsync(person.Id, Ct);

        var expected = CatalogTestContext.SummaryOf("# Marie Curie\n\nPhysicist.\n");
        var key = $"knowledge/{person.Id}/77.summary.json";
        await _context.Summarizer.Received(1).SummarizeAsync("Marie Curie", "# Marie Curie\n\nPhysicist.\n", Arg.Any<CancellationToken>());
        _context.Storage.Text(key).ShouldBe(expected);
        _context.Storage.Objects[key].ContentType.ShouldBe("application/json; charset=utf-8");
        person.Summary.ShouldBe(new PersonKnowledgeSummary(key, 77, expected.Length, CatalogTestContext.Now));
        result.Value.SummaryLength.ShouldBe(expected.Length);
        result.Value.SummaryError.ShouldBeNull();
    }

    [Fact]
    public async Task SummaryFailure_KeepsArticle_ButPersonIsNotPlayable()
    {
        var person = _context.AddPerson(playable: false);
        _context.ArticleReturns("text", revisionId: 5);
        _context.SummarizerFails(KnowledgeSummaryErrors.TimedOut);

        var result = await _context.Importer.ImportAsync(person.Id, Ct);

        result.IsSuccess.ShouldBeTrue();
        result.Value.SummaryLength.ShouldBeNull();
        result.Value.SummaryError.ShouldBe(KnowledgeSummaryErrors.TimedOut);
        person.Knowledge!.RevisionId.ShouldBe(5);
        _context.Storage.Text(person.Knowledge.ObjectKey).ShouldBe("text");
        person.Summary.ShouldBeNull();
        person.IsPlayable.ShouldBeFalse();
        _context.UnitOfWork.SaveCount.ShouldBe(1);
    }

    [Fact]
    public async Task InterruptedSummary_StillLeavesTheArticleSaved()
    {
        var person = _context.AddPerson(playable: false);
        _context.ArticleReturns("text", revisionId: 5);
        _context.Summarizer.SummarizeAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns<Task<Result<string>>>(_ => throw new OperationCanceledException());

        await Should.ThrowAsync<OperationCanceledException>(() => _context.Importer.ImportAsync(person.Id, Ct));

        person.Knowledge!.RevisionId.ShouldBe(5);
        _context.UnitOfWork.SaveCount.ShouldBe(1);
    }

    [Fact]
    public async Task SummaryFailureOnRefresh_KeepsPreviousSummary()
    {
        var person = _context.AddPerson();
        var previousSummary = person.Summary;
        _context.ArticleReturns("newer", revisionId: 2);
        _context.SummarizerFails(KnowledgeSummaryErrors.InvalidOutput);

        var result = await _context.Importer.ImportAsync(person.Id, Ct);

        result.Value.SummaryError.ShouldBe(KnowledgeSummaryErrors.InvalidOutput);
        person.Knowledge!.RevisionId.ShouldBe(2);
        person.Summary.ShouldBe(previousSummary);
        _context.Storage.Deleted.ShouldNotContain(previousSummary!.ObjectKey);
        person.IsPlayable.ShouldBeTrue();
    }

    [Fact]
    public async Task Summarize_UsesStoredArticle_WithoutWikipedia()
    {
        var person = _context.AddPerson(playable: false);
        var key = $"knowledge/{person.Id}/3.txt";
        _context.Storage.Objects[key] = ("stored article"u8.ToArray(), "text/plain; charset=utf-8");
        person.AttachKnowledge(key, 3, 14, CatalogTestContext.Now);

        var result = await _context.Importer.SummarizeAsync(person.Id, Ct);

        result.Value.ShouldBe(new KnowledgeSummaryResult(3, CatalogTestContext.SummaryOf("stored article").Length));
        person.Summary!.ObjectKey.ShouldBe($"knowledge/{person.Id}/3.summary.json");
        _context.Storage.Text(person.Summary.ObjectKey).ShouldBe(CatalogTestContext.SummaryOf("stored article"));
        person.IsPlayable.ShouldBeTrue();
        _context.UnitOfWork.SaveCount.ShouldBe(1);
        await _context.Wikipedia.DidNotReceive().GetArticleAsync(Arg.Any<WikipediaArticle>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Summarize_ReplacesSummaryOfOlderRevision()
    {
        var person = _context.AddPerson();
        var oldSummaryKey = person.Summary!.ObjectKey;
        var key = $"knowledge/{person.Id}/4.txt";
        _context.Storage.Objects[key] = ("newer"u8.ToArray(), "text/plain; charset=utf-8");
        person.AttachKnowledge(key, 4, 5, CatalogTestContext.Now);

        await _context.Importer.SummarizeAsync(person.Id, Ct);

        person.Summary!.RevisionId.ShouldBe(4);
        _context.Storage.Deleted.ShouldBe([oldSummaryKey]);
    }

    [Fact]
    public async Task Summarize_Failure_IsReturned_AndNothingIsSaved()
    {
        var person = _context.AddPerson();
        var summary = person.Summary;
        _context.SummarizerFails(KnowledgeSummaryErrors.Failed);

        var result = await _context.Importer.SummarizeAsync(person.Id, Ct);

        result.Error.ShouldBe(KnowledgeSummaryErrors.Failed);
        person.Summary.ShouldBe(summary);
        _context.UnitOfWork.SaveCount.ShouldBe(0);
    }

    [Fact]
    public async Task Summarize_WithoutKnowledge_ReturnsKnowledgeMissing()
    {
        var person = _context.AddPerson(playable: false);

        (await _context.Importer.SummarizeAsync(person.Id, Ct)).Error.ShouldBe(PersonErrors.KnowledgeMissing);
        (await _context.Importer.SummarizeAsync(Guid.NewGuid(), Ct)).Error.ShouldBe(PersonErrors.NotFound);
        await _context.Summarizer.DidNotReceive()
            .SummarizeAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task WikipediaFailure_IsReturned_AndNothingChanges()
    {
        var person = _context.AddPerson(playable: false);
        _context.Wikipedia.GetArticleAsync(Arg.Any<WikipediaArticle>(), Arg.Any<CancellationToken>())
            .Returns(Result.Failure<WikipediaArticleContent>(WikipediaErrors.ArticleNotFound));

        var result = await _context.Importer.ImportAsync(person.Id, Ct);

        result.Error.ShouldBe(WikipediaErrors.ArticleNotFound);
        person.Knowledge.ShouldBeNull();
        _context.Storage.Objects.ShouldBeEmpty();
        _context.UnitOfWork.SaveCount.ShouldBe(0);
    }

    [Fact]
    public async Task PersonWithoutImage_GetsWikipediaLeadImage()
    {
        var person = _context.AddPerson(playable: false);
        _context.ArticleReturns("text");
        _context.Wikipedia.GetLeadImageAsync(person.Article, Arg.Any<CancellationToken>())
            .Returns(Result.Success(new DownloadedImage([1, 2, 3], "image/jpeg")));

        var result = await _context.Importer.ImportAsync(person.Id, Ct);

        result.Value.ImageImported.ShouldBeTrue();
        person.Image.ShouldNotBeNull();
        person.Image.ContentType.ShouldBe("image/jpeg");
        person.Image.ObjectKey.ShouldStartWith($"images/{person.Id}/");
        person.Image.ObjectKey.ShouldEndWith(".jpg");
        _context.Storage.Objects[person.Image.ObjectKey].Content.ShouldBe(new byte[] { 1, 2, 3 });
    }

    [Fact]
    public async Task PersonWithImage_KeepsIt()
    {
        var person = _context.AddPerson(playable: false);
        person.AttachImage(new PersonImage("images/own.png", "image/png"));
        _context.ArticleReturns("text");

        var result = await _context.Importer.ImportAsync(person.Id, Ct);

        result.Value.ImageImported.ShouldBeFalse();
        person.Image!.ObjectKey.ShouldBe("images/own.png");
        await _context.Wikipedia.DidNotReceive().GetLeadImageAsync(Arg.Any<WikipediaArticle>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task MissingLeadImage_DoesNotFailImport()
    {
        var person = _context.AddPerson(playable: false);
        _context.ArticleReturns("text");

        var result = await _context.Importer.ImportAsync(person.Id, Ct);

        result.IsSuccess.ShouldBeTrue();
        result.Value.ImageImported.ShouldBeFalse();
        person.Image.ShouldBeNull();
    }

    [Fact]
    public async Task NewRevision_DeletesPreviousKnowledgeTextAndSummary()
    {
        var person = _context.AddPerson();
        var previousKey = person.Knowledge!.ObjectKey;
        _context.ArticleReturns("newer", revisionId: 2);

        await _context.Importer.ImportAsync(person.Id, Ct);

        _context.Storage.Deleted.ShouldBe([previousKey, $"knowledge/{person.Id}/1.summary.json"]);
        person.Knowledge!.RevisionId.ShouldBe(2);
        person.Summary!.RevisionId.ShouldBe(2);
    }

    [Fact]
    public async Task SameRevision_OverwritesWithoutDeleting()
    {
        var person = _context.AddPerson();
        _context.ArticleReturns("same", revisionId: 1);

        await _context.Importer.ImportAsync(person.Id, Ct);

        _context.Storage.Deleted.ShouldBeEmpty();
        _context.Storage.Text(person.Knowledge!.ObjectKey).ShouldBe("same");
    }

    [Fact]
    public async Task TextLongerThanRecommended_IsStoredAndFlagged()
    {
        var person = _context.AddPerson(playable: false);
        _context.Options.MaxKnowledgeChars = 10;
        _context.ArticleReturns(new string('x', 11));

        var result = await _context.Importer.ImportAsync(person.Id, Ct);

        result.Value.ExceedsRecommendedLength.ShouldBeTrue();
        person.Knowledge!.Length.ShouldBe(11);
    }
}
