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

    /// <summary>
    /// Reads the language and title from an article link such as <c>https://en.wikipedia.org/wiki/Marie_Curie</c>.
    /// Mobile links (<c>en.m.wikipedia.org</c>), <c>/w/index.php?title=…</c> links, percent-encoded titles and
    /// section anchors are accepted.
    /// </summary>
    public static Result<WikipediaArticle> FromUrl(string url)
    {
        if (!Uri.TryCreate((url ?? string.Empty).Trim(), UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
        {
            return PersonErrors.WikipediaUrlInvalid;
        }

        // www.wikipedia.org is the language portal, not an edition.
        var host = HostPattern().Match(uri.Host.ToLowerInvariant());
        if (!host.Success || host.Groups["language"].Value == "www")
        {
            return PersonErrors.WikipediaUrlInvalid;
        }

        string? title = null;
        var path = uri.AbsolutePath;
        if (path.StartsWith("/wiki/", StringComparison.Ordinal))
        {
            title = path["/wiki/".Length..];
        }
        else if (path == "/w/index.php")
        {
            title = uri.Query.TrimStart('?').Split('&')
                .Select(pair => pair.Split('=', 2))
                .Where(pair => pair.Length == 2 && pair[0] == "title")
                .Select(pair => pair[1].Replace('+', ' '))
                .FirstOrDefault();
        }

        if (string.IsNullOrWhiteSpace(title))
        {
            return PersonErrors.WikipediaUrlInvalid;
        }

        var article = Create(host.Groups["language"].Value, Uri.UnescapeDataString(title));
        return article.IsSuccess ? article : PersonErrors.WikipediaUrlInvalid;
    }

    /// <summary>The title as readers see it, without a disambiguation suffix: <c>Prince_(musician)</c> is "Prince".</summary>
    public string SuggestedName => Disambiguation().Replace(Title.Replace('_', ' '), string.Empty).Trim();

    [GeneratedRegex(@"^(?<language>[a-z]{2,3}(?:-[a-z]{2,8})?|simple)(?:\.m)?\.wikipedia\.org$")]
    private static partial Regex HostPattern();

    [GeneratedRegex(@"\s*\([^()]*\)$")]
    private static partial Regex Disambiguation();

    [GeneratedRegex("^(?:[a-z]{2,3}(?:-[a-z]{2,8})?|simple)$")]
    private static partial Regex LanguagePattern();

    [GeneratedRegex(@"[\s_]+")]
    private static partial Regex Whitespace();
}
