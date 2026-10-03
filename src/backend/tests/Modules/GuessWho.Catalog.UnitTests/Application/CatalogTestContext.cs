using GuessWho.Catalog.Application;
using GuessWho.Catalog.Application.Abstractions;
using GuessWho.Catalog.Application.Persons;
using GuessWho.Catalog.Application.Puzzles;
using GuessWho.Catalog.Domain.Persons;
using GuessWho.SharedKernel;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;

namespace GuessWho.Catalog.UnitTests.Application;

/// <summary>Wires the Catalog application services over in-memory fakes.</summary>
internal sealed class CatalogTestContext
{
    public static readonly DateTimeOffset Now = new(2026, 10, 1, 9, 30, 0, TimeSpan.Zero);

    public CatalogTestContext()
    {
        Time = new FakeTimeProvider(Now);
        Clock = new SystemClock(Time);
        Wikipedia = Substitute.For<IWikipediaClient>();
        Wikipedia.GetLeadImageAsync(Arg.Any<WikipediaArticle>(), Arg.Any<CancellationToken>())
            .Returns(Result.Failure<DownloadedImage>(WikipediaErrors.NoLeadImage));
    }

    public FakeTimeProvider Time { get; }

    public IClock Clock { get; }

    public DateOnly Today => Clock.Today;

    public InMemoryPersonRepository Persons { get; } = new();

    public InMemoryDailyPuzzleRepository Puzzles { get; } = new();

    public FakeUnitOfWork UnitOfWork { get; } = new();

    public InMemoryObjectStore Storage { get; } = new();

    public IWikipediaClient Wikipedia { get; }

    public CatalogOptions Options { get; } = new();

    public PersonKnowledgeImporter Importer => new(
        Persons, UnitOfWork, Storage, Wikipedia, Clock, Microsoft.Extensions.Options.Options.Create(Options),
        NullLogger<PersonKnowledgeImporter>.Instance);

    public PersonCommands PersonCommands => new(
        Persons, Puzzles, UnitOfWork, Storage, Importer, Microsoft.Extensions.Options.Options.Create(Options),
        NullLogger<PersonCommands>.Instance);

    public PersonQueries PersonQueries => new(Persons, Storage);

    public DailyPuzzleService PuzzleService => new(Persons, Puzzles, UnitOfWork, Clock);

    public CatalogApi Api => new(Persons, Puzzles, PuzzleService, Storage);

    public Person AddPerson(string name = "Marie Curie", bool playable = true, params string[] aliases)
    {
        var person = Person.Create(name, aliases, WikipediaArticle.Create("en", name).Value).Value;
        if (playable)
        {
            var key = $"knowledge/{person.Id}/1.txt";
            Storage.Objects[key] = (System.Text.Encoding.UTF8.GetBytes($"# {name}\n"), "text/plain; charset=utf-8");
            person.AttachKnowledge(key, 1, name.Length + 3, Now);
        }

        Persons.Add(person);
        return person;
    }

    public void ArticleReturns(string text, long revisionId = 42) =>
        Wikipedia.GetArticleAsync(Arg.Any<WikipediaArticle>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success(new WikipediaArticleContent("Title", revisionId, text)));
}
