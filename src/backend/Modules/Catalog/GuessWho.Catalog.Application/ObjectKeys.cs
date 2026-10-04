namespace GuessWho.Catalog.Application;

/// <summary>Layout of the object storage bucket.</summary>
internal static class ObjectKeys
{
    public static string Knowledge(Guid personId, long revisionId) => $"knowledge/{personId}/{revisionId}.txt";

    public static string Summary(Guid personId, long revisionId) => $"knowledge/{personId}/{revisionId}.summary.json";

    // Images get a fresh name on every change so browsers and proxies never serve a stale face.
    public static string Image(Guid personId, string extension) => $"images/{personId}/{Guid.CreateVersion7():N}{extension}";
}
