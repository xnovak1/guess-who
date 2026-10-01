namespace GuessWho.Catalog.Application;

public sealed class CatalogOptions
{
    public const string SectionName = "Catalog";

    /// <summary>
    /// Knowledge texts longer than this are still stored, but flagged: they make every LLM answer expensive.
    /// Texts are never truncated.
    /// </summary>
    public int MaxKnowledgeChars { get; set; } = 200_000;

    public long MaxImageBytes { get; set; } = 5 * 1024 * 1024;
}
