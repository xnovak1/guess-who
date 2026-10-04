using System.Globalization;
using GuessWho.SharedKernel;

namespace GuessWho.Catalog.Application.Abstractions;

/// <summary>
/// Turns the full knowledge text of a person into a compact JSON fact sheet that follows the same template for
/// everyone. The answer engine reads the fact sheet, so every question costs a fraction of the whole article.
/// </summary>
public interface IKnowledgeSummarizer
{
    /// <summary>Returns the fact sheet as a JSON object.</summary>
    Task<Result<string>> SummarizeAsync(string personName, string knowledgeText, CancellationToken cancellationToken);
}

public static class KnowledgeSummaryErrors
{
    public static readonly Error Failed = Error.Unavailable(
        "knowledge_summary.failed", "The summarizer model could not be reached or refused the request.");

    public static readonly Error TimedOut = Error.Unavailable(
        "knowledge_summary.timeout", "The summarizer model did not respond in time.");

    public static readonly Error Truncated = Error.Unexpected(
        "knowledge_summary.truncated", "The summary was cut off at the output token limit.");

    /// <summary>
    /// <see cref="Truncated"/> with what the model spent its tokens on: thinking models count their reasoning
    /// tokens against the same limit, so a long article can use it up before the summary is written.
    /// </summary>
    public static Error TruncatedAt(int maxOutputTokens, long? outputTokens, long? reasoningTokens) => Error.Unexpected(
        Truncated.Code,
        FormattableString.Invariant(
            $"The summary was cut off at the output token limit of {maxOutputTokens} (generated {outputTokens?.ToString(CultureInfo.InvariantCulture) ?? "?"} tokens, {reasoningTokens?.ToString(CultureInfo.InvariantCulture) ?? "?"} of them reasoning). ")
        + "Raise Catalog:Summarizer:MaxOutputTokens, or lower Catalog:Summarizer:ReasoningEffort (e.g. Low).");

    public static readonly Error InvalidOutput = Error.Unexpected(
        "knowledge_summary.invalid_output", "The summarizer model did not return a JSON object.");
}
