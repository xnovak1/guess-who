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
/// (unless <c>Database:MigrateOnStartup</c> is false) and creates the storage bucket when configured to.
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

        if (scope.ServiceProvider.GetRequiredService<IOptions<S3Options>>().Value.CreateBucketIfMissing)
        {
            await scope.ServiceProvider.GetRequiredService<S3ObjectStore>().EnsureBucketExistsAsync(cancellationToken);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
