using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using GuessWho.Catalog.Application.Abstractions;
using GuessWho.Catalog.Domain.Persons;
using GuessWho.SharedKernel;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GuessWho.Catalog.Infrastructure.Wikipedia;

public sealed class WikipediaOptions
{
    public const string SectionName = "Wikipedia";

    /// <summary>
    /// Wikimedia requires a descriptive User-Agent with contact information:
    /// https://meta.wikimedia.org/wiki/User-Agent_policy
    /// </summary>
    public string UserAgent { get; set; } = "GuessWho/1.0 (https://github.com/xnovak1/guess-who)";

    /// <summary>Base URL of a language edition; <c>{0}</c> is the language code.</summary>
    public string SiteUrlTemplate { get; set; } = "https://{0}.wikipedia.org";

    /// <summary>Width of the downloaded lead image in pixels.</summary>
    public int ImageWidth { get; set; } = 600;

    public long MaxImageBytes { get; set; } = 10 * 1024 * 1024;
}

/// <summary>Reads articles through the MediaWiki REST API and lead images through the Action API.</summary>
internal sealed partial class WikipediaClient(
    HttpClient http,
    IOptions<WikipediaOptions> options,
    ILogger<WikipediaClient> logger) : IWikipediaClient
{
    public async Task<Result<WikipediaArticleContent>> GetArticleAsync(
        WikipediaArticle article, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(article);

        var url = new Uri($"{Site(article)}/w/rest.php/v1/page/{Uri.EscapeDataString(article.Title)}/with_html");
        try
        {
            using var response = await http.GetAsync(url, cancellationToken);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return WikipediaErrors.ArticleNotFound;
            }

            if (!response.IsSuccessStatusCode)
            {
                LogUnexpectedStatus(url, (int)response.StatusCode);
                return WikipediaErrors.Unavailable;
            }

            var page = await response.Content.ReadFromJsonAsync<PageWithHtml>(cancellationToken);
            if (page?.Html is null || page.Latest is null)
            {
                return WikipediaErrors.Unavailable;
            }

            var text = WikipediaArticleParser.Parse(page.Html, page.Title ?? article.Title);
            return new WikipediaArticleContent(page.Title ?? article.Title, page.Latest.Id, text);
        }
        catch (Exception exception) when (exception is HttpRequestException or System.Text.Json.JsonException
                                              or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            LogRequestFailed(exception, url);
            return WikipediaErrors.Unavailable;
        }
    }

    public async Task<Result<DownloadedImage>> GetLeadImageAsync(
        WikipediaArticle article, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(article);

        var url = new Uri(string.Create(
            CultureInfo.InvariantCulture,
            $"{Site(article)}/w/api.php?action=query&format=json&formatversion=2&redirects=1&prop=pageimages" +
            $"&piprop=thumbnail&pithumbsize={options.Value.ImageWidth}&titles={Uri.EscapeDataString(article.Title)}"));
        try
        {
            var query = await http.GetFromJsonAsync<PageImagesResponse>(url, cancellationToken);
            var pages = query?.Query?.Pages;
            var source = pages is { Count: > 0 } ? pages[0].Thumbnail?.Source : null;
            if (source is null)
            {
                return WikipediaErrors.NoLeadImage;
            }

            using var response = await http.GetAsync(
                new Uri(source), HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (!response.IsSuccessStatusCode
                || response.Content.Headers.ContentLength > options.Value.MaxImageBytes)
            {
                return WikipediaErrors.NoLeadImage;
            }

            var content = await response.Content.ReadAsByteArrayAsync(cancellationToken);
            var contentType = response.Content.Headers.ContentType?.MediaType ?? "application/octet-stream";
            return new DownloadedImage(content, contentType);
        }
        catch (Exception exception) when (exception is HttpRequestException or System.Text.Json.JsonException
                                              or UriFormatException
                                              or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            LogRequestFailed(exception, url);
            return WikipediaErrors.Unavailable;
        }
    }

    public async Task<Result<IReadOnlyDictionary<string, string>>> ResolveTitlesAsync(
        string language, IReadOnlyCollection<string> titles, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(titles);

        var resolved = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var chunk in titles.Distinct(StringComparer.Ordinal).Chunk(MaxTitlesPerQuery))
        {
            var url = new Uri(string.Create(
                CultureInfo.InvariantCulture,
                $"{Site(language)}/w/api.php?action=query&format=json&formatversion=2&redirects=1" +
                $"&prop=pageprops&ppprop=disambiguation&titles={Uri.EscapeDataString(string.Join('|', chunk))}"));
            try
            {
                var response = await http.GetFromJsonAsync<TitlesResponse>(url, cancellationToken);
                var query = response?.Query;
                if (query is null)
                {
                    return WikipediaErrors.Unavailable;
                }

                var normalized = (query.Normalized ?? []).DistinctBy(n => n.From).ToDictionary(n => n.From, n => n.To, StringComparer.Ordinal);
                var redirects = (query.Redirects ?? []).DistinctBy(r => r.From).ToDictionary(r => r.From, r => r.To, StringComparer.Ordinal);
                var articles = (query.Pages ?? [])
                    .Where(page => page is { Missing: false, Invalid: false, Namespace: 0 } && page.PageProps?.Disambiguation is null)
                    .Select(page => page.Title)
                    .ToHashSet(StringComparer.Ordinal);

                foreach (var requested in chunk)
                {
                    var title = normalized.GetValueOrDefault(requested, requested);
                    title = redirects.GetValueOrDefault(title, title);
                    if (articles.Contains(title))
                    {
                        resolved[requested] = title.Replace(' ', '_');
                    }
                }
            }
            // Besides HTTP and JSON errors this covers the resilience handler giving up (for example after
            // repeated 429 answers), which throws its own exception types; only the caller's cancellation escapes.
#pragma warning disable CA1031
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
#pragma warning restore CA1031
            {
                LogRequestFailed(exception, url);
                return WikipediaErrors.Unavailable;
            }
        }

        return resolved;
    }

    // The Action API looks up at most 50 titles per request for ordinary clients.
    private const int MaxTitlesPerQuery = 50;

    private string Site(WikipediaArticle article) => Site(article.Language);

    private string Site(string language) =>
        string.Format(CultureInfo.InvariantCulture, options.Value.SiteUrlTemplate, language);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Wikipedia returned {StatusCode} for {Url}")]
    private partial void LogUnexpectedStatus(Uri url, int statusCode);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Wikipedia request {Url} failed")]
    private partial void LogRequestFailed(Exception exception, Uri url);

    private sealed record PageWithHtml(
        [property: JsonPropertyName("title")] string? Title,
        [property: JsonPropertyName("latest")] Revision? Latest,
        [property: JsonPropertyName("html")] string? Html);

    private sealed record Revision([property: JsonPropertyName("id")] long Id);

    private sealed record PageImagesResponse([property: JsonPropertyName("query")] PageImagesQuery? Query);

    private sealed record PageImagesQuery([property: JsonPropertyName("pages")] IReadOnlyList<PageImagesPage>? Pages);

    private sealed record PageImagesPage([property: JsonPropertyName("thumbnail")] Thumbnail? Thumbnail);

    private sealed record Thumbnail([property: JsonPropertyName("source")] string? Source);

    private sealed record TitlesResponse([property: JsonPropertyName("query")] TitlesQuery? Query);

    private sealed record TitlesQuery(
        [property: JsonPropertyName("normalized")] IReadOnlyList<TitleMapping>? Normalized,
        [property: JsonPropertyName("redirects")] IReadOnlyList<TitleMapping>? Redirects,
        [property: JsonPropertyName("pages")] IReadOnlyList<TitlePage>? Pages);

    private sealed record TitleMapping(
        [property: JsonPropertyName("from")] string From,
        [property: JsonPropertyName("to")] string To);

    private sealed record TitlePage(
        [property: JsonPropertyName("title")] string Title,
        [property: JsonPropertyName("ns")] int Namespace,
        [property: JsonPropertyName("missing")] bool Missing,
        [property: JsonPropertyName("invalid")] bool Invalid,
        [property: JsonPropertyName("pageprops")] PageProps? PageProps);

    private sealed record PageProps([property: JsonPropertyName("disambiguation")] string? Disambiguation);
}
