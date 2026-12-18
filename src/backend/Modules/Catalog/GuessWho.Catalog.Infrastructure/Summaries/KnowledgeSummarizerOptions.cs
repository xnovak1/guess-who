using System.Text.Json;
using GuessWho.SharedKernel.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;

namespace GuessWho.Catalog.Infrastructure.Summaries;

public enum KnowledgeSummarizerProvider
{
    /// <summary>No model: the "summary" is the start of the article; for tests and running without an API key.</summary>
    Fake,

    /// <summary>Any OpenAI-compatible chat completions API; set <see cref="KnowledgeSummarizerOptions.Endpoint"/> for non-OpenAI hosts.</summary>
    OpenAICompatible,

    /// <summary>OpenRouter; <see cref="KnowledgeSummarizerOptions.Model"/> is an OpenRouter model id.</summary>
    OpenRouter,

    /// <summary>Anthropic Claude through the official Anthropic SDK.</summary>
    Anthropic,

    /// <summary>A local or remote Ollama server.</summary>
    Ollama,
}

/// <summary>
/// Which LLM turns Wikipedia articles into compact JSON fact sheets. Independent of the answer engine: summarizing
/// runs once per article and needs a large context window, answering runs for every question and should be cheap.
/// Bound from the <c>Catalog:Summarizer</c> configuration section.
/// </summary>
public sealed class KnowledgeSummarizerOptions
{
    public const string SectionName = "Catalog:Summarizer";

    public const string DefaultTemplateFile = "person-summary-template.json";

    public KnowledgeSummarizerProvider Provider { get; set; } = KnowledgeSummarizerProvider.Fake;

    // Blank values count as unset: deployments pass every setting as an environment variable, often empty.

    /// <summary>Model (or deployment) identifier, as the provider names it. Needs a context window that fits whole articles.</summary>
    public string? Model { get; set => field = Blank(value); }

    /// <summary>Base URL of the API; optional for OpenAI, Anthropic and OpenRouter, defaults to localhost for Ollama.</summary>
    public string? Endpoint { get; set => field = Blank(value); }

    public string? ApiKey { get; set => field = Blank(value); }

    /// <summary>Long articles take a while to read; this is per article, not per question.</summary>
    public double TimeoutSeconds { get; set; } = 300;

    /// <summary>
    /// Upper bound of generated tokens. A filled-in template is usually 1,000–3,000 tokens, but thinking models count
    /// their reasoning against this limit too, and reading a long article can take thousands of reasoning tokens.
    /// Only generated tokens are billed, so a generous limit costs nothing extra.
    /// </summary>
    public int MaxOutputTokens { get; set; } = 16384;

    /// <summary>Sampling temperature; sent only when set, since some models reject sampling parameters.</summary>
    public float? Temperature { get; set; }

    /// <summary>Reasoning effort of models that think before answering; sent only when set.</summary>
    public ReasoningEffort? ReasoningEffort { get; set; }

    /// <summary>Ask the provider for a JSON object; turn off for providers that do not support it.</summary>
    public bool UseJsonMode { get; set; } = true;

    /// <summary>
    /// JSON template the summaries follow. Defaults to <c>Summaries/person-summary-template.json</c> next to the app;
    /// point it at another file to change the template without rebuilding.
    /// </summary>
    public string? TemplatePath { get; set => field = Blank(value); }

    /// <summary>On startup, queue a summary job for every person whose article is stored but not summarized.</summary>
    public bool BackfillOnStartup { get; set; } = true;

    public string ResolvedTemplatePath =>
        TemplatePath ?? Path.Combine(AppContext.BaseDirectory, "Summaries", DefaultTemplateFile);

    internal LlmProvider ChatProvider => Provider switch
    {
        KnowledgeSummarizerProvider.OpenAICompatible => LlmProvider.OpenAICompatible,
        KnowledgeSummarizerProvider.OpenRouter => LlmProvider.OpenRouter,
        KnowledgeSummarizerProvider.Anthropic => LlmProvider.Anthropic,
        KnowledgeSummarizerProvider.Ollama => LlmProvider.Ollama,
        _ => throw new InvalidOperationException($"Provider {Provider} does not use a chat client."),
    };

    public LlmClientSettings ToClientSettings() => new(ChatProvider, Model!, Endpoint, ApiKey, MaxOutputTokens);

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;
}

internal sealed class ValidateKnowledgeSummarizerOptions : IValidateOptions<KnowledgeSummarizerOptions>
{
    private const string Section = "Catalog:Summarizer";

    public ValidateOptionsResult Validate(string? name, KnowledgeSummarizerOptions options)
    {
        var failures = new List<string>();

        if (options.TimeoutSeconds <= 0)
        {
            failures.Add($"{Section}:TimeoutSeconds must be positive.");
        }

        if (options.MaxOutputTokens <= 0)
        {
            failures.Add($"{Section}:MaxOutputTokens must be positive.");
        }

        if (SummaryTemplate.TryLoad(options.ResolvedTemplatePath, out var error) is null)
        {
            failures.Add($"{Section}:TemplatePath: {error}");
        }

        if (options.Provider == KnowledgeSummarizerProvider.Fake)
        {
            return Result(failures);
        }

        if (string.IsNullOrWhiteSpace(options.Model))
        {
            failures.Add($"{Section}:Model is required for provider {options.Provider}.");
        }

        if (!LlmSettingsRules.IsValidEndpoint(options.Endpoint))
        {
            failures.Add($"{Section}:Endpoint must be an absolute http(s) URL.");
        }

        if (LlmSettingsRules.RequiresApiKey(options.ChatProvider, options.Endpoint)
            && string.IsNullOrWhiteSpace(options.ApiKey))
        {
            failures.Add($"{Section}:ApiKey is required for provider {options.Provider}.");
        }

        return Result(failures);
    }

    private static ValidateOptionsResult Result(List<string> failures) =>
        failures.Count > 0 ? ValidateOptionsResult.Fail(failures) : ValidateOptionsResult.Success;
}

/// <summary>The JSON template every summary follows, as written in the template file.</summary>
public sealed class SummaryTemplate(string text)
{
    public string Text { get; } = text;

    public static SummaryTemplate Load(string path) =>
        TryLoad(path, out var error) ?? throw new InvalidOperationException(error);

    /// <summary>Reads and checks the template; returns <c>null</c> with the reason when it is unusable.</summary>
    public static SummaryTemplate? TryLoad(string path, out string? error)
    {
        if (!File.Exists(path))
        {
            error = $"the template file '{path}' does not exist.";
            return null;
        }

        var text = File.ReadAllText(path);
        try
        {
            using var document = JsonDocument.Parse(text);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                error = $"the template file '{path}' must contain a JSON object.";
                return null;
            }
        }
        catch (JsonException exception)
        {
            error = $"the template file '{path}' is not valid JSON: {exception.Message}";
            return null;
        }

        error = null;
        return new SummaryTemplate(text.Trim());
    }
}
