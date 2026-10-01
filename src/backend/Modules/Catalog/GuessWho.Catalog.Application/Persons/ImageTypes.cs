namespace GuessWho.Catalog.Application.Persons;

internal static class ImageTypes
{
    private static readonly Dictionary<string, string> Extensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ["image/jpeg"] = ".jpg",
        ["image/png"] = ".png",
        ["image/webp"] = ".webp",
    };

    /// <summary>Returns the file extension for a supported image media type, or <c>null</c>.</summary>
    public static string? ExtensionFor(string? contentType)
    {
        var mediaType = contentType?.Split(';', 2)[0].Trim();
        return mediaType is not null && Extensions.TryGetValue(mediaType, out var extension) ? extension : null;
    }

    public static string Normalize(string contentType) => contentType.Split(';', 2)[0].Trim().ToLowerInvariant();
}
