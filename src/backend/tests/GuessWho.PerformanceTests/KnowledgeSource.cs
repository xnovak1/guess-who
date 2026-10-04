using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using GuessWho.Catalog.Application.Abstractions;
using GuessWho.Catalog.Domain.Persons;
using GuessWho.Catalog.Infrastructure.Summaries;
using GuessWho.Catalog.Infrastructure.Wikipedia;
using GuessWho.SharedKernel.AI;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace GuessWho.PerformanceTests;

/// <summary>
/// The knowledge the engine answers from, exactly as the app makes it: the JSON summary of the Wikipedia article.
/// The first run downloads the article with the app's Wikipedia client and saves it under <c>Data/knowledge</c>,
/// then summarizes it with the app's summarizer and saves the summary next to it. Later runs reuse both files,
/// so every answer-engine model is evaluated on the same summary. The summary file name carries the summarizer
/// model and a hash of the template, so changing either makes a new one. Delete the files to test a newer revision.
/// </summary>
internal static partial class KnowledgeSource
{
    /// <param name="Text">The summary the answer engine reads.</param>
    /// <param name="Path">The summary file.</param>
    public sealed record Knowledge(string Text, long RevisionId, string Path, int ArticleChars, string Summarizer);

    public static async Task<Knowledge> GetAsync(
        QuestionSetPerson person, KnowledgeSummarizerOptions summarizer, CancellationToken cancellationToken)
    {
        var article = await GetArticleAsync(person, cancellationToken);

        var template = SummaryTemplate.Load(summarizer.ResolvedTemplatePath);
        var summarizerName = summarizer.Provider == KnowledgeSummarizerProvider.Fake ? "fake" : summarizer.Model!;
        var path = System.IO.Path.ChangeExtension(article.Path, null)
                   + $".{Slug().Replace(summarizerName, "-")}.{TemplateHash(template)}.summary.json";
        if (File.Exists(path))
        {
            return new Knowledge(
                await File.ReadAllTextAsync(path, cancellationToken), article.RevisionId, path, article.Text.Length, summarizerName);
        }

        var summary = await Create(summarizer, template).SummarizeAsync(person.DisplayName, article.Text, cancellationToken);
        if (summary.IsFailure)
        {
            throw new InvalidOperationException(
                $"Summarizing {article.Path} failed: {summary.Error.Code}. {summary.Error.Description} " +
                "Check the Catalog__Summarizer__* settings.");
        }

        await File.WriteAllTextAsync(path, summary.Value, cancellationToken);
        return new Knowledge(summary.Value, article.RevisionId, path, article.Text.Length, summarizerName);
    }

    private static IKnowledgeSummarizer Create(KnowledgeSummarizerOptions options, SummaryTemplate template) =>
        options.Provider == KnowledgeSummarizerProvider.Fake
            ? new FakeKnowledgeSummarizer()
            : new LlmKnowledgeSummarizer(
                ChatClientFactory.Create(options.ToClientSettings()),
                template,
                Options.Create(options),
                NullLogger<LlmKnowledgeSummarizer>.Instance);

    private static async Task<(string Text, long RevisionId, string Path)> GetArticleAsync(
        QuestionSetPerson person, CancellationToken cancellationToken)
    {
        var directory = System.IO.Path.Combine(Paths.DataDirectory, "knowledge");
        var prefix = $"{person.Language}.{person.Title}.rev";
        var cached = Directory.Exists(directory)
            ? Directory.GetFiles(directory, prefix + "*.txt").Select(file => (File: file, Revision: RevisionOf(file, prefix)))
                .Where(entry => entry.Revision is not null)
                .MaxBy(entry => entry.Revision)
            : default;
        if (cached.File is not null)
        {
            return (await File.ReadAllTextAsync(cached.File, cancellationToken), cached.Revision!.Value, cached.File);
        }

        var article = WikipediaArticle.Create(person.Language, person.Title).Value;
        var wikipediaOptions = new WikipediaOptions();
        using var http = new HttpClient();
        http.DefaultRequestHeaders.UserAgent.ParseAdd(wikipediaOptions.UserAgent);
        var client = new WikipediaClient(http, Options.Create(wikipediaOptions), NullLogger<WikipediaClient>.Instance);

        var content = await client.GetArticleAsync(article, cancellationToken);
        if (content.IsFailure)
        {
            throw new InvalidOperationException(
                $"Could not download {article.Url}: {content.Error.Code}. Check the internet connection.");
        }

        Directory.CreateDirectory(directory);
        var path = System.IO.Path.Combine(
            directory, string.Create(CultureInfo.InvariantCulture, $"{prefix}{content.Value.RevisionId}.txt"));
        await File.WriteAllTextAsync(path, content.Value.Text, cancellationToken);
        return (content.Value.Text, content.Value.RevisionId, path);
    }

    private static long? RevisionOf(string file, string prefix) =>
        long.TryParse(System.IO.Path.GetFileNameWithoutExtension(file)[prefix.Length..], CultureInfo.InvariantCulture, out var revision)
            ? revision
            : null;

    private static string TemplateHash(SummaryTemplate template) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(template.Text)))[..8];

    [GeneratedRegex("[^A-Za-z0-9._-]+")]
    private static partial Regex Slug();
}
