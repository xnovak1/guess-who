using GuessWho.Catalog.Application.Abstractions;
using GuessWho.Catalog.Infrastructure.Persistence;
using GuessWho.Catalog.Infrastructure.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace GuessWho.Catalog.Infrastructure;

/// <summary>
/// Prepares the module before the app serves requests: applies database migrations
/// (unless <c>Database:MigrateOnStartup</c> is false) and, when <c>Catalog:S3Import:Enabled</c> is set, copies the
/// objects still missing in PostgreSQL from the old S3 bucket.
/// </summary>
internal sealed class CatalogInitializer(IServiceProvider services, IConfiguration configuration) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();

        if (configuration.GetValue("Database:MigrateOnStartup", defaultValue: true))
        {
            var db = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
            await db.Database.MigrateAsync(cancellationToken);
        }

        // Before the app serves requests (and before the summary backfill looks at anything), so no player ever
        // sees a person whose objects have not arrived yet.
        var s3 = scope.ServiceProvider.GetRequiredService<IOptions<S3Options>>().Value;
        if (s3.Enabled)
        {
            using var client = S3ObjectStore.CreateClient(s3);
            var persons = await scope.ServiceProvider.GetRequiredService<IPersonRepository>().ListAsync(cancellationToken);
            await scope.ServiceProvider.GetRequiredService<S3ObjectImport>().RunAsync(
                persons,
                new S3ObjectStore(client, s3.BucketName),
                scope.ServiceProvider.GetRequiredService<IObjectStore>(),
                cancellationToken);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
