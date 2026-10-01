using System.Text.Json;

namespace GuessWho.Game.Domain;

/// <summary>A question and the raw output an answer engine produced for it (<c>null</c> when the engine failed).</summary>
public sealed record AnswerCandidate(string Question, string? RawOutput);

/// <param name="Rule">The rule that decided the answer, for logging and tuning (see <see cref="AnswerRules"/>).</param>
public sealed record AnswerVerdict(Answer Answer, string Rule);

public static class AnswerRules
{
    public const string Accepted = "accepted";
    public const string EngineFailed = "engine_failed";
    public const string WrongIdentity = "wrong_identity";
    public const string NameLeak = "name_leak";
    public const string Unparseable = "unparseable";
}

/// <summary>
/// Deterministic checks applied to every engine answer before the player sees it. Rules run in order and
/// the first that decides wins; an answer passing every rule is accepted as parsed. The engine can only
/// produce Yes, No or Don't know - a correct guess is recognized by <see cref="NameGuessMatcher"/> alone.
/// </summary>
public static class AnswerVerifier
{
    private static readonly IReadOnlyList<(string Name, Func<VerificationContext, Answer?> Decide)> Rules =
    [
        (AnswerRules.EngineFailed, context => context.Candidate.RawOutput is null ? Answer.DontKnow : null),

        // Guessing someone else from the catalog is always wrong, whatever the engine thinks.
        (AnswerRules.WrongIdentity, context =>
            NameGuessMatcher.IsGuessOf(context.Candidate.Question, context.OtherNames) ? Answer.No : null),

        // Output must never reveal the person; any of their name words in it discards the answer.
        (AnswerRules.NameLeak, context => context.LeaksName() ? Answer.DontKnow : null),

        (AnswerRules.Unparseable, context => context.Parsed is null ? Answer.DontKnow : null),
    ];

    public static AnswerVerdict Verify(
        AnswerCandidate candidate, IReadOnlyCollection<string> personNames, IReadOnlyCollection<string> catalogNames)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        ArgumentNullException.ThrowIfNull(personNames);
        ArgumentNullException.ThrowIfNull(catalogNames);

        var context = new VerificationContext(candidate, personNames, catalogNames);
        foreach (var (name, decide) in Rules)
        {
            if (decide(context) is { } answer)
            {
                return new AnswerVerdict(answer, name);
            }
        }

        return new AnswerVerdict(context.Parsed!.Value, AnswerRules.Accepted);
    }

    /// <summary>Accepts a bare <c>yes</c>/<c>no</c>/<c>dont_know</c> or a JSON object with that <c>answer</c>.</summary>
    internal static Answer? Parse(string rawOutput)
    {
        var text = rawOutput.Trim();
        if (text.StartsWith('{'))
        {
            try
            {
                using var json = JsonDocument.Parse(text);
                if (json.RootElement.ValueKind != JsonValueKind.Object
                    || !json.RootElement.TryGetProperty("answer", out var answer)
                    || answer.ValueKind != JsonValueKind.String)
                {
                    return null;
                }

                text = answer.GetString()!.Trim();
            }
            catch (JsonException)
            {
                return null;
            }
        }

        return text.TrimEnd('.', '!').ToLowerInvariant() switch
        {
            "yes" => Answer.Yes,
            "no" => Answer.No,
            "dont_know" => Answer.DontKnow,
            _ => null,
        };
    }

    private sealed class VerificationContext(
        AnswerCandidate candidate, IReadOnlyCollection<string> personNames, IReadOnlyCollection<string> catalogNames)
    {
        private readonly Lazy<Answer?> _parsed = new(() => Parse(candidate.RawOutput!));

        public AnswerCandidate Candidate { get; } = candidate;

        public Answer? Parsed => _parsed.Value;

        public IEnumerable<string> OtherNames
        {
            get
            {
                var own = personNames.Select(NameText.Normalize).ToHashSet(StringComparer.Ordinal);
                return catalogNames.Where(name => !own.Contains(NameText.Normalize(name)));
            }
        }

        public bool LeaksName()
        {
            var outputWords = NameText.Normalize(Candidate.RawOutput).Split(' ').ToHashSet(StringComparer.Ordinal);
            return personNames
                .SelectMany(name => NameText.CoreTokens(NameText.Normalize(name)))
                .Any(word => word.Length >= 3 && outputWords.Contains(word));
        }
    }
}
