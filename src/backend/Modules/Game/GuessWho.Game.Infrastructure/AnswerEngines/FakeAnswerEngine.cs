using System.Text.RegularExpressions;
using GuessWho.Game.Application;

namespace GuessWho.Game.Infrastructure.AnswerEngines;

/// <summary>
/// A stand-in for an LLM: "correct" when the question contains the person's surname, "yes" when a significant
/// word of the question occurs in the knowledge text, otherwise "no"; "dont_know" when the question has no
/// significant words. Good enough for tests and
/// for clicking through the game without an API key - not for real play.
/// </summary>
internal sealed partial class FakeAnswerEngine : IAnswerEngine
{
    private static readonly HashSet<string> StopWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "about", "been", "does", "ever", "from", "have", "person", "someone", "that", "their", "them", "there",
        "they", "this", "were", "what", "when", "which", "with", "your",
    };

    public Task<EngineAnswer> AnswerAsync(AnswerRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var surname = Word().Matches(request.PersonName).LastOrDefault()?.Value;
        if (surname is not null && Word().Matches(request.Question)
                .Any(match => string.Equals(match.Value, surname, StringComparison.OrdinalIgnoreCase)))
        {
            return Task.FromResult(EngineAnswer.Success("""{"answer":"correct"}"""));
        }

        var keywords = Word().Matches(request.Question)
            .Select(match => match.Value)
            .Where(word => word.Length >= 4 && !StopWords.Contains(word))
            .ToList();

        var answer = keywords.Count == 0
            ? "dont_know"
            : keywords.Any(word => Regex.IsMatch(
                request.KnowledgeText, $@"\b{Regex.Escape(word)}\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                ? "yes"
                : "no";

        return Task.FromResult(EngineAnswer.Success($$"""{"answer":"{{answer}}"}"""));
    }

    [GeneratedRegex(@"\p{L}+")]
    private static partial Regex Word();
}
