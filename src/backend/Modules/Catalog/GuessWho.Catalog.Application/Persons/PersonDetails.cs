using GuessWho.Catalog.Application.Imports;
using GuessWho.Catalog.Domain.Persons;
using GuessWho.SharedKernel;

namespace GuessWho.Catalog.Application.Persons;

/// <summary>Editable fields of a person, as submitted by an admin.</summary>
public sealed record PersonInput(
    string DisplayName,
    IReadOnlyList<string> Aliases,
    string WikipediaLanguage,
    string WikipediaTitle,
    bool IsActive = true);

/// <summary>A person to add from a pasted Wikipedia article link.</summary>
/// <param name="DisplayName">Shown name; when empty, the article title without its disambiguation suffix.</param>
/// <param name="Aliases">Other names accepted as a correct guess.</param>
public sealed record PersonFromWikipediaInput(
    string WikipediaUrl,
    string? DisplayName = null,
    IReadOnlyList<string>? Aliases = null,
    bool IsActive = true);

/// <param name="Import">The person's latest background import job, when the caller looked it up.</param>
public sealed record PersonDetails(
    Guid Id,
    string DisplayName,
    IReadOnlyList<string> Aliases,
    string WikipediaLanguage,
    string WikipediaTitle,
    string WikipediaUrl,
    bool IsActive,
    bool IsPlayable,
    bool HasImage,
    KnowledgeDetails? Knowledge,
    SummaryDetails? Summary,
    ImportJobDetails? Import = null)
{
    public static PersonDetails From(Person person) => From(person, null);

    public static PersonDetails From(Person person, ImportJobDetails? import)
    {
        ArgumentNullException.ThrowIfNull(person);

        return new PersonDetails(
            person.Id,
            person.DisplayName,
            person.Aliases,
            person.Article.Language,
            person.Article.Title,
            person.Article.Url.ToString(),
            person.IsActive,
            person.IsPlayable,
            person.Image is not null,
            person.Knowledge is { } k ? new KnowledgeDetails(k.RevisionId, k.Length, k.FetchedAt) : null,
            person.Summary is { } s ? new SummaryDetails(s.RevisionId, s.Length, s.CreatedAt) : null,
            import);
    }
}

public sealed record KnowledgeDetails(long RevisionId, int Length, DateTimeOffset FetchedAt);

/// <param name="RevisionId">Wikipedia revision the summary was made from; older than the knowledge after a failed refresh.</param>
public sealed record SummaryDetails(long RevisionId, int Length, DateTimeOffset CreatedAt);

/// <param name="SummaryLength">Characters of the new summary; <c>null</c> when it could not be created.</param>
/// <param name="SummaryError">Why the summary could not be created; the article itself was stored.</param>
public sealed record KnowledgeImportResult(
    long RevisionId,
    int Length,
    bool ImageImported,
    bool ExceedsRecommendedLength,
    int? SummaryLength = null,
    Error? SummaryError = null);

public sealed record KnowledgeSummaryResult(long RevisionId, int Length);

/// <summary>Result of creating or updating a person.</summary>
/// <param name="Import">
/// The background job that imports the article, when the change needs one (a new person, or a new article).
/// The response does not wait for it; its progress arrives as import status events.
/// </param>
public sealed record PersonChangeResult(PersonDetails Person, ImportJobDetails? Import);

public static class PersonImageErrors
{
    public static readonly Error UnsupportedType = Error.Validation(
        "person_image.unsupported_type", "Only JPEG, PNG and WebP images are supported.");

    public static readonly Error TooLarge = Error.Validation("person_image.too_large", "The image is too large.");

    public static readonly Error Empty = Error.Validation("person_image.empty", "The image is empty.");
}
