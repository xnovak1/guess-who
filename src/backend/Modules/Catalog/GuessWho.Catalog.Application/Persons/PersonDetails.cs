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
    KnowledgeDetails? Knowledge)
{
    public static PersonDetails From(Person person)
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
            person.Knowledge is { } k ? new KnowledgeDetails(k.RevisionId, k.Length, k.FetchedAt) : null);
    }
}

public sealed record KnowledgeDetails(long RevisionId, int Length, DateTimeOffset FetchedAt);

public sealed record KnowledgeImportResult(long RevisionId, int Length, bool ImageImported, bool ExceedsRecommendedLength);

/// <summary>Result of creating or updating a person, including the automatic knowledge import.</summary>
/// <param name="ImportError">Why the knowledge import failed; the person change itself was saved.</param>
public sealed record PersonChangeResult(PersonDetails Person, KnowledgeImportResult? Import, Error? ImportError);

public static class PersonImageErrors
{
    public static readonly Error UnsupportedType = Error.Validation(
        "person_image.unsupported_type", "Only JPEG, PNG and WebP images are supported.");

    public static readonly Error TooLarge = Error.Validation("person_image.too_large", "The image is too large.");

    public static readonly Error Empty = Error.Validation("person_image.empty", "The image is empty.");
}
