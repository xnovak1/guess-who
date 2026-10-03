using System.Globalization;
using GuessWho.Catalog.Domain.Persons;
using GuessWho.Catalog.Infrastructure.Wikipedia;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace GuessWho.PerformanceTests;

/// <summary>
/// The knowledge text the engine answers from, exactly as the app imports it. The first run downloads the
/// article with the app's Wikipedia client and saves it under <c>Data/knowledge</c>; later runs reuse that file,
/// so every model is evaluated on the same text. Delete the file to test a newer revision.
/// </summary>
internal static class KnowledgeSource
{
    public sealed record Knowledge(string Text, long RevisionId, string Path);

    public static async Task<Knowledge> GetAsync(QuestionSetPerson person, CancellationToken cancellationToken)
    {
        var directory = Path.Combine(Paths.DataDirectory, "knowledge");
        var prefix = $"{person.Language}.{person.Title}.rev";
        var cached = Directory.Exists(directory)
            ? Directory.GetFiles(directory, prefix + "*.txt").Select(file => (File: file, Revision: RevisionOf(file, prefix)))
                .Where(entry => entry.Revision is not null)
                .MaxBy(entry => entry.Revision)
            : default;
        if (cached.File is not null)
        {
            return new Knowledge(await File.ReadAllTextAsync(cached.File, cancellationToken), cached.Revision!.Value, cached.File);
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
        var path = Path.Combine(
            directory, string.Create(CultureInfo.InvariantCulture, $"{prefix}{content.Value.RevisionId}.txt"));
        await File.WriteAllTextAsync(path, content.Value.Text, cancellationToken);
        return new Knowledge(content.Value.Text, content.Value.RevisionId, path);
    }

    private static long? RevisionOf(string file, string prefix) =>
        long.TryParse(Path.GetFileNameWithoutExtension(file)[prefix.Length..], CultureInfo.InvariantCulture, out var revision)
            ? revision
            : null;
}
