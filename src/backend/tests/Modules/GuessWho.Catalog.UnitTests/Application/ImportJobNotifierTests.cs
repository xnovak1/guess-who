using GuessWho.Catalog.Application.Imports;
using GuessWho.Catalog.Domain.Imports;

namespace GuessWho.Catalog.UnitTests.Application;

public class ImportJobNotifierTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static ImportJobDetails Update(ImportJobStatus status) => new(
        Guid.NewGuid(), Guid.NewGuid(), ImportJobKind.Import, status, 0, null, CatalogTestContext.Now, null, null);

    [Fact]
    public async Task EveryListener_GetsWhatIsPublishedAfterItSubscribed()
    {
        var notifier = new ImportJobNotifier();
        notifier.Publish(Update(ImportJobStatus.Queued));
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var first = notifier.Subscribe(stop.Token).GetAsyncEnumerator(Ct);
        var second = notifier.Subscribe(stop.Token).GetAsyncEnumerator(Ct);

        var running = Update(ImportJobStatus.Running);
        notifier.Publish(running);

        (await first.MoveNextAsync()).ShouldBeTrue();
        first.Current.ShouldBe(running);
        (await second.MoveNextAsync()).ShouldBeTrue();
        second.Current.ShouldBe(running);
        notifier.ListenerCount.ShouldBe(2);

        await stop.CancelAsync();
        await Should.ThrowAsync<OperationCanceledException>(async () => await first.MoveNextAsync());
        notifier.ListenerCount.ShouldBe(0);
    }

    [Fact]
    public async Task ASlowListener_KeepsTheNewestUpdates()
    {
        var notifier = new ImportJobNotifier();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var listener = notifier.Subscribe(stop.Token).GetAsyncEnumerator(Ct);

        var updates = Enumerable.Range(0, ImportJobNotifier.ListenerBuffer + 10).Select(_ => Update(ImportJobStatus.Queued)).ToList();
        updates.ForEach(notifier.Publish);

        (await listener.MoveNextAsync()).ShouldBeTrue();
        listener.Current.ShouldBe(updates[10]);
        await stop.CancelAsync();
    }
}
