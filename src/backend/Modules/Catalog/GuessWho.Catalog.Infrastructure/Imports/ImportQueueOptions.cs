namespace GuessWho.Catalog.Infrastructure.Imports;

/// <summary>Bound from the <c>Catalog:Imports</c> configuration section.</summary>
public sealed class ImportQueueOptions
{
    public const string SectionName = "Catalog:Imports";

    /// <summary>
    /// Jobs that run at the same time. Each one downloads from Wikipedia and calls the summarizer, so keep it low
    /// to stay polite to Wikipedia and within the LLM provider's rate limits.
    /// </summary>
    public int Workers { get; set; } = 2;

    /// <summary>
    /// How often the worker also looks in the database for queued jobs, in case a job was saved but never reached
    /// the in-process queue (for example after a failed database call).
    /// </summary>
    public TimeSpan SweepInterval { get; set; } = TimeSpan.FromMinutes(1);
}
