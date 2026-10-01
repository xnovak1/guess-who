using System.Data.Common;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace GuessWho.Catalog.Infrastructure.Storage;

/// <summary>
/// S3-compatible storage settings. Read from the <c>S3</c> section; locally the Aspire MinIO connection
/// string (<c>ConnectionStrings:minio</c>) overrides endpoint and credentials.
/// </summary>
public sealed class S3Options
{
    public const string SectionName = "S3";
    public const string MinioConnectionName = "minio";

    public string? ServiceUrl { get; set; }

    public string? AccessKey { get; set; }

    public string? SecretKey { get; set; }

    public string BucketName { get; set; } = "guesswho";

    public string Region { get; set; } = "us-east-1";

    /// <summary>Path-style URLs (<c>host/bucket/key</c>) are what MinIO and most S3-compatible services expect.</summary>
    public bool ForcePathStyle { get; set; } = true;

    /// <summary>Create the bucket on startup when it is missing (development and tests).</summary>
    public bool CreateBucketIfMissing { get; set; } = true;
}

internal sealed class ConfigureS3Options(IConfiguration configuration) : IConfigureOptions<S3Options>
{
    public void Configure(S3Options options)
    {
        configuration.GetSection(S3Options.SectionName).Bind(options);

        var connectionString = configuration.GetConnectionString(S3Options.MinioConnectionName);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return;
        }

        var parts = new DbConnectionStringBuilder { ConnectionString = connectionString };
        if (parts.TryGetValue("Endpoint", out var endpoint))
        {
            options.ServiceUrl = endpoint.ToString();
        }

        if (parts.TryGetValue("AccessKey", out var accessKey))
        {
            options.AccessKey = accessKey.ToString();
        }

        if (parts.TryGetValue("SecretKey", out var secretKey))
        {
            options.SecretKey = secretKey.ToString();
        }
    }
}

internal sealed class ValidateS3Options : IValidateOptions<S3Options>
{
    public ValidateOptionsResult Validate(string? name, S3Options options)
    {
        var failures = new List<string>();
        if (string.IsNullOrWhiteSpace(options.ServiceUrl))
        {
            failures.Add("S3:ServiceUrl (or ConnectionStrings:minio) is required.");
        }

        if (string.IsNullOrWhiteSpace(options.AccessKey) || string.IsNullOrWhiteSpace(options.SecretKey))
        {
            failures.Add("S3:AccessKey and S3:SecretKey are required.");
        }

        if (string.IsNullOrWhiteSpace(options.BucketName))
        {
            failures.Add("S3:BucketName is required.");
        }

        return failures.Count > 0 ? ValidateOptionsResult.Fail(failures) : ValidateOptionsResult.Success;
    }
}
