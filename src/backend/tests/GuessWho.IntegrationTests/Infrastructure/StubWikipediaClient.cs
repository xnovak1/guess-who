using System.Collections.Concurrent;
using GuessWho.Catalog.Application.Abstractions;
using GuessWho.Catalog.Domain.Persons;
using GuessWho.SharedKernel;

namespace GuessWho.IntegrationTests.Infrastructure;

/// <summary>
/// Serves a generated article for any title (revision 100 unless overridden) and a tiny PNG lead image.
/// Titles registered as missing return "article not found"; held titles wait until released.
/// </summary>
public sealed class StubWikipediaClient : IWikipediaClient
{
    // 1x1 transparent PNG.
    public static readonly byte[] LeadImage = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNkYAAAAAYAAjCB0C8AAAAASUVORK5CYII=");

    private readonly ConcurrentDictionary<string, long> _revisions = new();
    private readonly ConcurrentDictionary<string, bool> _missing = new();
    private readonly ConcurrentDictionary<string, TaskCompletionSource> _held = new();

    public static string ArticleText(string title, long revision) =>
        $"# {title.Replace('_', ' ')}\n\n## Overview\nRevision {revision} of the article about {title}.\n";

    public void SetRevision(string title, long revision) => _revisions[title] = revision;

    public void SetMissing(string title) => _missing[title] = true;

    /// <summary>Makes downloads of the article wait until the returned source is completed.</summary>
    public TaskCompletionSource Hold(string title) =>
        _held.GetOrAdd(title, _ => new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));

    public async Task<Result<WikipediaArticleContent>> GetArticleAsync(WikipediaArticle article, CancellationToken cancellationToken)
    {
        if (_held.TryGetValue(article.Title, out var held))
        {
            await held.Task.WaitAsync(cancellationToken);
        }

        if (_missing.ContainsKey(article.Title))
        {
            return Result.Failure<WikipediaArticleContent>(WikipediaErrors.ArticleNotFound);
        }

        var revision = _revisions.GetValueOrDefault(article.Title, 100);
        return Result.Success(new WikipediaArticleContent(article.Title, revision, ArticleText(article.Title, revision)));
    }

    public Task<Result<DownloadedImage>> GetLeadImageAsync(WikipediaArticle article, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Success(new DownloadedImage(LeadImage, "image/png")));

    /// <summary>Every title exists as written, except those registered as missing.</summary>
    public Task<Result<IReadOnlyDictionary<string, string>>> ResolveTitlesAsync(
        string language, IReadOnlyCollection<string> titles, CancellationToken cancellationToken)
    {
        IReadOnlyDictionary<string, string> resolved = titles
            .Where(title => !_missing.ContainsKey(title))
            .Distinct()
            .ToDictionary(title => title, title => title);
        return Task.FromResult(Result.Success(resolved));
    }
}
