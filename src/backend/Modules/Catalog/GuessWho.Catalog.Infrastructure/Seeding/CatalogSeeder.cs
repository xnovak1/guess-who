using System.Text.Json;
using GuessWho.Catalog.Application.Abstractions;
using GuessWho.Catalog.Application.Persons;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GuessWho.Catalog.Infrastructure.Seeding;

public sealed class CatalogSeedOptions
{
    public const string SectionName = "Catalog:Seed";

    /// <summary>Adds the bundled famous people and imports their Wikipedia knowledge and photos.</summary>
    public bool Enabled { get; set; }

    /// <summary>Pause between people, to stay polite to the Wikipedia API.</summary>
    public TimeSpan DelayBetweenPeople { get; set; } = TimeSpan.FromMilliseconds(250);
}

/// <summary>
/// Development seeding: creates the people listed in <c>Seeding/persons.json</c> that are missing and
/// imports knowledge for any person without it. Runs in the background so startup is not delayed.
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
        int created = 0, imported = 0, failed = 0;

        foreach (var seed in seeds)
        {
            stoppingToken.ThrowIfCancellationRequested();
            try
            {
                switch (await SeedAsync(seed, stoppingToken))
                {
                    case SeedOutcome.Created: created++; break;
                    case SeedOutcome.Imported: imported++; break;
                    case SeedOutcome.Failed: failed++; break;
                    case SeedOutcome.Unchanged: continue;
                }

                await Task.Delay(options.Value.DelayBetweenPeople, stoppingToken);
            }
#pragma warning disable CA1031 // One broken seed must not stop the others.
            catch (Exception exception) when (exception is not OperationCanceledException)
#pragma warning restore CA1031
            {
                failed++;
                LogSeedFailed(exception, seed.DisplayName);
            }
        }

        LogSeedFinished(created, imported, failed);
    }

    private async Task<SeedOutcome> SeedAsync(PersonSeed seed, CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();
        var persons = scope.ServiceProvider.GetRequiredService<IPersonRepository>();

        var existing = (await persons.ListAsync(cancellationToken)).FirstOrDefault(p =>
            p.Article.Language == seed.Language
            && p.Article.Title.Equals(seed.Title.Replace(' ', '_'), StringComparison.Ordinal));

        if (existing is null)
        {
            var result = await scope.ServiceProvider.GetRequiredService<PersonCommands>()
                .CreateAsync(new PersonInput(seed.DisplayName, seed.Aliases, seed.Language, seed.Title), cancellationToken);
            if (result.IsFailure || result.Value.ImportError is not null)
            {
                LogSeedIncomplete(seed.DisplayName, (result.IsFailure ? result.Error : result.Value.ImportError)!.Code);
                return result.IsFailure ? SeedOutcome.Failed : SeedOutcome.Created;
            }

            return SeedOutcome.Created;
        }

        if (existing.Knowledge is not null)
        {
            return SeedOutcome.Unchanged;
        }

        var import = await scope.ServiceProvider.GetRequiredService<PersonKnowledgeImporter>()
            .ImportAsync(existing.Id, cancellationToken);
        if (import.IsFailure)
        {
            LogSeedIncomplete(seed.DisplayName, import.Error.Code);
            return SeedOutcome.Failed;
        }

        return SeedOutcome.Imported;
    }

    private static async Task<IReadOnlyList<PersonSeed>> LoadSeedsAsync(CancellationToken cancellationToken)
    {
        await using var stream = typeof(CatalogSeeder).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"Embedded resource {ResourceName} is missing.");
        return await JsonSerializer.DeserializeAsync<List<PersonSeed>>(
            stream, JsonSerializerOptions.Web, cancellationToken) ?? [];
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Catalog seeding finished: {Created} created, {Imported} imported, {Failed} failed")]
    private partial void LogSeedFinished(int created, int imported, int failed);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Seeding {DisplayName} is incomplete: {ErrorCode}")]
    private partial void LogSeedIncomplete(string displayName, string errorCode);

    [LoggerMessage(Level = LogLevel.Error, Message = "Seeding {DisplayName} failed")]
    private partial void LogSeedFailed(Exception exception, string displayName);

    private enum SeedOutcome
    {
        Unchanged,
        Created,
        Imported,
        Failed,
    }

    private sealed record PersonSeed(string DisplayName, string[] Aliases, string Language, string Title);
}
