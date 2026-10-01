using GuessWho.Game.Contracts;
using GuessWho.Statistics.Application;
using GuessWho.Statistics.Domain;
using GuessWho.Statistics.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace GuessWho.Statistics.Infrastructure;

/// <summary>
/// Applies the Statistics migrations. When the statistics are empty but games exist (e.g. games played
/// before this module recorded anything), rebuilds them from the Game module once.
/// </summary>
internal sealed partial class StatisticsInitializer(
    IServiceProvider services,
    IConfiguration configuration,
    ILogger<StatisticsInitializer> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (!configuration.GetValue("Database:MigrateOnStartup", defaultValue: true))
        {
            return;
        }

        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<StatisticsDbContext>();
        await db.Database.MigrateAsync(cancellationToken);

        if (await db.Results.AnyAsync(cancellationToken))
        {
            return;
        }

        // Game's own migrations run in its initializer, which is registered (and so started) first.
        var games = await scope.ServiceProvider.GetRequiredService<IGameApi>().ExportResultsAsync(cancellationToken);
        var store = scope.ServiceProvider.GetRequiredService<IPlayerResultStore>();
        foreach (var game in games.Where(g => g.QuestionCount > 0))
        {
            await store.RecordAsync(
                new PlayerDailyResult(game.PlayerId, game.Date, game.Solved, game.QuestionCount), cancellationToken);
        }

        if (games.Count > 0)
        {
            LogBackfilled(games.Count);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    [LoggerMessage(Level = LogLevel.Information, Message = "Rebuilt statistics from {Count} existing game(s)")]
    private partial void LogBackfilled(int count);
}
