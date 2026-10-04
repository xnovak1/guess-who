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

    public static readonly Error InvalidOutput = Error.Unexpected(
        "knowledge_summary.invalid_output", "The summarizer model did not return a JSON object.");
}
