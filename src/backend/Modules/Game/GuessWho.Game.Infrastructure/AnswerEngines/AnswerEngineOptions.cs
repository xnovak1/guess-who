using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;

namespace GuessWho.Game.Infrastructure.AnswerEngines;

public enum AnswerEngineProvider
{
    /// <summary>Keyword matching without any model; for tests and running without an API key.</summary>
    Fake,

    /// <summary>
    /// Any OpenAI-compatible chat completions API: OpenAI, Azure OpenAI (<c>/openai/v1</c>), OpenRouter,
    /// Groq, Mistral, vLLM, LM Studio and others. Set <see cref="AnswerEngineOptions.Endpoint"/> for non-OpenAI hosts.
    /// </summary>
    OpenAICompatible,

    /// <summary>Anthropic Claude through the official Anthropic SDK.</summary>
    Anthropic,

    /// <summary>A local or remote Ollama server.</summary>
    Ollama,

    /// <summary>
    /// OpenRouter's OpenAI-compatible chat API (<c>https://openrouter.ai/api/v1</c> unless
    /// <see cref="AnswerEngineOptions.Endpoint"/> is set); <see cref="AnswerEngineOptions.Model"/> is an OpenRouter
    /// model id such as <c>google/gemini-2.5-flash-lite</c>.
    /// </summary>
    OpenRouter,

    /// <summary>
    /// TypeSafe's Jev decision model through OpenRouter's Decisions API. Jev generates no text: it picks
    /// yes, no or dont_know with a probability. <see cref="AnswerEngineOptions.Model"/> is e.g. <c>typesafe/jev-1.13</c>;
    /// <see cref="AnswerEngineOptions.Endpoint"/> overrides the full decisions URL.
    /// </summary>
    Jev,
}

/// <summary>Which LLM answers the questions. Bound from the <c>AnswerEngine</c> configuration section.</summary>
public sealed class AnswerEngineOptions
{
    public const string SectionName = "AnswerEngine";

    public AnswerEngineProvider Provider { get; set; } = AnswerEngineProvider.Fake;

    // Blank values count as unset: deployments pass every setting as an environment variable, often empty.

    /// <summary>Model (or deployment) identifier, as the provider names it.</summary>
    public string? Model { get; set => field = Blank(value); }

    /// <summary>
    /// Base URL of the API; optional for OpenAI, Anthropic and OpenRouter, defaults to localhost for Ollama.
    /// For Jev it is the full URL of the decisions endpoint.
    /// </summary>
    public string? Endpoint { get; set => field = Blank(value); }

    public string? ApiKey { get; set => field = Blank(value); }

    public double TimeoutSeconds { get; set; } = 30;

    /// <summary>Upper bound of generated tokens. Leave room for models that think before answering.</summary>
    public int MaxOutputTokens { get; set; } = 2048;

    /// <summary>Sampling temperature; sent only when set, since some models reject sampling parameters.</summary>
    public float? Temperature { get; set; }

    /// <summary>
    /// Reasoning effort of models that think before answering; sent only when set. Low or None keeps
    /// reasoning models fast and cheap, since a yes/no answer rarely needs long thinking.
    /// </summary>
    public ReasoningEffort? ReasoningEffort { get; set; }

    /// <summary>Ask the provider for JSON matching a schema; turn off for providers that do not support it.</summary>
    public bool UseJsonSchema { get; set; } = true;

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;
}

internal sealed class ValidateAnswerEngineOptions : IValidateOptions<AnswerEngineOptions>
{
    public ValidateOptionsResult Validate(string? name, AnswerEngineOptions options)
    {
        var failures = new List<string>();

        if (options.TimeoutSeconds <= 0)
        {
            failures.Add("AnswerEngine:TimeoutSeconds must be positive.");
        }

        if (options.MaxOutputTokens <= 0)
        {
            failures.Add("AnswerEngine:MaxOutputTokens must be positive.");
        }

        if (options.Provider == AnswerEngineProvider.Fake)
        {
            return Result(failures);
        }

        if (string.IsNullOrWhiteSpace(options.Model))
        {
            failures.Add($"AnswerEngine:Model is required for provider {options.Provider}.");
        }

        if (options.Endpoint is not null
            && !(Uri.TryCreate(options.Endpoint, UriKind.Absolute, out var endpoint)
                 && (endpoint.Scheme == Uri.UriSchemeHttp || endpoint.Scheme == Uri.UriSchemeHttps)))
        {
            failures.Add("AnswerEngine:Endpoint must be an absolute http(s) URL.");
        }

        // Hosted APIs need a key; self-hosted OpenAI-compatible servers (custom endpoint) and Ollama may not.
        var needsKey = options.Provider is AnswerEngineProvider.Anthropic or AnswerEngineProvider.OpenRouter
                           or AnswerEngineProvider.Jev
                       || (options.Provider == AnswerEngineProvider.OpenAICompatible && options.Endpoint is null);
        if (needsKey && string.IsNullOrWhiteSpace(options.ApiKey))
        {
            failures.Add($"AnswerEngine:ApiKey is required for provider {options.Provider}.");
        }

        return Result(failures);
    }

    private static ValidateOptionsResult Result(List<string> failures) =>
        failures.Count > 0 ? ValidateOptionsResult.Fail(failures) : ValidateOptionsResult.Success;
}
