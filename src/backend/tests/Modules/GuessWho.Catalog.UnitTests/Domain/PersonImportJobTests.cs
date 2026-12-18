using GuessWho.Catalog.Domain.Imports;
using GuessWho.SharedKernel;

namespace GuessWho.Catalog.UnitTests.Domain;

public class PersonImportJobTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 1, 9, 30, 0, TimeSpan.Zero);

    [Fact]
    public void Create_IsQueued()
    {
        var personId = Guid.NewGuid();

        var job = PersonImportJob.Create(personId, ImportJobKind.Import, Now);

        job.PersonId.ShouldBe(personId);
        job.Status.ShouldBe(ImportJobStatus.Queued);
        job.Attempts.ShouldBe(0);
        job.CreatedAt.ShouldBe(Now);
        job.IsFinished.ShouldBeFalse();
    }

    [Fact]
    public void Lifecycle_RecordsAttemptsTimesAndTheError()
    {
        var job = PersonImportJob.Create(Guid.NewGuid(), ImportJobKind.Import, Now);

        job.Start(Now.AddSeconds(1));
        job.Requeue();
        job.Start(Now.AddSeconds(2));
        job.Fail(Error.Unavailable("wikipedia.unavailable", "Down"), Now.AddSeconds(3));

        job.Attempts.ShouldBe(2);
        job.StartedAt.ShouldBe(Now.AddSeconds(2));
        job.FinishedAt.ShouldBe(Now.AddSeconds(3));
        job.Status.ShouldBe(ImportJobStatus.Failed);
        job.ErrorCode.ShouldBe("wikipedia.unavailable");
        job.ErrorDescription.ShouldBe("Down");
        job.IsFinished.ShouldBeTrue();
    }

    [Fact]
    public void Fail_TruncatesLongErrors()
    {
        var job = PersonImportJob.Create(Guid.NewGuid(), ImportJobKind.Summarize, Now);
        job.Start(Now);

        job.Fail(Error.Unexpected("x", new string('a', 5000)), Now);

        job.ErrorDescription!.Length.ShouldBe(PersonImportJob.MaxErrorDescriptionLength);
    }

    [Fact]
    public void InvalidTransitions_Throw()
    {
        var job = PersonImportJob.Create(Guid.NewGuid(), ImportJobKind.Import, Now);

        Should.Throw<InvalidOperationException>(() => job.Succeed(Now));
        Should.Throw<InvalidOperationException>(() => job.Requeue());
        job.Start(Now);
        Should.Throw<InvalidOperationException>(() => job.Start(Now));
        job.Succeed(Now);
        Should.Throw<InvalidOperationException>(() => job.Fail(Error.Unexpected("x", "y"), Now));
    }

    [Theory]
    [InlineData(ImportJobKind.Import, ImportJobKind.Import, true)]
    [InlineData(ImportJobKind.Import, ImportJobKind.Summarize, true)]
    [InlineData(ImportJobKind.Summarize, ImportJobKind.Summarize, true)]
    [InlineData(ImportJobKind.Summarize, ImportJobKind.Import, false)]
    public void Covers_AQueuedJobCoversTheSameOrLessWork(ImportJobKind queued, ImportJobKind requested, bool covers)
    {
        var job = PersonImportJob.Create(Guid.NewGuid(), queued, Now);

        job.Covers(requested).ShouldBe(covers);

        job.Start(Now);
        job.Covers(requested).ShouldBeFalse();
    }
}
