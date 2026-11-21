using Microsoft.Extensions.Options;

namespace GuessWho.Catalog.Infrastructure.Storage;

/// <summary>
/// Settings of the S3-compatible bucket the catalog used before its objects moved to PostgreSQL. Read from the
/// <c>Catalog:S3Import</c> section and used only by the one-time <see cref="S3ObjectImport"/> (and the storage
/// latency benchmark).
/// </summary>
public sealed class S3Options
{
    public const string SectionName = "Catalog:S3Import";

    /// <summary>Copy missing objects from the bucket into PostgreSQL on startup.</summary>
    public bool Enabled { get; set; }

    public string? ServiceUrl { get; set; }

    public string? AccessKey { get; set; }

    public string? SecretKey { get; set; }

    public string BucketName { get; set; } = "guesswho";

    public string Region { get; set; } = "us-east-1";

    /// <summary>Path-style URLs (<c>host/bucket/key</c>) are what MinIO and most S3-compatible services expect.</summary>
    public bool ForcePathStyle { get; set; } = true;
}

internal sealed class ValidateS3Options : IValidateOptions<S3Options>
{
    public ValidateOptionsResult Validate(string? name, S3Options options)
    {
        if (!options.Enabled)
        {
            return ValidateOptionsResult.Success;
        }

        var failures = new List<string>();
        if (string.IsNullOrWhiteSpace(options.ServiceUrl))
        {
            failures.Add("Catalog:S3Import:ServiceUrl is required when the S3 import is enabled.");
        }

        if (string.IsNullOrWhiteSpace(options.AccessKey) || string.IsNullOrWhiteSpace(options.SecretKey))
        {
            failures.Add("Catalog:S3Import:AccessKey and SecretKey are required when the S3 import is enabled.");
        }

        if (string.IsNullOrWhiteSpace(options.BucketName))
        {
            failures.Add("Catalog:S3Import:BucketName is required when the S3 import is enabled.");
        }

        return failures.Count > 0 ? ValidateOptionsResult.Fail(failures) : ValidateOptionsResult.Success;
    }
}
