using GuessWho.Game.Application;
using GuessWho.Game.Contracts;
using GuessWho.Game.Infrastructure.AnswerEngines;
using GuessWho.Game.Infrastructure.Endpoints;
using GuessWho.Game.Infrastructure.Persistence;
using GuessWho.SharedKernel;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GuessWho.Game.Infrastructure;

/// <summary>Composition entry point of the Game module.</summary>
public static class GameModule
{
    /// <summary>Database schema owned by this module.</summary>
    public const string Schema = "game";

    /// <summary>Name of the shared application database connection string.</summary>
    public const string ConnectionName = "guesswho";

    /// <summary>OpenTelemetry source of the LLM calls (prompt/response sizes, token usage, latency).</summary>
    public const string AnswerEngineTelemetrySource = "GuessWho.Game.AnswerEngine";

    public static IServiceCollection AddGameModule(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddScoped<GameService>();
        services.AddScoped<IGameApi, GameApi>();
        services.AddScoped<StatisticsReporter>();

        services.AddDbContext<GameDbContext>((provider, options) => ConfigureDbContext(
            options,
            provider.GetRequiredService<IConfiguration>().GetConnectionString(ConnectionName)
                ?? throw new InvalidOperationException($"Connection string '{ConnectionName}' is not configured.")));
        services.AddScoped<IGameUnitOfWork>(provider => provider.GetRequiredService<GameDbContext>());
        services.AddScoped<IGameSessionRepository, GameSessionRepository>();
        services.AddHealthChecks().AddDbContextCheck<GameDbContext>("game-db");

        // Answer engine: the provider is configuration only. Invalid settings stop the app at startup.
        services.AddOptions<AnswerEngineOptions>().BindConfiguration(AnswerEngineOptions.SectionName).ValidateOnStart();
        services.AddSingleton<IValidateOptions<AnswerEngineOptions>, ValidateAnswerEngineOptions>();
        services.AddSingleton<IChatClient>(provider =>
            ChatClientFactory.Create(provider.GetRequiredService<IOptions<AnswerEngineOptions>>().Value)
                .AsBuilder()
                .UseOpenTelemetry(provider.GetService<ILoggerFactory>(), AnswerEngineTelemetrySource)
                .Build(provider));

        // Every answer goes through the shared answer cache. In memory only; an IDistributedCache registered in the
        // host (e.g. Redis) becomes its shared second level without code changes.
        services.AddHybridCache();
        services.AddSingleton<IAnswerEngine>(provider => new CachingAnswerEngine(
            CreateAnswerEngine(provider),
            provider.GetRequiredService<HybridCache>(),
            provider.GetRequiredService<IClock>()));

        services.AddHostedService<GameInitializer>();

        return services;
    }

    public static IEndpointRouteBuilder MapGameEndpoints(this IEndpointRouteBuilder endpoints)
    {
        GameEndpoints.Map(endpoints);

        return endpoints;
    }

    private static IAnswerEngine CreateAnswerEngine(IServiceProvider provider) =>
        provider.GetRequiredService<IOptions<AnswerEngineOptions>>().Value.Provider switch
        {
            AnswerEngineProvider.Fake => new FakeAnswerEngine(),
            AnswerEngineProvider.Jev => new JevAnswerEngine(
                // Its own client: the engine applies its own timeout, and a retrying handler would multiply it.
                new HttpClient { Timeout = Timeout.InfiniteTimeSpan },
                provider.GetRequiredService<IOptions<AnswerEngineOptions>>(),
                provider.GetRequiredService<IClock>(),
                provider.GetRequiredService<ILogger<JevAnswerEngine>>()),
            _ => new LlmAnswerEngine(
                provider.GetRequiredService<IChatClient>(),
                provider.GetRequiredService<IOptions<AnswerEngineOptions>>(),
                provider.GetRequiredService<IClock>(),
                provider.GetRequiredService<ILogger<LlmAnswerEngine>>()),
        };

    internal static void ConfigureDbContext(DbContextOptionsBuilder options, string connectionString) =>
        options
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable(GameDbContext.MigrationsHistoryTable, Schema))
            .UseSnakeCaseNamingConvention();
}
