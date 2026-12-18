using GuessWho.Catalog.Application.Abstractions;
using GuessWho.Catalog.Application.Imports;
using GuessWho.Catalog.Domain.Imports;
using GuessWho.Catalog.Domain.Persons;
using GuessWho.SharedKernel;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace GuessWho.Catalog.UnitTests.Application;

public class ImportJobProcessorTests
{
    private readonly CatalogTestContext _context = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private PersonImportJob Queue(Person person, ImportJobKind kind = ImportJobKind.Import)
    {
        var job = PersonImportJob.Create(person.Id, kind, CatalogTestContext.Now);
        _context.ImportJobs.Add(job);
        return job;
    }

    [Fact]
    public async Task Import_StoresTheArticleAndSummary_AndSucceeds()
    {
        var person = _context.AddPerson(playable: false);
        _context.ArticleReturns("# Marie Curie\n", revisionId: 12);
        var job = Queue(person);

        await _context.Processor.ProcessAsync(job.Id, Ct);

        job.Status.ShouldBe(ImportJobStatus.Succeeded);
        job.Attempts.ShouldBe(1);
        job.StartedAt.ShouldBe(CatalogTestContext.Now);
        job.FinishedAt.ShouldBe(CatalogTestContext.Now);
        person.Knowledge!.RevisionId.ShouldBe(12);
        person.IsPlayable.ShouldBeTrue();
    }

    [Fact]
    public async Task Import_WhoseSummaryFails_FailsWithTheSummaryError_AndKeepsTheArticle()
    {
        var person = _context.AddPerson(playable: false);
        _context.ArticleReturns("# Marie Curie\n");
        _context.SummarizerFails(KnowledgeSummaryErrors.TimedOut);
        var job = Queue(person);

        await _context.Processor.ProcessAsync(job.Id, Ct);

        job.Status.ShouldBe(ImportJobStatus.Failed);
        job.ErrorCode.ShouldBe(KnowledgeSummaryErrors.TimedOut.Code);
        job.ErrorDescription.ShouldBe(KnowledgeSummaryErrors.TimedOut.Description);
        person.Knowledge.ShouldNotBeNull();
        person.Summary.ShouldBeNull();
    }

    [Fact]
    public async Task Summarize_SummarizesTheStoredArticleWithoutWikipedia()
    {
        var person = _context.AddPerson();
        var job = Queue(person, ImportJobKind.Summarize);

        await _context.Processor.ProcessAsync(job.Id, Ct);

        job.Status.ShouldBe(ImportJobStatus.Succeeded);
        await _context.Summarizer.Received(1).SummarizeAsync(person.DisplayName, Arg.Any<string>(), Arg.Any<CancellationToken>());
        await _context.Wikipedia.DidNotReceive().GetArticleAsync(Arg.Any<WikipediaArticle>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UnexpectedException_FailsTheJobInsteadOfStoppingTheWorker()
    {
        var person = _context.AddPerson(playable: false);
        _context.Wikipedia.GetArticleAsync(Arg.Any<WikipediaArticle>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("boom"));
        var job = Queue(person);

        await _context.Processor.ProcessAsync(job.Id, Ct);

        job.Status.ShouldBe(ImportJobStatus.Failed);
        job.ErrorCode.ShouldBe(ImportJobProcessor.Unexpected.Code);
    }

    [Fact]
    public async Task Shutdown_LeavesTheJobRunning_SoItIsQueuedAgainOnTheNextStart()
    {
        var person = _context.AddPerson(playable: false);
        using var shutdown = new CancellationTokenSource();
        _context.Wikipedia.GetArticleAsync(Arg.Any<WikipediaArticle>(), Arg.Any<CancellationToken>())
            .Returns(async call =>
            {
                await shutdown.CancelAsync();
                call.ArgAt<CancellationToken>(1).ThrowIfCancellationRequested();
                return Result.Success(new WikipediaArticleContent("t", 1, "x"));
            });
        var job = Queue(person);

        await Should.ThrowAsync<OperationCanceledException>(() => _context.Processor.ProcessAsync(job.Id, shutdown.Token));

        job.Status.ShouldBe(ImportJobStatus.Running);
        (await _context.ImportJobs.RequeueRunningAsync(Ct)).ShouldBe(1);
        job.Status.ShouldBe(ImportJobStatus.Queued);
    }

    [Fact]
    public async Task JobClaimedByAnotherWorker_IsNotRun()
    {
        var person = _context.AddPerson(playable: false);
        var job = Queue(person);
        _context.ImportJobs.ClaimedElsewhere = true;

        await _context.Processor.ProcessAsync(job.Id, Ct);

        job.Status.ShouldBe(ImportJobStatus.Queued);
        await _context.Wikipedia.DidNotReceive().GetArticleAsync(Arg.Any<WikipediaArticle>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task FinishedOrUnknownJobs_AreIgnored()
    {
        var person = _context.AddPerson();
        var job = Queue(person, ImportJobKind.Summarize);
        await _context.Processor.ProcessAsync(job.Id, Ct);

        await _context.Processor.ProcessAsync(job.Id, Ct);
        await _context.Processor.ProcessAsync(Guid.NewGuid(), Ct);

        job.Attempts.ShouldBe(1);
        await _context.Summarizer.Received(1).SummarizeAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task EveryStatusChange_IsPublished()
    {
        var person = _context.AddPerson(playable: false);
        _context.ArticleReturns("# Marie Curie\n");
        using var listening = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var updates = _context.Notifier.Subscribe(listening.Token);

        var created = await _context.PersonCommands.QueueImportAsync(person.Id, ImportJobKind.Import, Ct);
        await _context.RunDispatchedJobsAsync(Ct);

        var received = new List<ImportJobDetails>();
        await foreach (var update in updates)
        {
            received.Add(update);
            if (received.Count == 3)
            {
                break;
            }
        }

        received.Select(u => u.Status).ShouldBe([ImportJobStatus.Queued, ImportJobStatus.Running, ImportJobStatus.Succeeded]);
        received.ShouldAllBe(u => u.Id == created.Value.Id && u.PersonId == person.Id);
    }

    [Fact]
    public async Task Backfill_QueuesSummariesOfStoredArticlesWithoutOne_UnlessAJobIsPending()
    {
        var unsummarized = _context.AddPerson("Ada Lovelace", playable: false);
        unsummarized.AttachKnowledge("knowledge/ada.txt", 1, 10, CatalogTestContext.Now);
        var busy = _context.AddPerson("Alan Turing", playable: false);
        busy.AttachKnowledge("knowledge/alan.txt", 1, 10, CatalogTestContext.Now);
        Queue(busy);
        _context.AddPerson("Marie Curie");
        _context.AddPerson("Grace Hopper", playable: false);

        var queued = await _context.Scheduler.ScheduleMissingSummariesAsync(Ct);

        queued.ShouldBe(1);
        var job = _context.ImportJobs.Items.Single(j => j.PersonId == unsummarized.Id);
        job.Kind.ShouldBe(ImportJobKind.Summarize);
        _context.Dispatcher.Dispatched.ShouldBe([job.Id]);
    }
}
