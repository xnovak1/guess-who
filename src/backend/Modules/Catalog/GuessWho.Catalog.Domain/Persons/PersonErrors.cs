using GuessWho.SharedKernel;

namespace GuessWho.Catalog.Domain.Persons;

public static class PersonErrors
{
    public static readonly Error DisplayNameInvalid = Error.Validation(
        "person.display_name_invalid", $"Display name must be 1-{Person.MaxNameLength} characters.");

    public static readonly Error AliasInvalid = Error.Validation(
        "person.alias_invalid", $"Each alias must be at most {Person.MaxNameLength} characters.");

    public static readonly Error TooManyAliases = Error.Validation(
        "person.too_many_aliases", $"A person can have at most {Person.MaxAliases} aliases.");

    public static readonly Error WikipediaLanguageInvalid = Error.Validation(
        "person.wikipedia_language_invalid", "Wikipedia language must be a language code such as 'en' or 'simple'.");

    public static readonly Error WikipediaTitleInvalid = Error.Validation(
        "person.wikipedia_title_invalid", "Wikipedia title is empty or contains characters not allowed in titles.");

    public static readonly Error WikipediaUrlInvalid = Error.Validation(
        "person.wikipedia_url_invalid", "Paste the link of a Wikipedia article, such as https://en.wikipedia.org/wiki/Marie_Curie.");

    public static readonly Error AlreadyExists = Error.Conflict(
        "person.already_exists", "A person with this Wikipedia article is already in the catalog.");

    public static readonly Error NotFound = Error.NotFound("person.not_found", "The person does not exist.");

    public static readonly Error KnowledgeMissing = Error.NotFound(
        "person.knowledge_missing", "The Wikipedia knowledge of this person has not been imported yet.");

    public static readonly Error SummaryMissing = Error.NotFound(
        "person.summary_missing", "The knowledge summary of this person has not been created yet.");

    public static readonly Error ImageMissing = Error.NotFound("person.image_missing", "The person has no image.");

    public static readonly Error UsedInPuzzles = Error.Conflict(
        "person.used_in_puzzles", "The person has been scheduled as a daily puzzle; deactivate it instead of deleting.");
}
