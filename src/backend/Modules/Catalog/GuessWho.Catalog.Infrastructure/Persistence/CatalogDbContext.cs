using GuessWho.Catalog.Application.Abstractions;
using GuessWho.Catalog.Domain.Imports;
using GuessWho.Catalog.Domain.Persons;
using GuessWho.Catalog.Domain.Puzzles;
using Microsoft.EntityFrameworkCore;

namespace GuessWho.Catalog.Infrastructure.Persistence;

public sealed class CatalogDbContext(DbContextOptions<CatalogDbContext> options) : DbContext(options), ICatalogUnitOfWork
{
    public const string MigrationsHistoryTable = "__ef_migrations_history";

    public DbSet<Person> Persons => Set<Person>();

    public DbSet<DailyPuzzle> DailyPuzzles => Set<DailyPuzzle>();

    public DbSet<PersonImportJob> ImportJobs => Set<PersonImportJob>();

    /// <summary>Mapped for the schema only; <see cref="Storage.PostgresObjectStore"/> reads and writes it with SQL.</summary>
    internal DbSet<StoredObjectRecord> StoredObjects => Set<StoredObjectRecord>();

    Task ICatalogUnitOfWork.SaveChangesAsync(CancellationToken cancellationToken) => SaveChangesAsync(cancellationToken);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(CatalogModule.Schema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(CatalogDbContext).Assembly);
    }
}
