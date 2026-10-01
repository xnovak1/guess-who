using GuessWho.Catalog.Application.Abstractions;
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
        _context.UnitOfWork.SaveCount.ShouldBe(1);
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
    public async Task NewRevision_DeletesPreviousKnowledgeText()
    {
        var person = _context.AddPerson();
        var previousKey = person.Knowledge!.ObjectKey;
        _context.ArticleReturns("newer", revisionId: 2);

        await _context.Importer.ImportAsync(person.Id, Ct);

        _context.Storage.Deleted.ShouldBe([previousKey]);
        person.Knowledge!.RevisionId.ShouldBe(2);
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
