using GuessWho.Catalog.Application.Abstractions;
using GuessWho.Game.Application;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Testcontainers.Minio;
using Testcontainers.PostgreSql;

namespace GuessWho.IntegrationTests.Infrastructure;

/// <summary>
/// Hosts the API against real PostgreSQL 18 and MinIO containers. External services (Wikipedia)
/// are replaced by stubs, and a header-driven test scheme stands in for sign-in.
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    // MinIO no longer publishes images to Docker Hub; Chainguard's build is a maintained drop-in.
    private const string MinioImage = "cgr.dev/chainguard/minio:latest";

    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:18").Build();

    private readonly MinioContainer _minio = new MinioBuilder(MinioImage).Build();

    public StubWikipediaClient Wikipedia { get; } = new();

    public StubAnswerEngine AnswerEngine { get; } = new();

    public async ValueTask InitializeAsync()
    {
        await Task.WhenAll(_postgres.StartAsync(), _minio.StartAsync());
    }

    public HttpClient CreateClient(string? role)
    {
        var client = CreateClient();
        if (role is not null)
        {
            client.DefaultRequestHeaders.Add(TestAuthHandler.RoleHeader, role);
        }

        return client;
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        await _postgres.DisposeAsync();
        await _minio.DisposeAsync();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:guesswho", _postgres.GetConnectionString());
        builder.UseSetting(
            "ConnectionStrings:minio",
            $"Endpoint={_minio.GetConnectionString()};AccessKey={_minio.GetAccessKey()};SecretKey={_minio.GetSecretKey()}");
        builder.UseSetting("Catalog:Seed:Enabled", "false");
        builder.UseSetting("RateLimiting:QuestionsPerMinute", "1000");

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IWikipediaClient>();
            services.AddSingleton<IWikipediaClient>(Wikipedia);
            services.RemoveAll<IAnswerEngine>();
            services.AddSingleton<IAnswerEngine>(AnswerEngine);

            services.AddAuthentication(TestAuthHandler.SchemeName)
                .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuthHandler.SchemeName, _ => { });
        });
    }
}

[CollectionDefinition(Name)]
public sealed class ApiTestGroup : ICollectionFixture<ApiFactory>
{
    public const string Name = "api";
}
