using GuessWho.Catalog.Application.Abstractions;
using GuessWho.Catalog.Domain.Imports;
using GuessWho.Catalog.Domain.Persons;
using GuessWho.Catalog.Domain.Puzzles;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace GuessWho.Catalog.Infrastructure.Persistence;

internal sealed class PersonRepository(CatalogDbContext db) : IPersonRepository
{
    public Task<Person?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.Persons.SingleOrDefaultAsync(p => p.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Person>> ListAsync(CancellationToken cancellationToken) =>
        await db.Persons.OrderBy(p => p.DisplayName).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Guid>> GetPlayableIdsAsync(CancellationToken cancellationToken) =>
        await db.Persons
            .Where(p => p.IsActive && p.Knowledge != null && p.Summary != null)
            .Select(p => p.Id)
            .ToListAsync(cancellationToken);

    public void Add(Person person) => db.Persons.Add(person);

    public void Remove(Person person) => db.Persons.Remove(person);
}

internal sealed class DailyPuzzleRepository(CatalogDbContext db) : IDailyPuzzleRepository
{
    public Task<DailyPuzzle?> GetAsync(DateOnly date, CancellationToken cancellationToken) =>
        db.DailyPuzzles.SingleOrDefaultAsync(p => p.Id == date, cancellationToken);

    public async Task<IReadOnlyList<DailyPuzzle>> ListAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        await db.DailyPuzzles
            .Where(p => p.Id >= from && p.Id <= to)
            .OrderBy(p => p.Id)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, DateOnly>> GetLastUsedAsync(CancellationToken cancellationToken) =>
        await db.DailyPuzzles
            .GroupBy(p => p.PersonId)
            .Select(g => new { PersonId = g.Key, LastUsed = g.Max(p => p.Id) })
            .ToDictionaryAsync(x => x.PersonId, x => x.LastUsed, cancellationToken);

    public Task<bool> IsPersonScheduledAsync(Guid personId, CancellationToken cancellationToken) =>
        db.DailyPuzzles.AnyAsync(p => p.PersonId == personId, cancellationToken);

    public void Add(DailyPuzzle puzzle) => db.DailyPuzzles.Add(puzzle);

    public async Task<bool> TryAddAndSaveAsync(DailyPuzzle puzzle, CancellationToken cancellationToken)
    {
        var entry = db.DailyPuzzles.Add(puzzle);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException exception)
            when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            entry.State = EntityState.Detached;
            return false;
        }
    }
}

internal sealed class ImportJobRepository(CatalogDbContext db) : IImportJobRepository
{
    public Task<PersonImportJob?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.ImportJobs.SingleOrDefaultAsync(j => j.Id == id, cancellationToken);

    public Task<PersonImportJob?> GetLatestAsync(Guid personId, CancellationToken cancellationToken) =>
        db.ImportJobs
            .Where(j => j.PersonId == personId)
            .OrderByDescending(j => j.CreatedAt)
            .ThenByDescending(j => j.Id)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<PersonImportJob>> ListUnfinishedAsync(Guid personId, CancellationToken cancellationToken) =>
        await db.ImportJobs
            .Where(j => j.PersonId == personId && (j.Status == ImportJobStatus.Queued || j.Status == ImportJobStatus.Running))
            .OrderBy(j => j.CreatedAt)
            .ThenBy(j => j.Id)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Guid>> ListQueuedIdsAsync(CancellationToken cancellationToken) =>
        await db.ImportJobs
            .Where(j => j.Status == ImportJobStatus.Queued)
            .OrderBy(j => j.CreatedAt)
            .ThenBy(j => j.Id)
            .Select(j => j.Id)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlySet<Guid>> GetPersonsWithUnfinishedJobsAsync(CancellationToken cancellationToken) =>
        (await db.ImportJobs
            .Where(j => j.Status == ImportJobStatus.Queued || j.Status == ImportJobStatus.Running)
            .Select(j => j.PersonId)
            .Distinct()
            .ToListAsync(cancellationToken))
        .ToHashSet();

    public void Add(PersonImportJob job) => db.ImportJobs.Add(job);

    public async Task<bool> TryClaimAsync(Guid id, DateTimeOffset now, CancellationToken cancellationToken) =>
        await db.ImportJobs
            .Where(j => j.Id == id && j.Status == ImportJobStatus.Queued)
            .ExecuteUpdateAsync(
                set => set
                    .SetProperty(j => j.Status, ImportJobStatus.Running)
                    .SetProperty(j => j.Attempts, j => j.Attempts + 1)
                    .SetProperty(j => j.StartedAt, (DateTimeOffset?)now),
                cancellationToken) == 1;

    public Task<int> RequeueRunningAsync(CancellationToken cancellationToken) =>
        db.ImportJobs
            .Where(j => j.Status == ImportJobStatus.Running)
            .ExecuteUpdateAsync(
                set => set
                    .SetProperty(j => j.Status, ImportJobStatus.Queued)
                    .SetProperty(j => j.StartedAt, (DateTimeOffset?)null),
                cancellationToken);
}
