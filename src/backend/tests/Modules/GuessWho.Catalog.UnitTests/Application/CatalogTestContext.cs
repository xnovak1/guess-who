using GuessWho.Catalog.Application;
using GuessWho.Catalog.Application.Abstractions;
using GuessWho.Catalog.Application.Caching;
using GuessWho.Catalog.Application.Imports;
using GuessWho.Catalog.Application.Persons;
using GuessWho.Catalog.Application.Puzzles;
using GuessWho.Catalog.Domain.Persons;
using GuessWho.SharedKernel;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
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
        Summarizer = Substitute.For<IKnowledgeSummarizer>();
        Summarizer.SummarizeAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(call => Result.Success(SummaryOf(call.ArgAt<string>(1))));
        Cache = new CatalogCache(CreateHybridCache(), Clock);
    }

    public FakeTimeProvider Time { get; }

    public IClock Clock { get; }

    public DateOnly Today => Clock.Today;

    public InMemoryPersonRepository Persons { get; } = new();

    public InMemoryDailyPuzzleRepository Puzzles { get; } = new();

    public FakeUnitOfWork UnitOfWork { get; } = new();

    public InMemoryObjectStore Storage { get; } = new();

    public InMemoryImportJobRepository ImportJobs { get; } = new();

    public RecordingImportJobDispatcher Dispatcher { get; } = new();

    /// <summary>One notifier per test, like the app's singleton.</summary>
    public ImportJobNotifier Notifier { get; } = new();

    public IWikipediaClient Wikipedia { get; }

    /// <summary>Summarizes every text to <see cref="SummaryOf"/> unless a test says otherwise.</summary>
    public IKnowledgeSummarizer Summarizer { get; }

    public CatalogOptions Options { get; } = new();

    /// <summary>One cache for all services of a test, like the app's singleton.</summary>
    public CatalogCache Cache { get; }

    public PersonKnowledgeImporter Importer => new(
        Persons, UnitOfWork, Storage, Wikipedia, Summarizer, Cache, Clock, Microsoft.Extensions.Options.Options.Create(Options),
        NullLogger<PersonKnowledgeImporter>.Instance);

    public PersonImportScheduler Scheduler => new(
        ImportJobs, Persons, UnitOfWork, Dispatcher, Notifier, Clock, NullLogger<PersonImportScheduler>.Instance);

    public PersonCommands PersonCommands => new(
        Persons, Puzzles, UnitOfWork, Storage, Scheduler, Cache, Microsoft.Extensions.Options.Options.Create(Options),
        NullLogger<PersonCommands>.Instance);

    public PersonQueries PersonQueries => new(Persons, ImportJobs, Storage);

    /// <summary>Runs jobs over this context's fakes, as the background worker does over the app's services.</summary>
    public ImportJobProcessor Processor
    {
        get
        {
            var services = new ServiceCollection();
            services.AddSingleton<IImportJobRepository>(ImportJobs);
            services.AddSingleton<ICatalogUnitOfWork>(UnitOfWork);
            services.AddTransient(_ => Importer);
            return new ImportJobProcessor(
                services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(),
                Notifier,
                Clock,
                NullLogger<ImportJobProcessor>.Instance);
        }
    }

    /// <summary>Runs every job handed to the dispatcher so far, in order, like the worker would.</summary>
    public async Task RunDispatchedJobsAsync(CancellationToken cancellationToken)
    {
        var processor = Processor;
        foreach (var jobId in Dispatcher.Dispatched.ToList())
        {
            await processor.ProcessAsync(jobId, cancellationToken);
        }
    }

    public DailyPuzzleService PuzzleService => new(Persons, Puzzles, UnitOfWork, Cache, Clock);

    public CatalogApi Api => new(Persons, Puzzles, PuzzleService, Storage, Cache);

    public Person AddPerson(string name = "Marie Curie", bool playable = true, params string[] aliases)
    {
        var person = Person.Create(name, aliases, WikipediaArticle.Create("en", name).Value).Value;
        if (playable)
        {
            var key = $"knowledge/{person.Id}/1.txt";
            Storage.Objects[key] = (System.Text.Encoding.UTF8.GetBytes($"# {name}\n"), "text/plain; charset=utf-8");
            person.AttachKnowledge(key, 1, name.Length + 3, Now);

            var summaryKey = $"knowledge/{person.Id}/1.summary.json";
            var summary = SummaryOf($"# {name}\n");
            Storage.Objects[summaryKey] = (System.Text.Encoding.UTF8.GetBytes(summary), "application/json; charset=utf-8");
            person.AttachSummary(new PersonKnowledgeSummary(summaryKey, 1, summary.Length, Now));
        }

        Persons.Add(person);
        return person;
    }

    /// <summary>The in-memory HybridCache the app registers.</summary>
    public static HybridCache CreateHybridCache()
    {
        var services = new ServiceCollection();
        services.AddHybridCache();
        return services.BuildServiceProvider().GetRequiredService<HybridCache>();
    }

    public static string SummaryOf(string text) => $$"""{"summary":{{System.Text.Json.JsonSerializer.Serialize(text)}}}""";

    public void SummarizerFails(Error error) =>
        Summarizer.SummarizeAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result.Failure<string>(error));

    public void ArticleReturns(string text, long revisionId = 42) =>
        Wikipedia.GetArticleAsync(Arg.Any<WikipediaArticle>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success(new WikipediaArticleContent("Title", revisionId, text)));
}
