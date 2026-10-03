using System.Text.Json;
using GuessWho.Catalog.Infrastructure;

namespace GuessWho.PerformanceTests;

/// <summary>
/// Every name of the bundled catalog, as the game passes them to the verifier: guessing one of the other
/// people is forced to "no".
/// </summary>
internal static class CatalogNames
{
    private const string ResourceName = "GuessWho.Catalog.Seeding.persons.json";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static IReadOnlyCollection<string> Load()
    {
        using var stream = typeof(CatalogModule).Assembly.GetManifestResourceStream(ResourceName)
                           ?? throw new InvalidOperationException($"Embedded resource {ResourceName} is missing.");
        var persons = JsonSerializer.Deserialize<List<Seed>>(stream, Json) ?? [];
        return [.. persons.SelectMany(person => (string[])[person.DisplayName, .. person.Aliases ?? []])];
    }

    private sealed record Seed(string DisplayName, string[]? Aliases);
}
