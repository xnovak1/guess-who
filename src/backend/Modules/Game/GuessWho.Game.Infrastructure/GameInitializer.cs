using GuessWho.Game.Infrastructure.AnswerEngines;
using GuessWho.Game.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GuessWho.Game.Infrastructure;

/// <summary>Applies the Game migrations on startup and reports which answer engine is in use.</summary>
internal sealed partial class GameInitializer(
    IServiceProvider services,
    IConfiguration configuration,
    IOptions<AnswerEngineOptions> answerEngine,
    ILogger<GameInitializer> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (configuration.GetValue("Database:MigrateOnStartup", defaultValue: true))
        {
            await using var scope = services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<GameDbContext>().Database.MigrateAsync(cancellationToken);
        }

        if (answerEngine.Value.Provider == AnswerEngineProvider.Fake)
        {
            LogFakeEngine();
        }
        else
        {
            LogEngine(answerEngine.Value.Provider, answerEngine.Value.Model, answerEngine.Value.Endpoint ?? "default");
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    [LoggerMessage(Level = LogLevel.Warning, Message = "Using the FAKE answer engine (keyword matching, no LLM). Configure the AnswerEngine section for real answers.")]
    private partial void LogFakeEngine();

    [LoggerMessage(Level = LogLevel.Information, Message = "Answer engine: {Provider}, model {Model}, endpoint {Endpoint}")]
    private partial void LogEngine(AnswerEngineProvider provider, string? model, string endpoint);
}
