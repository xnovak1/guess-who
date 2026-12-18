using GuessWho.Catalog.Domain.Persons;
using GuessWho.SharedKernel;

namespace GuessWho.Catalog.Application.Abstractions;

public interface IWikipediaClient
{
    /// <summary>Downloads the latest revision of an article and converts it to plain text.</summary>
    Task<Result<WikipediaArticleContent>> GetArticleAsync(WikipediaArticle article, CancellationToken cancellationToken);

    /// <summary>Downloads the lead image of an article (usually a portrait) in a web-friendly size.</summary>
    Task<Result<DownloadedImage>> GetLeadImageAsync(WikipediaArticle article, CancellationToken cancellationToken);

    /// <summary>
    /// Looks up article titles of one language edition, following redirects. The result maps each requested title
    /// to the canonical (underscored) title of the article it leads to; titles of missing pages and of
    /// disambiguation pages are left out.
    /// </summary>
    Task<Result<IReadOnlyDictionary<string, string>>> ResolveTitlesAsync(
        string language, IReadOnlyCollection<string> titles, CancellationToken cancellationToken);
}

public sealed record WikipediaArticleContent(string Title, long RevisionId, string Text);

public sealed record DownloadedImage(byte[] Content, string ContentType);

public static class WikipediaErrors
{
    public static readonly Error ArticleNotFound = Error.NotFound(
        "wikipedia.article_not_found", "The Wikipedia article does not exist.");

    public static readonly Error NoLeadImage = Error.NotFound(
        "wikipedia.no_lead_image", "The Wikipedia article has no lead image.");

    public static readonly Error Unavailable = Error.Unexpected(
        "wikipedia.unavailable", "Wikipedia could not be reached or returned an unexpected response.");
}
