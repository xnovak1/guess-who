using System.Text.Json;

namespace GuessWho.PerformanceTests;

/// <summary>A person, their Wikipedia article and questions with the answers a perfect engine gives.</summary>
internal sealed record QuestionSet(QuestionSetPerson Person, Dictionary<string, string> Categories, List<EvaluationQuestion> Questions)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static QuestionSet Load(string fileName)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Data", fileName);
        return JsonSerializer.Deserialize<QuestionSet>(File.ReadAllText(path), Json)
               ?? throw new InvalidOperationException($"{path} is empty.");
    }
}

internal sealed record QuestionSetPerson(string DisplayName, string[] Aliases, string Language, string Title)
{
    public string[] Names => [DisplayName, .. Aliases];
}

/// <param name="Expected">The best answer: <c>yes</c>, <c>no</c>, <c>dont_know</c> or <c>correct</c>.</param>
/// <param name="Accepted">Other answers that are defensible (typically dont_know when the text is silent).</param>
internal sealed record EvaluationQuestion(string Id, string Category, string Question, string Expected, string[]? Accepted)
{
    public bool Accepts(string answer) => answer == Expected || (Accepted?.Contains(answer) ?? false);
}
