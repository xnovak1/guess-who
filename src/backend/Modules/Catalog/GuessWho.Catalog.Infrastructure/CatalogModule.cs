using Amazon.S3;
using GuessWho.Catalog.Application;
using GuessWho.Catalog.Application.Abstractions;
using GuessWho.Catalog.Application.Dashboard;
using GuessWho.Catalog.Infrastructure.Endpoints;
using GuessWho.Catalog.Infrastructure.Persistence;
using GuessWho.Catalog.Infrastructure.Seeding;
using GuessWho.Catalog.Infrastructure.Storage;
using GuessWho.Catalog.Infrastructure.Wikipedia;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GuessWho.Catalog.Infrastructure;

/// <summary>Composition entry point of the Catalog module.</summary>
public static class CatalogModule
{
    /// <summary>Database schema owned by this module.</summary>
    public const string Schema = "catalog";

    /// <summary>Name of the shared application database connection string.</summary>
    public const string ConnectionName = "guesswho";

    public static IServiceCollection AddCatalogModule(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddOptions<CatalogOptions>().BindConfiguration(CatalogOptions.SectionName);
        services.AddOptions<CatalogSeedOptions>().BindConfiguration(CatalogSeedOptions.SectionName);
        services.AddOptions<WikipediaOptions>().BindConfiguration(WikipediaOptions.SectionName);
        services.AddCatalogApplication();

        // Persistence. The connection string is resolved lazily so hosts and tests can supply it late.
        services.AddDbContext<CatalogDbContext>((provider, options) => ConfigureDbContext(
            options,
            provider.GetRequiredService<IConfiguration>().GetConnectionString(ConnectionName)
                ?? throw new InvalidOperationException($"Connection string '{ConnectionName}' is not configured.")));
        services.AddScoped<ICatalogUnitOfWork>(provider => provider.GetRequiredService<CatalogDbContext>());
        services.AddScoped<IPersonRepository, PersonRepository>();
        services.AddScoped<IDailyPuzzleRepository, DailyPuzzleRepository>();
        services.AddScoped<IPersonOverviewReader, PersonOverviewReader>();
        services.AddHealthChecks().AddDbContextCheck<CatalogDbContext>("catalog-db");

        // Object storage. Missing settings stop the app at startup instead of failing the first upload.
        services.AddOptions<S3Options>().ValidateOnStart();
        services.AddSingleton<IConfigureOptions<S3Options>, ConfigureS3Options>();
        services.AddSingleton<IValidateOptions<S3Options>, ValidateS3Options>();
        services.AddSingleton<IAmazonS3>(provider =>
            S3ObjectStore.CreateClient(provider.GetRequiredService<IOptions<S3Options>>().Value));
        services.AddSingleton<S3ObjectStore>();
        services.AddSingleton<IObjectStore>(provider => provider.GetRequiredService<S3ObjectStore>());

        // Wikipedia.
        services.AddHttpClient<IWikipediaClient, WikipediaClient>((provider, http) =>
        {
            http.DefaultRequestHeaders.UserAgent.ParseAdd(
                provider.GetRequiredService<IOptions<WikipediaOptions>>().Value.UserAgent);
        });

        services.AddHostedService<CatalogInitializer>();
        services.AddHostedService<CatalogSeeder>();

        return services;
    }

    public static IEndpointRouteBuilder MapCatalogEndpoints(this IEndpointRouteBuilder endpoints)
    {
        AdminCatalogEndpoints.Map(endpoints);

        return endpoints;
    }

    internal static void ConfigureDbContext(DbContextOptionsBuilder options, string connectionString) =>
        options
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable(CatalogDbContext.MigrationsHistoryTable, Schema))
            .UseSnakeCaseNamingConvention();
}
