using System.Collections.Concurrent;
using GuessWho.Catalog.Application.Abstractions;
using GuessWho.Catalog.Domain.Imports;
using GuessWho.Catalog.Domain.Persons;
using GuessWho.Catalog.Domain.Puzzles;

namespace GuessWho.Catalog.UnitTests.Application;

internal sealed class InMemoryPersonRepository : IPersonRepository
{
    public List<Person> Items { get; } = [];

    public Task<Person?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(Items.SingleOrDefault(p => p.Id == id));

    public Task<IReadOnlyList<Person>> ListAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Person>>(Items.OrderBy(p => p.DisplayName).ToList());

    public Task<IReadOnlyList<Guid>> GetPlayableIdsAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Guid>>(Items.Where(p => p.IsPlayable).Select(p => p.Id).ToList());

    public void Add(Person person) => Items.Add(person);

    public void Remove(Person person) => Items.Remove(person);
}

internal sealed class InMemoryDailyPuzzleRepository : IDailyPuzzleRepository
{
    public List<DailyPuzzle> Items { get; } = [];

    /// <summary>Simulates another request storing a puzzle for the same date first.</summary>
    public DailyPuzzle? ConcurrentWinner { get; set; }

    public Task<DailyPuzzle?> GetAsync(DateOnly date, CancellationToken cancellationToken) =>
        Task.FromResult(Items.SingleOrDefault(p => p.Date == date));

    public Task<IReadOnlyList<DailyPuzzle>> ListAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<DailyPuzzle>>(
            Items.Where(p => p.Date >= from && p.Date <= to).OrderBy(p => p.Date).ToList());

    public Task<IReadOnlyDictionary<Guid, DateOnly>> GetLastUsedAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<Guid, DateOnly>>(
            Items.GroupBy(p => p.PersonId).ToDictionary(g => g.Key, g => g.Max(p => p.Date)));

    public Task<bool> IsPersonScheduledAsync(Guid personId, CancellationToken cancellationToken) =>
        Task.FromResult(Items.Any(p => p.PersonId == personId));

    public void Add(DailyPuzzle puzzle) => Items.Add(puzzle);

    public Task<bool> TryAddAndSaveAsync(DailyPuzzle puzzle, CancellationToken cancellationToken)
    {
        if (ConcurrentWinner is not null)
        {
            Items.Add(ConcurrentWinner);
            ConcurrentWinner = null;
        }

        if (Items.Any(p => p.Date == puzzle.Date))
        {
            return Task.FromResult(false);
        }

        Items.Add(puzzle);
        return Task.FromResult(true);
    }
}

internal sealed class FakeUnitOfWork : ICatalogUnitOfWork
{
    public int SaveCount { get; private set; }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        SaveCount++;
        return Task.CompletedTask;
    }
}

internal sealed class InMemoryObjectStore : IObjectStore
{
    public Dictionary<string, (byte[] Content, string ContentType)> Objects { get; } = [];

    public List<string> Deleted { get; } = [];

    /// <summary>Keys read, in order, to tell cache hits from storage reads.</summary>
    public ConcurrentQueue<string> Reads { get; } = new();

    /// <summary>When set, reads wait for it, to hold a read in flight.</summary>
    public TaskCompletionSource? ReadGate { get; set; }

    public async Task PutAsync(string key, Stream content, string contentType, CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, cancellationToken);
        Objects[key] = (buffer.ToArray(), contentType);
    }

    public async Task<StoredObject?> GetAsync(string key, CancellationToken cancellationToken)
    {
        Reads.Enqueue(key);
        if (ReadGate is { } gate)
        {
            await gate.Task.WaitAsync(cancellationToken);
        }

        return Objects.TryGetValue(key, out var value)
            ? new StoredObject(new MemoryStream(value.Content), value.ContentType)
            : null;
    }

    public Task DeleteAsync(string key, CancellationToken cancellationToken)
    {
        Deleted.Add(key);
        Objects.Remove(key);
        return Task.CompletedTask;
    }

    public string Text(string key) => System.Text.Encoding.UTF8.GetString(Objects[key].Content);
}

internal sealed class InMemoryImportJobRepository : IImportJobRepository
{
    public List<PersonImportJob> Items { get; } = [];

    /// <summary>Simulates another worker claiming every job first.</summary>
    public bool ClaimedElsewhere { get; set; }

    public Task<PersonImportJob?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(Items.SingleOrDefault(j => j.Id == id));

    public Task<PersonImportJob?> GetLatestAsync(Guid personId, CancellationToken cancellationToken) =>
        Task.FromResult(Items.Where(j => j.PersonId == personId).OrderByDescending(j => j.CreatedAt).ThenByDescending(j => j.Id).FirstOrDefault());

    public Task<IReadOnlyList<PersonImportJob>> ListUnfinishedAsync(Guid personId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<PersonImportJob>>(
            Items.Where(j => j.PersonId == personId && !j.IsFinished).OrderBy(j => j.CreatedAt).ToList());

    public Task<IReadOnlyList<Guid>> ListQueuedIdsAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Guid>>(
            Items.Where(j => j.Status == ImportJobStatus.Queued).OrderBy(j => j.CreatedAt).Select(j => j.Id).ToList());

    public Task<IReadOnlySet<Guid>> GetPersonsWithUnfinishedJobsAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlySet<Guid>>(Items.Where(j => !j.IsFinished).Select(j => j.PersonId).ToHashSet());

    public void Add(PersonImportJob job) => Items.Add(job);

    public Task<bool> TryClaimAsync(Guid id, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var job = Items.SingleOrDefault(j => j.Id == id);
        if (ClaimedElsewhere || job is not { Status: ImportJobStatus.Queued })
        {
            return Task.FromResult(false);
        }

        job.Start(now);
        return Task.FromResult(true);
    }

    public Task<int> RequeueRunningAsync(CancellationToken cancellationToken)
    {
        var running = Items.Where(j => j.Status == ImportJobStatus.Running).ToList();
        running.ForEach(j => j.Requeue());
        return Task.FromResult(running.Count);
    }
}

/// <summary>Records the job ids handed to the workers instead of running them.</summary>
internal sealed class RecordingImportJobDispatcher : IImportJobDispatcher
{
    public List<Guid> Dispatched { get; } = [];

    public void Dispatch(Guid jobId) => Dispatched.Add(jobId);
}
