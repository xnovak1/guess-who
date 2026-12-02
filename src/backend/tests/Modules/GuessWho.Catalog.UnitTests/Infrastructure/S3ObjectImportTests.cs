using System.Text;
using GuessWho.Catalog.Domain.Persons;
using GuessWho.Catalog.Infrastructure.Storage;
using GuessWho.Catalog.UnitTests.Application;
using Microsoft.Extensions.Logging.Abstractions;

namespace GuessWho.Catalog.UnitTests.Infrastructure;

public class S3ObjectImportTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly InMemoryObjectStore _bucket = new();
    private readonly InMemoryObjectStore _database = new();
    private readonly S3ObjectImport _import = new(NullLogger<S3ObjectImport>.Instance);

    private static Person PersonWithObjects(out string knowledge, out string summary, out string image)
    {
        var person = Person.Create("Ada Lovelace", [], WikipediaArticle.Create("en", "Ada_Lovelace").Value).Value;
        knowledge = $"knowledge/{person.Id}/7.txt";
        summary = $"knowledge/{person.Id}/7.summary.json";
        image = $"images/{person.Id}/photo.png";
        person.AttachKnowledge(knowledge, 7, 10, DateTimeOffset.UnixEpoch);
        person.AttachSummary(new PersonKnowledgeSummary(summary, 7, 2, DateTimeOffset.UnixEpoch));
        person.AttachImage(new PersonImage(image, "image/png"));
        return person;
    }

    private static void Put(InMemoryObjectStore store, string key, string content, string contentType) =>
        store.Objects[key] = (Encoding.UTF8.GetBytes(content), contentType);

    [Fact]
    public async Task CopiesEveryReferencedObject_WithItsContentType()
    {
        var person = PersonWithObjects(out var knowledge, out var summary, out var image);
        Put(_bucket, knowledge, "article", "text/plain; charset=utf-8");
        Put(_bucket, summary, "{}", "application/json; charset=utf-8");
        Put(_bucket, image, "png", "image/png");
        Put(_bucket, "images/unreferenced.png", "old", "image/png");

        var result = await _import.RunAsync([person], _bucket, _database, Ct);

        result.ShouldBe(new S3ImportResult(Copied: 3, AlreadyPresent: 0, Missing: 0));
        _database.Objects.Keys.ShouldBe([knowledge, summary, image], ignoreOrder: true);
        _database.Text(knowledge).ShouldBe("article");
        _database.Objects[summary].ContentType.ShouldBe("application/json; charset=utf-8");
        _bucket.Deleted.ShouldBeEmpty();
    }

    [Fact]
    public async Task KeepsObjectsAlreadyInTheDatabase_AndCountsMissingOnes()
    {
        var person = PersonWithObjects(out var knowledge, out var summary, out _);
        Put(_database, knowledge, "newer article", "text/plain");
        Put(_bucket, knowledge, "older article", "text/plain");
        Put(_bucket, summary, "{}", "application/json");

        var result = await _import.RunAsync([person], _bucket, _database, Ct);

        result.ShouldBe(new S3ImportResult(Copied: 1, AlreadyPresent: 1, Missing: 1));
        _database.Text(knowledge).ShouldBe("newer article");
    }

    [Fact]
    public async Task RunningTwice_CopiesNothingTheSecondTime()
    {
        var person = PersonWithObjects(out var knowledge, out var summary, out var image);
        Put(_bucket, knowledge, "article", "text/plain");
        Put(_bucket, summary, "{}", "application/json");
        Put(_bucket, image, "png", "image/png");

        await _import.RunAsync([person], _bucket, _database, Ct);
        var second = await _import.RunAsync([person], _bucket, _database, Ct);

        second.ShouldBe(new S3ImportResult(Copied: 0, AlreadyPresent: 3, Missing: 0));
    }

    [Theory]
    [InlineData("knowledge/0198f0a4-1c2b-7d3e-8f40-123456789abc/5.txt", "0198f0a4-1c2b-7d3e-8f40-123456789abc")]
    [InlineData("images/0198f0a4-1c2b-7d3e-8f40-123456789abc/0198f0a4.png", "0198f0a4-1c2b-7d3e-8f40-123456789abc")]
    [InlineData("benchmark/run/0198f0a4-1c2b-7d3e-8f40-123456789abc", null)]
    [InlineData("knowledge/not-a-guid/5.txt", null)]
    [InlineData("images/0198f0a4-1c2b-7d3e-8f40-123456789abc", null)]
    public void PostgresObjectStore_TellsThePersonByTheKey(string key, string? expected) =>
        PostgresObjectStore.PersonIdOf(key).ShouldBe(expected is null ? null : Guid.Parse(expected));
}
