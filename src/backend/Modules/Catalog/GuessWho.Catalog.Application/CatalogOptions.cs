namespace GuessWho.Catalog.Application;

public sealed class CatalogOptions
{
    public const string SectionName = "Catalog";

    /// <summary>
    /// Knowledge texts longer than this are still stored and summarized, but flagged: summarizing them is
    /// expensive and may exceed the context window of the summarizer model. Texts are never truncated.
    /// </summary>
    public int MaxKnowledgeChars { get; set; } = 200_000;

    public long MaxImageBytes { get; set; } = 5 * 1024 * 1024;
}
