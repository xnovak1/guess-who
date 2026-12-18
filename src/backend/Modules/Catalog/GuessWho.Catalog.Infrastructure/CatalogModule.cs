using GuessWho.Catalog.Application;
using GuessWho.Catalog.Application.Abstractions;
using GuessWho.Catalog.Application.Dashboard;
using GuessWho.Catalog.Infrastructure.Endpoints;
using GuessWho.Catalog.Infrastructure.Imports;
using GuessWho.Catalog.Infrastructure.Persistence;
using GuessWho.Catalog.Infrastructure.Recommendations;
using GuessWho.Catalog.Infrastructure.Seeding;
using GuessWho.Catalog.Infrastructure.Storage;
using GuessWho.Catalog.Infrastructure.Summaries;
using GuessWho.Catalog.Infrastructure.Wikipedia;
using GuessWho.SharedKernel.AI;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;

namespace GuessWho.Catalog.Infrastructure;

/// <summary>Composition entry point of the Catalog module.</summary>
public static class CatalogModule
{
    /// <summary>Database schema owned by this module.</summary>
    public const string Schema = "catalog";

    /// <summary>Name of the shared application database connection string.</summary>
    public const string ConnectionName = "guesswho";

    /// <summary>OpenTelemetry source of the summarizer LLM calls (prompt/response sizes, token usage, latency).</summary>
    public const string KnowledgeSummarizerTelemetrySource = "GuessWho.Catalog.KnowledgeSummarizer";

    /// <summary>
    /// Service key of the summarizer's chat client; keyed so it never replaces the answer engine's client.
    /// </summary>
    public const string KnowledgeSummarizerChatClientKey = "knowledge-summarizer";

    /// <summary>Service key of the PostgreSQL data source behind the object store.</summary>
    internal const string ObjectStoreDataSourceKey = "catalog-object-store";

    public static IServiceCollection AddCatalogModule(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddOptions<CatalogOptions>().BindConfiguration(CatalogOptions.SectionName);
        services.AddOptions<CatalogSeedOptions>().BindConfiguration(CatalogSeedOptions.SectionName);
        services.AddOptions<WikipediaOptions>().BindConfiguration(WikipediaOptions.SectionName);
        services.AddCatalogApplication();

        // The daily cache of what players read (CatalogCache). In memory only; an IDistributedCache registered in
        // the host (e.g. Redis) becomes its shared second level without code changes. There a photo is stored
        // as base64 JSON, so the payload limit must leave room for the largest allowed photo.
        services.AddHybridCache();
        services.AddOptions<HybridCacheOptions>().Configure<IOptions<CatalogOptions>>((cache, catalog) =>
            cache.MaximumPayloadBytes = Math.Max(cache.MaximumPayloadBytes, catalog.Value.MaxImageBytes * 2));

        // Persistence. The connection string is resolved lazily so hosts and tests can supply it late.
        services.AddDbContext<CatalogDbContext>((provider, options) => ConfigureDbContext(
            options,
            provider.GetRequiredService<IConfiguration>().GetConnectionString(ConnectionName)
                ?? throw new InvalidOperationException($"Connection string '{ConnectionName}' is not configured.")));
        services.AddScoped<ICatalogUnitOfWork>(provider => provider.GetRequiredService<CatalogDbContext>());
        services.AddScoped<IPersonRepository, PersonRepository>();
        services.AddScoped<IDailyPuzzleRepository, DailyPuzzleRepository>();
        services.AddScoped<IPersonOverviewReader, PersonOverviewReader>();
        services.AddScoped<IImportJobRepository, ImportJobRepository>();
        services.AddHealthChecks().AddDbContextCheck<CatalogDbContext>("catalog-db");

        // Knowledge texts, summaries and photos live in PostgreSQL (catalog.stored_objects), on a data source of
        // their own so storing an object never saves a DbContext's pending changes.
        services.AddKeyedSingleton(ObjectStoreDataSourceKey, (provider, _) => NpgsqlDataSource.Create(
            provider.GetRequiredService<IConfiguration>().GetConnectionString(ConnectionName)
                ?? throw new InvalidOperationException($"Connection string '{ConnectionName}' is not configured.")));
        services.AddSingleton<IObjectStore>(provider =>
            new PostgresObjectStore(provider.GetRequiredKeyedService<NpgsqlDataSource>(ObjectStoreDataSourceKey)));

        // Wikipedia.
        services.AddHttpClient<IWikipediaClient, WikipediaClient>((provider, http) =>
        {
            http.DefaultRequestHeaders.UserAgent.ParseAdd(
                provider.GetRequiredService<IOptions<WikipediaOptions>>().Value.UserAgent);
        });

        // Knowledge summaries: the model is configuration only. Invalid settings stop the app at startup.
        services.AddOptions<KnowledgeSummarizerOptions>()
            .BindConfiguration(KnowledgeSummarizerOptions.SectionName)
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<KnowledgeSummarizerOptions>, ValidateKnowledgeSummarizerOptions>();
        services.AddSingleton(provider => SummaryTemplate.Load(
            provider.GetRequiredService<IOptions<KnowledgeSummarizerOptions>>().Value.ResolvedTemplatePath));
        services.AddKeyedSingleton<IChatClient>(KnowledgeSummarizerChatClientKey, (provider, _) =>
            ChatClientFactory.Create(provider.GetRequiredService<IOptions<KnowledgeSummarizerOptions>>().Value.ToClientSettings())
                .AsBuilder()
                .UseOpenTelemetry(provider.GetService<ILoggerFactory>(), KnowledgeSummarizerTelemetrySource)
                .Build(provider));
        services.AddSingleton<IKnowledgeSummarizer>(provider =>
            provider.GetRequiredService<IOptions<KnowledgeSummarizerOptions>>().Value.Provider switch
            {
                KnowledgeSummarizerProvider.Fake => new FakeKnowledgeSummarizer(),
                _ => new LlmKnowledgeSummarizer(
                    provider.GetRequiredKeyedService<IChatClient>(KnowledgeSummarizerChatClientKey),
                    provider.GetRequiredService<SummaryTemplate>(),
                    provider.GetRequiredService<IOptions<KnowledgeSummarizerOptions>>(),
                    provider.GetRequiredService<ILogger<LlmKnowledgeSummarizer>>()),
            });

        // Recommendations of people to add use the summarizer's model; without one, a built-in list.
        services.AddSingleton<IPersonRecommender>(provider =>
            provider.GetRequiredService<IOptions<KnowledgeSummarizerOptions>>().Value.Provider switch
            {
                KnowledgeSummarizerProvider.Fake => new CuratedPersonRecommender(),
                _ => new LlmPersonRecommender(
                    provider.GetRequiredKeyedService<IChatClient>(KnowledgeSummarizerChatClientKey),
                    provider.GetRequiredService<IOptions<KnowledgeSummarizerOptions>>(),
                    provider.GetRequiredService<ILogger<LlmPersonRecommender>>()),
            });

        // Background imports: jobs are stored in catalog.person_import_jobs and handed to the worker through an
        // in-process channel. The worker starts after the initializer has migrated the database.
        services.AddOptions<ImportQueueOptions>().BindConfiguration(ImportQueueOptions.SectionName);
        services.AddSingleton<ChannelImportJobDispatcher>();
        services.AddSingleton<IImportJobDispatcher>(provider => provider.GetRequiredService<ChannelImportJobDispatcher>());

        services.AddHostedService<CatalogInitializer>();
        services.AddHostedService<ImportWorker>();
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
