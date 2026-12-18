using System.Text.Json;
using System.Text.Json.Serialization;
using GuessWho.Catalog.Application.Abstractions;
using GuessWho.Catalog.Infrastructure.Summaries;
using GuessWho.SharedKernel;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GuessWho.Catalog.Infrastructure.Recommendations;

/// <summary>
/// Asks the summarizer's model for famous people from many fields. Its answers are only proposals: the caller
/// checks every title against Wikipedia.
/// </summary>
internal sealed partial class LlmPersonRecommender(
    IChatClient chat,
    IOptions<KnowledgeSummarizerOptions> options,
    ILogger<LlmPersonRecommender> logger) : IPersonRecommender
{
    /// <summary>Fields the model is asked to mix; listed in a random order each time so lists differ.</summary>
    internal static readonly string[] Fields =
    [
        "science and medicine", "inventors and technology", "business and entrepreneurs", "music", "film and television",
        "sport", "literature", "visual arts and architecture", "philosophy and religion", "exploration and space travel",
        "history: rulers, leaders and revolutionaries", "politics and activism", "fashion and design", "comedy",
        "classical music and opera", "mathematics",
    ];

    // Names the model must avoid are listed in the prompt; past this many, only the most recent are sent.
    private const int MaxExcludedNames = 600;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<Result<IReadOnlyList<PersonCandidate>>> RecommendAsync(
        int count, IReadOnlyCollection<string> excludedNames, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(excludedNames);

        var settings = options.Value;
        var fields = Fields.OrderBy(_ => Random.Shared.Next()).ToList();
        List<ChatMessage> messages =
        [
            new(ChatRole.System, SystemPrompt(fields)),
            new(ChatRole.User, UserPrompt(count, excludedNames.TakeLast(MaxExcludedNames).ToList())),
        ];
        var chatOptions = new ChatOptions
        {
            MaxOutputTokens = settings.MaxOutputTokens,
            Temperature = settings.Temperature,
            Reasoning = settings.ReasoningEffort is { } effort ? new ReasoningOptions { Effort = effort } : null,
            ResponseFormat = settings.UseJsonMode ? ChatResponseFormat.Json : null,
        };

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(settings.TimeoutSeconds));
        try
        {
            var response = await chat.GetResponseAsync(messages, chatOptions, timeout.Token);
            var people = Parse(response.Text);
            if (people is null)
            {
                LogInvalidOutput(response.Text.Length, response.FinishReason?.Value);
                return PersonRecommenderErrors.InvalidOutput;
            }

            return Result.Success<IReadOnlyList<PersonCandidate>>(people);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            LogTimedOut(settings.TimeoutSeconds);
            return PersonRecommenderErrors.TimedOut;
        }
#pragma warning disable CA1031 // A provider failure is reported to the admin, not thrown.
        catch (Exception exception) when (exception is not OperationCanceledException)
#pragma warning restore CA1031
        {
            LogProviderFailed(exception, settings.Provider);
            return PersonRecommenderErrors.Failed;
        }
    }

    internal static string SystemPrompt(IReadOnlyList<string> fields) =>
        $$"""
        You pick people for a daily guessing game. Players try to identify a famous person by asking yes/no
        questions, so every person must be widely known around the world and have a detailed English Wikipedia
        article.

        Rules:
        - Mix many fields; no field may have more than a fifth of the list. Fields to draw from: {{string.Join("; ", fields)}}.
        - Mix eras (ancient to living today), regions of the world and genders.
        - Only real people; no fictional characters, groups, bands or animals.
        - Never repeat a person, and never suggest anyone from the list of excluded names, under any name.
        - "wikipedia_title" is the exact title of the person's English Wikipedia article, with any disambiguation
          suffix, for example "Prince (musician)".
        - Reply with JSON only, without code fences or comments, in this shape:
          {"people": [{"name": "Marie Curie", "wikipedia_title": "Marie Curie"}]}
        """;

    internal static string UserPrompt(int count, IReadOnlyCollection<string> excludedNames) =>
        excludedNames.Count == 0
            ? $"Suggest {count} people."
            : $"""
              Suggest {count} people. Excluded names (already in the game):
              {string.Join("; ", excludedNames)}
              """;

    /// <summary>Reads the people from the model output; <c>null</c> when it is not the expected JSON.</summary>
    internal static List<PersonCandidate>? Parse(string output)
    {
        var text = output.Trim();
        // Some models wrap JSON in a Markdown code fence despite being asked not to.
        if (text.StartsWith("```", StringComparison.Ordinal))
        {
            var firstLineEnd = text.IndexOf('\n', StringComparison.Ordinal);
            var fenceEnd = text.LastIndexOf("```", StringComparison.Ordinal);
            text = firstLineEnd >= 0 && fenceEnd > firstLineEnd ? text[(firstLineEnd + 1)..fenceEnd].Trim() : text;
        }

        try
        {
            var people = JsonSerializer.Deserialize<Reply>(text, Json)?.People;
            return people?
                .Where(p => !string.IsNullOrWhiteSpace(p.Name) && !string.IsNullOrWhiteSpace(p.WikipediaTitle))
                .Select(p => new PersonCandidate(p.Name!.Trim(), p.WikipediaTitle!.Trim()))
                .ToList();
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private sealed record Reply([property: JsonPropertyName("people")] IReadOnlyList<ReplyPerson>? People);

    private sealed record ReplyPerson(
        [property: JsonPropertyName("name")] string? Name,
        [property: JsonPropertyName("wikipedia_title")] string? WikipediaTitle);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Person recommender returned {Length} characters that are not a list of people (finish reason {FinishReason})")]
    private partial void LogInvalidOutput(int length, string? finishReason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Person recommender did not respond within {TimeoutSeconds} s")]
    private partial void LogTimedOut(double timeoutSeconds);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Person recommender provider {Provider} failed")]
    private partial void LogProviderFailed(Exception exception, KnowledgeSummarizerProvider provider);
}
