using GuessWho.Statistics.Application;
using GuessWho.Statistics.Contracts;
using GuessWho.Statistics.Infrastructure.Endpoints;
using GuessWho.Statistics.Infrastructure.Persistence;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace GuessWho.Statistics.Infrastructure;

/// <summary>Composition entry point of the Statistics module.</summary>
public static class StatisticsModule
{
    /// <summary>Database schema owned by this module.</summary>
    public const string Schema = "statistics";

    /// <summary>Name of the shared application database connection string.</summary>
    public const string ConnectionName = "guesswho";

    public static IServiceCollection AddStatisticsModule(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddDbContext<StatisticsDbContext>((provider, options) => ConfigureDbContext(
            options,
            provider.GetRequiredService<IConfiguration>().GetConnectionString(ConnectionName)
                ?? throw new InvalidOperationException($"Connection string '{ConnectionName}' is not configured.")));
        services.AddHealthChecks().AddDbContextCheck<StatisticsDbContext>("statistics-db");

        services.AddScoped<IPlayerResultStore, PlayerResultStore>();
        services.AddScoped<IStatisticsApi, StatisticsApi>();
        services.AddScoped<StatisticsService>();
        services.AddScoped<AdminStatisticsService>();
        services.AddHostedService<StatisticsInitializer>();

        return services;
    }

    public static IEndpointRouteBuilder MapStatisticsEndpoints(this IEndpointRouteBuilder endpoints)
    {
        StatisticsEndpoints.Map(endpoints);

        return endpoints;
    }

    internal static void ConfigureDbContext(DbContextOptionsBuilder options, string connectionString) =>
        options
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable(StatisticsDbContext.MigrationsHistoryTable, Schema))
            .UseSnakeCaseNamingConvention();
}
