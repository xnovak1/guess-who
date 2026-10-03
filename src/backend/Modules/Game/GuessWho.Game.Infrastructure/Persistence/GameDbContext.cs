using GuessWho.Game.Application;
using GuessWho.Game.Contracts;
using GuessWho.Game.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Npgsql;

namespace GuessWho.Game.Infrastructure.Persistence;

public sealed class GameDbContext(DbContextOptions<GameDbContext> options) : DbContext(options), IGameUnitOfWork
{
    public const string MigrationsHistoryTable = "__ef_migrations_history";

    public DbSet<GameSession> Sessions => Set<GameSession>();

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
        modelBuilder.HasDefaultSchema(GameModule.Schema);
        modelBuilder.ApplyConfiguration(new GameSessionConfiguration());
    }
}

internal sealed class GameSessionConfiguration : IEntityTypeConfiguration<GameSession>
{
    public void Configure(EntityTypeBuilder<GameSession> builder)
    {
        builder.ToTable("game_sessions");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.Status).HasConversion<string>().HasMaxLength(20);

        // One session per player and day; also what concurrent first questions collide on.
        builder.HasIndex(s => new { s.PlayerId, s.PuzzleDate }).IsUnique();
        builder.HasIndex(s => s.PuzzleDate);

        builder.OwnsMany(s => s.Questions, question =>
        {
            question.ToTable("game_questions");
            question.WithOwner().HasForeignKey("SessionId");
            // Concurrent questions in one session collide on the number instead of both being stored.
            question.HasKey("SessionId", nameof(GameQuestion.Number));
            question.Property(q => q.Number).ValueGeneratedNever();
            question.Property(q => q.Text).HasMaxLength(GameSession.MaxQuestionLength).IsRequired();
            question.Property(q => q.Answer).HasConversion<string>().HasMaxLength(20);
        });
        builder.Navigation(s => s.Questions).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class GameSessionRepository(GameDbContext db) : IGameSessionRepository
{
    public Task<GameSession?> GetAsync(Guid playerId, DateOnly date, CancellationToken cancellationToken) =>
        db.Sessions.SingleOrDefaultAsync(s => s.PlayerId == playerId && s.PuzzleDate == date, cancellationToken);

    public async Task<IReadOnlyList<GameSession>> ListByPlayerAsync(Guid playerId, CancellationToken cancellationToken) =>
        await db.Sessions.Where(s => s.PlayerId == playerId).ToListAsync(cancellationToken);

    public void Add(GameSession session) => db.Sessions.Add(session);

    public void Remove(GameSession session) => db.Sessions.Remove(session);

    public async Task<IReadOnlyList<GameResultDto>> ExportResultsAsync(CancellationToken cancellationToken) =>
        await db.Sessions
            .AsNoTracking()
            .Select(s => new GameResultDto(s.PlayerId, s.PuzzleDate, s.Status == GameStatus.Solved, s.Questions.Count))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<DailyGameSummaryDto>> GetDailySummariesAsync(
        DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        var days = await db.Sessions
            .AsNoTracking()
            .Where(s => s.PuzzleDate >= from && s.PuzzleDate <= to && s.Questions.Any())
            .GroupBy(s => s.PuzzleDate)
            .Select(g => new
            {
                Date = g.Key,
                Players = g.Count(),
                Solved = g.Count(s => s.Status == GameStatus.Solved),
                SolvedQuestions = g.Where(s => s.Status == GameStatus.Solved).Sum(s => s.Questions.Count),
            })
            .OrderBy(d => d.Date)
            .ToListAsync(cancellationToken);

        return days
            .Select(d => new DailyGameSummaryDto(
                d.Date,
                d.Players,
                d.Solved,
                d.Solved == 0 ? null : Math.Round((double)d.SolvedQuestions / d.Solved, 1)))
            .ToList();
    }
}

/// <summary>Lets <c>dotnet ef</c> create migrations without starting the application.</summary>
internal sealed class GameDbContextFactory : IDesignTimeDbContextFactory<GameDbContext>
{
    public GameDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<GameDbContext>();
        GameModule.ConfigureDbContext(options, "Host=localhost;Database=guesswho");
        return new GameDbContext(options.Options);
    }
}
