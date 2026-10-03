using GuessWho.Statistics.Application;
using GuessWho.Statistics.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace GuessWho.Statistics.Infrastructure.Persistence;

public sealed class StatisticsDbContext(DbContextOptions<StatisticsDbContext> options) : DbContext(options)
{
    public const string MigrationsHistoryTable = "__ef_migrations_history";

    public DbSet<PlayerDailyResult> Results => Set<PlayerDailyResult>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(StatisticsModule.Schema);
        modelBuilder.Entity<PlayerDailyResult>(result =>
        {
            result.ToTable("player_daily_results");
            result.HasKey(r => new { r.PlayerId, r.Date });
            // Comparisons read all players' days in a date range.
            result.HasIndex(r => new { r.Date, r.Solved });
        });
    }
}

internal sealed class PlayerResultStore(StatisticsDbContext db) : IPlayerResultStore
{
    // Repeated and out-of-order reports converge: counts only grow and a solved day stays solved.
    public async Task RecordAsync(PlayerDailyResult result, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(result);

        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO statistics.player_daily_results AS r (player_id, date, solved, question_count)
            VALUES ({result.PlayerId}, {result.Date}, {result.Solved}, {result.QuestionCount})
            ON CONFLICT (player_id, date) DO UPDATE
            SET solved = r.solved OR excluded.solved,
                question_count = GREATEST(r.question_count, excluded.question_count)
            """,
            cancellationToken);
    }

    public async Task MergeAsync(
        Guid removedPlayerId, IReadOnlyList<PlayerDailyResult> replacements, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(replacements);

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.Results.Where(r => r.PlayerId == removedPlayerId).ExecuteDeleteAsync(cancellationToken);
        foreach (var result in replacements)
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"""
                INSERT INTO statistics.player_daily_results (player_id, date, solved, question_count)
                VALUES ({result.PlayerId}, {result.Date}, {result.Solved}, {result.QuestionCount})
                ON CONFLICT (player_id, date) DO UPDATE
                SET solved = excluded.solved, question_count = excluded.question_count
                """,
                cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<PlayerDailyResult>> GetByPlayerAsync(Guid playerId, CancellationToken cancellationToken) =>
        await db.Results.AsNoTracking().Where(r => r.PlayerId == playerId).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<PlayerDailyResult>> GetSolvedAsync(
        DateOnly? from, DateOnly to, CancellationToken cancellationToken)
    {
        var query = db.Results.AsNoTracking().Where(r => r.Solved && r.Date <= to);
        if (from is { } start)
        {
            query = query.Where(r => r.Date >= start);
        }

        return await query.ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<PlayerDailyResult>> GetRangeAsync(
        DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        await db.Results.AsNoTracking().Where(r => r.Date >= from && r.Date <= to).ToListAsync(cancellationToken);

    public async Task<ResultTotals> GetTotalsAsync(CancellationToken cancellationToken)
    {
        var players = await db.Results.Select(r => r.PlayerId).Distinct().CountAsync(cancellationToken);
        var games = await db.Results.CountAsync(cancellationToken);
        var solved = await db.Results.CountAsync(r => r.Solved, cancellationToken);
        return new ResultTotals(players, games, solved);
    }
}

/// <summary>Lets <c>dotnet ef</c> create migrations without starting the application.</summary>
internal sealed class StatisticsDbContextFactory : IDesignTimeDbContextFactory<StatisticsDbContext>
{
    public StatisticsDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<StatisticsDbContext>();
        StatisticsModule.ConfigureDbContext(options, "Host=localhost;Database=guesswho");
        return new StatisticsDbContext(options.Options);
    }
}
