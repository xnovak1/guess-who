using System.Text.Json;
using GuessWho.Catalog.Application.Abstractions;
using GuessWho.Catalog.Application.Persons;
using GuessWho.Catalog.Domain.Imports;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GuessWho.Catalog.Infrastructure.Seeding;

public sealed class CatalogSeedOptions
{
    public const string SectionName = "Catalog:Seed";

    /// <summary>Adds the bundled famous people and queues the import of their Wikipedia knowledge and photos.</summary>
    public bool Enabled { get; set; }
}

/// <summary>
/// Development seeding: creates the people listed in <c>Seeding/persons.json</c> that are missing and queues an
/// import for any person without knowledge. The background import worker does the downloading and summarizing.
/// </summary>
internal sealed partial class CatalogSeeder(
    IServiceProvider services,
    IOptions<CatalogSeedOptions> options,
    ILogger<CatalogSeeder> logger) : BackgroundService
{
    private const string ResourceName = "GuessWho.Catalog.Seeding.persons.json";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.Enabled)
        {
            return;
        }

        var seeds = await LoadSeedsAsync(stoppingToken);
        int created = 0, queued = 0, failed = 0;

        foreach (var seed in seeds)
        {
            stoppingToken.ThrowIfCancellationRequested();
            try
            {
                switch (await SeedAsync(seed, stoppingToken))
                {
                    case SeedOutcome.Created: created++; break;
                    case SeedOutcome.Queued: queued++; break;
                    case SeedOutcome.Failed: failed++; break;
                    case SeedOutcome.Unchanged: break;
                }
            }
#pragma warning disable CA1031 // One broken seed must not stop the others.
            catch (Exception exception) when (exception is not OperationCanceledException)
#pragma warning restore CA1031
            {
                failed++;
                LogSeedFailed(exception, seed.DisplayName);
            }
        }

        LogSeedFinished(created, queued, failed);
    }

    private async Task<SeedOutcome> SeedAsync(PersonSeed seed, CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();
        var persons = scope.ServiceProvider.GetRequiredService<IPersonRepository>();
        var commands = scope.ServiceProvider.GetRequiredService<PersonCommands>();

        var existing = (await persons.ListAsync(cancellationToken)).FirstOrDefault(p =>
            p.Article.Language == seed.Language
            && p.Article.Title.Equals(seed.Title.Replace(' ', '_'), StringComparison.Ordinal));

        if (existing is null)
        {
            var result = await commands.CreateAsync(
                new PersonInput(seed.DisplayName, seed.Aliases, seed.Language, seed.Title), cancellationToken);
            if (result.IsFailure)
            {
                LogSeedIncomplete(seed.DisplayName, result.Error.Code);
                return SeedOutcome.Failed;
            }

            return SeedOutcome.Created;
        }

        var busy = await scope.ServiceProvider.GetRequiredService<IImportJobRepository>()
            .GetPersonsWithUnfinishedJobsAsync(cancellationToken);
        if (existing.Knowledge is not null || busy.Contains(existing.Id))
        {
            return SeedOutcome.Unchanged;
        }

        var import = await commands.QueueImportAsync(existing.Id, ImportJobKind.Import, cancellationToken);
        if (import.IsFailure)
        {
            LogSeedIncomplete(seed.DisplayName, import.Error.Code);
            return SeedOutcome.Failed;
        }

        return SeedOutcome.Queued;
    }

    private static async Task<IReadOnlyList<PersonSeed>> LoadSeedsAsync(CancellationToken cancellationToken)
    {
        await using var stream = typeof(CatalogSeeder).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"Embedded resource {ResourceName} is missing.");
        return await JsonSerializer.DeserializeAsync<List<PersonSeed>>(
            stream, JsonSerializerOptions.Web, cancellationToken) ?? [];
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Catalog seeding finished: {Created} created, {Queued} imports queued, {Failed} failed")]
    private partial void LogSeedFinished(int created, int queued, int failed);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Seeding {DisplayName} is incomplete: {ErrorCode}")]
    private partial void LogSeedIncomplete(string displayName, string errorCode);

    [LoggerMessage(Level = LogLevel.Error, Message = "Seeding {DisplayName} failed")]
    private partial void LogSeedFailed(Exception exception, string displayName);

    private enum SeedOutcome
    {
        Unchanged,
        Created,
        Queued,
        Failed,
    }

    private sealed record PersonSeed(string DisplayName, string[] Aliases, string Language, string Title);
}
