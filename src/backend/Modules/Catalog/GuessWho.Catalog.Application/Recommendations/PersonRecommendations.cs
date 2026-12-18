using GuessWho.Catalog.Application.Abstractions;
using GuessWho.Catalog.Application.Persons;
using GuessWho.Catalog.Domain.Persons;
using GuessWho.SharedKernel;
using Microsoft.Extensions.Logging;

namespace GuessWho.Catalog.Application.Recommendations;

/// <summary>A famous person proposed for the catalog, whose English Wikipedia article was found.</summary>
public sealed record PersonRecommendation(string Name, string WikipediaTitle, string WikipediaUrl);

/// <summary>People the admin accepted from a list of recommendations.</summary>
public sealed record ImportRecommendationsRequest(IReadOnlyList<PersonFromWikipediaInput> People);

/// <summary>The outcome of adding one accepted person: the person and their queued import, or why they were not added.</summary>
public sealed record ImportRecommendationResult(string WikipediaUrl, PersonDetails? Person, ImportFailure? Error);

/// <summary>Why an accepted person was not added.</summary>
public sealed record ImportFailure(string Code, string Description);

public static class PersonRecommendationErrors
{
    public static readonly Error CountInvalid = Error.Validation(
        "recommendations.count_invalid",
        $"Ask for 1-{PersonRecommendations.MaxCount} recommendations.");

    public static readonly Error ImportEmpty = Error.Validation(
        "recommendations.import_empty", "Choose at least one person to import.");

    public static readonly Error ImportTooMany = Error.Validation(
        "recommendations.import_too_many",
        $"Import at most {PersonRecommendations.MaxCount} people at once.");
}

/// <summary>
/// Recommends famous people who are not in the catalog yet, and adds the ones an admin accepts. Every
/// recommendation is checked against Wikipedia, so only people with an existing English article are offered.
/// </summary>
public sealed partial class PersonRecommendations(
    IPersonRecommender recommender,
    IWikipediaClient wikipedia,
    IPersonRepository persons,
    PersonCommands commands,
    ILogger<PersonRecommendations> logger)
{
    public const int MaxCount = 50;

    public const string Language = "en";

    // Some proposals are dropped (missing article, already in the catalog), so ask for a few more, a few times.
    private const int MaxRounds = 3;

    public async Task<Result<IReadOnlyList<PersonRecommendation>>> RecommendAsync(
        int count, CancellationToken cancellationToken)
    {
        if (count is < 1 or > MaxCount)
        {
            return PersonRecommendationErrors.CountInvalid;
        }

        var existing = await persons.ListAsync(cancellationToken);
        var knownTitles = new HashSet<string>(
            existing.Where(p => p.Article.Language == Language).Select(p => p.Article.Title),
            StringComparer.OrdinalIgnoreCase);
        var excludedNames = new HashSet<string>(
            existing.SelectMany(p => p.Aliases.Prepend(p.DisplayName)), StringComparer.OrdinalIgnoreCase);

        var recommended = new List<PersonRecommendation>(count);
        for (var round = 0; round < MaxRounds && recommended.Count < count; round++)
        {
            var missing = count - recommended.Count;
            var candidates = await recommender.RecommendAsync(
                missing + Math.Max(3, missing / 4), excludedNames.ToList(), cancellationToken);
            if (candidates.IsFailure)
            {
                // Keep what earlier rounds found; fail only when there is nothing to show.
                if (recommended.Count > 0)
                {
                    break;
                }

                return candidates.Error;
            }

            var fresh = candidates.Value
                .Where(c => !string.IsNullOrWhiteSpace(c.Name) && !excludedNames.Contains(c.Name.Trim()))
                .Select(c => (Candidate: c, Article: WikipediaArticle.Create(Language, c.WikipediaTitle)))
                .Where(c => c.Article.IsSuccess)
                .ToList();
            if (fresh.Count == 0)
            {
                continue;
            }

            var resolved = await wikipedia.ResolveTitlesAsync(
                Language, fresh.Select(c => c.Article.Value.Title).Distinct().ToList(), cancellationToken);
            if (resolved.IsFailure)
            {
                if (recommended.Count > 0)
                {
                    break;
                }

                return resolved.Error;
            }

            foreach (var (candidate, article) in fresh)
            {
                var name = candidate.Name.Trim();
                excludedNames.Add(name);
                if (recommended.Count >= count
                    || !resolved.Value.TryGetValue(article.Value.Title, out var canonicalTitle)
                    || !knownTitles.Add(canonicalTitle))
                {
                    continue;
                }

                var canonical = WikipediaArticle.Create(Language, canonicalTitle);
                if (canonical.IsSuccess)
                {
                    recommended.Add(new PersonRecommendation(name, canonical.Value.Title, canonical.Value.Url.ToString()));
                }
            }
        }

        LogRecommended(recommended.Count, count);
        return recommended;
    }

    /// <summary>
    /// Adds each accepted person and queues their import. One person failing (for example because someone added
    /// them meanwhile) does not stop the others; the result says what happened to each.
    /// </summary>
    public async Task<Result<IReadOnlyList<ImportRecommendationResult>>> ImportAsync(
        ImportRecommendationsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var people = request.People ?? [];
        if (people.Count == 0)
        {
            return PersonRecommendationErrors.ImportEmpty;
        }

        if (people.Count > MaxCount)
        {
            return PersonRecommendationErrors.ImportTooMany;
        }

        var results = new List<ImportRecommendationResult>(people.Count);
        foreach (var person in people)
        {
            var created = await commands.CreateFromWikipediaAsync(person, cancellationToken);
            results.Add(created.IsSuccess
                ? new ImportRecommendationResult(person.WikipediaUrl, created.Value.Person, null)
                : new ImportRecommendationResult(
                    person.WikipediaUrl, null, new ImportFailure(created.Error.Code, created.Error.Description)));
        }

        var added = results.Count(r => r.Person is not null);
        LogImported(added, people.Count);
        return results;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Recommended {Found} of {Requested} people")]
    private partial void LogRecommended(int found, int requested);

    [LoggerMessage(Level = LogLevel.Information, Message = "Added {Added} of {Requested} recommended people")]
    private partial void LogImported(int added, int requested);
}
