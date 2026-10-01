using System.Buffers;
using System.Text.RegularExpressions;
using GuessWho.SharedKernel;

namespace GuessWho.Catalog.Domain.Persons;

/// <summary>A Wikipedia article identified by its language edition and canonical (underscored) title.</summary>
public sealed partial record WikipediaArticle
{
    public const int MaxTitleLength = 255;

    // Characters MediaWiki does not allow in page titles.
    private static readonly SearchValues<char> ForbiddenTitleCharacters = SearchValues.Create("#<>[]|{}");

    private WikipediaArticle(string language, string title)
    {
        Language = language;
        Title = title;
    }

    public string Language { get; }

    public string Title { get; }

    public Uri Url => new($"https://{Language}.wikipedia.org/wiki/{Uri.EscapeDataString(Title)}");

    public static Result<WikipediaArticle> Create(string language, string title)
    {
        var normalizedLanguage = (language ?? string.Empty).Trim().ToLowerInvariant();
        if (!LanguagePattern().IsMatch(normalizedLanguage))
        {
            return PersonErrors.WikipediaLanguageInvalid;
        }

        var normalizedTitle = Whitespace().Replace((title ?? string.Empty).Trim(), "_");
        if (normalizedTitle.Length == 0
            || normalizedTitle.Length > MaxTitleLength
            || normalizedTitle.AsSpan().ContainsAny(ForbiddenTitleCharacters))
        {
            return PersonErrors.WikipediaTitleInvalid;
        }

        return new WikipediaArticle(normalizedLanguage, normalizedTitle);
    }

    [GeneratedRegex("^(?:[a-z]{2,3}(?:-[a-z]{2,8})?|simple)$")]
    private static partial Regex LanguagePattern();

    [GeneratedRegex(@"[\s_]+")]
    private static partial Regex Whitespace();
}
