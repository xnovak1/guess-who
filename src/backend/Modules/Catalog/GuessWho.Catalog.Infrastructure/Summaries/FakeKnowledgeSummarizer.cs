using System.Text.Encodings.Web;
using System.Text.Json;
using GuessWho.Catalog.Application.Abstractions;
using GuessWho.SharedKernel;

namespace GuessWho.Catalog.Infrastructure.Summaries;

/// <summary>
/// Stand-in without a model, for tests and running without an API key: the "summary" holds the name and the
/// start of the article, so the keyword-matching fake answer engine still finds what the article says early on.
/// </summary>
internal sealed class FakeKnowledgeSummarizer : IKnowledgeSummarizer
{
    public const int MaxExcerptChars = 20_000;

    private static readonly JsonSerializerOptions Json = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public Task<Result<string>> SummarizeAsync(string personName, string knowledgeText, CancellationToken cancellationToken)
    {
        var excerpt = knowledgeText.Length > MaxExcerptChars ? knowledgeText[..MaxExcerptChars] : knowledgeText;
        var summary = JsonSerializer.Serialize(new Dictionary<string, string>
        {
            ["full_name"] = personName,
            ["excerpt"] = excerpt,
        }, Json);
        return Task.FromResult(Result.Success(summary));
    }
}
