using GuessWho.Billing.Application;
using GuessWho.Billing.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Npgsql;

namespace GuessWho.Billing.Infrastructure.Persistence;

public sealed class BillingDbContext(DbContextOptions<BillingDbContext> options) : DbContext(options), IBillingUnitOfWork
{
    public const string MigrationsHistoryTable = "__ef_migrations_history";

    public DbSet<Donation> Donations => Set<Donation>();

    public async Task<bool> TrySaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException exception)
            when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            ChangeTracker.Clear();
            return false;
        }
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(BillingModule.Schema);
        modelBuilder.ApplyConfiguration(new DonationConfiguration());
    }
}

internal sealed class DonationConfiguration : IEntityTypeConfiguration<Donation>
{
    public void Configure(EntityTypeBuilder<Donation> builder)
    {
        builder.ToTable("donations");
        builder.HasKey(d => d.Id);
        builder.Property(d => d.Id).ValueGeneratedNever();
        builder.Property(d => d.Currency).HasMaxLength(3).IsRequired();
        builder.Property(d => d.Provider).HasMaxLength(20).IsRequired();
        builder.Property(d => d.CheckoutId).HasMaxLength(255);
        builder.Property(d => d.CheckoutUrl).HasMaxLength(2048);
        builder.Property(d => d.Status).HasConversion<string>().HasMaxLength(20);

        // One donation per idempotency key and player; also what concurrent double clicks collide on.
        builder.HasIndex(d => new { d.PlayerId, d.IdempotencyKey }).IsUnique();
        builder.HasIndex(d => new { d.Provider, d.CheckoutId }).IsUnique();
        // Supporter badges look up the paid donations of users.
        builder.HasIndex(d => d.UserId).HasFilter("status = 'Paid'");
    }
}

internal sealed class DonationRepository(BillingDbContext db) : IDonationRepository
{
    public Task<Donation?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.Donations.SingleOrDefaultAsync(d => d.Id == id, cancellationToken);

    public Task<Donation?> GetByIdempotencyKeyAsync(Guid playerId, Guid idempotencyKey, CancellationToken cancellationToken) =>
        db.Donations.SingleOrDefaultAsync(d => d.PlayerId == playerId && d.IdempotencyKey == idempotencyKey, cancellationToken);

    public Task<Donation?> GetByCheckoutAsync(string provider, string checkoutId, CancellationToken cancellationToken) =>
        db.Donations.SingleOrDefaultAsync(d => d.Provider == provider && d.CheckoutId == checkoutId, cancellationToken);

    public async Task<IReadOnlySet<Guid>> GetPayingUsersAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken)
    {
        var paying = await db.Donations
            .AsNoTracking()
            .Where(d => d.Status == DonationStatus.Paid && d.UserId != null && userIds.Contains(d.UserId.Value))
            .Select(d => d.UserId!.Value)
            .Distinct()
            .ToListAsync(cancellationToken);
        return paying.ToHashSet();
    }

    public void Add(Donation donation) => db.Donations.Add(donation);
}

/// <summary>Lets <c>dotnet ef</c> create migrations without starting the application.</summary>
internal sealed class BillingDbContextFactory : IDesignTimeDbContextFactory<BillingDbContext>
{
    public BillingDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<BillingDbContext>();
        BillingModule.ConfigureDbContext(options, "Host=localhost;Database=guesswho");
        return new BillingDbContext(options.Options);
    }
}
