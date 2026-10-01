using System.Collections.Concurrent;
using GuessWho.Catalog.Application.Abstractions;
using GuessWho.Catalog.Domain.Persons;
using GuessWho.SharedKernel;

namespace GuessWho.IntegrationTests.Infrastructure;

/// <summary>
/// Serves a generated article for any title (revision 100 unless overridden) and a tiny PNG lead image.
/// Titles registered as missing return "article not found".
/// </summary>
public sealed class StubWikipediaClient : IWikipediaClient
{
    // 1x1 transparent PNG.
    public static readonly byte[] LeadImage = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNkYAAAAAYAAjCB0C8AAAAASUVORK5CYII=");

    private readonly ConcurrentDictionary<string, long> _revisions = new();
    private readonly ConcurrentDictionary<string, bool> _missing = new();

    public static string ArticleText(string title, long revision) =>
        $"# {title.Replace('_', ' ')}\n\n## Overview\nRevision {revision} of the article about {title}.\n";

    public void SetRevision(string title, long revision) => _revisions[title] = revision;

    public void SetMissing(string title) => _missing[title] = true;

    public Task<Result<WikipediaArticleContent>> GetArticleAsync(WikipediaArticle article, CancellationToken cancellationToken)
    {
        if (_missing.ContainsKey(article.Title))
        {
            return Task.FromResult(Result.Failure<WikipediaArticleContent>(WikipediaErrors.ArticleNotFound));
        }

        var revision = _revisions.GetValueOrDefault(article.Title, 100);
        return Task.FromResult(Result.Success(
            new WikipediaArticleContent(article.Title, revision, ArticleText(article.Title, revision))));
    }

    public Task<Result<DownloadedImage>> GetLeadImageAsync(WikipediaArticle article, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Success(new DownloadedImage(LeadImage, "image/png")));
}
