using GuessWho.Catalog.Application.Abstractions;
using GuessWho.Game.Application;
using Microsoft.AspNetCore.Authentication;
using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Mvc.Testing.Handlers;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Testcontainers.PostgreSql;

namespace GuessWho.IntegrationTests.Infrastructure;

/// <summary>
/// Hosts the API against a real PostgreSQL 18 container. External services (Wikipedia)
/// and the knowledge summarizer are replaced by stubs, and a header-driven test scheme stands in for sign-in.
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private const string TestOrCookieScheme = "TestOrCookie";

    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:18").Build();

    public StubWikipediaClient Wikipedia { get; } = new();

    public StubAnswerEngine AnswerEngine { get; } = new();

    public StubKnowledgeSummarizer Summarizer { get; } = new();

    public async ValueTask InitializeAsync()
    {
        await _postgres.StartAsync();
    }

    public const string AdminUsername = "test_admin";
    public const string AdminPassword = "admin-password-for-tests";

    /// <summary>A browser-like client: keeps cookies and sends the antiforgery token like the SPA does.</summary>
    public new HttpClient CreateClient() => CreateClientFor(this);

    /// <summary>A browser-like client signed in (via the test scheme) in the given role, or anonymous.</summary>
    public HttpClient CreateClient(string? role) => CreateClientFor(this, role);

    /// <summary>A client that keeps cookies but never sends an antiforgery token.</summary>
    public HttpClient CreateClientWithoutAntiforgery() =>
        CreateDefaultClient(ClientOptions.BaseAddress, new CookieContainerHandler(new CookieContainer()));

    public static HttpClient CreateClientFor(WebApplicationFactory<Program> factory, string? role = null)
    {
        ArgumentNullException.ThrowIfNull(factory);

        var cookies = new CookieContainer();
        var baseAddress = factory.ClientOptions.BaseAddress;
        var client = factory.CreateDefaultClient(
            baseAddress,
            new AntiforgeryHandler(cookies, baseAddress),
            new CookieContainerHandler(cookies));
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
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:guesswho", _postgres.GetConnectionString());
        builder.UseSetting("Catalog:Seed:Enabled", "false");
        builder.UseSetting("Catalog:Summarizer:BackfillOnStartup", "false");
        builder.UseSetting("RateLimiting:QuestionsPerMinute", "1000");
        builder.UseSetting("RateLimiting:AuthAttemptsPerMinute", "1000");
        builder.UseSetting("RateLimiting:ChangePasswordPerMinute", "1000");
        builder.UseSetting("Identity:Admin:Username", AdminUsername);
        builder.UseSetting("Identity:Admin:Password", AdminPassword);

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IWikipediaClient>();
            services.AddSingleton<IWikipediaClient>(Wikipedia);
            services.RemoveAll<IKnowledgeSummarizer>();
            services.AddSingleton<IKnowledgeSummarizer>(Summarizer);
            services.RemoveAll<IAnswerEngine>();
            services.AddSingleton<IAnswerEngine>(AnswerEngine);

            // Requests with the test header use the test scheme; all others the real sign-in cookie.
            services.AddAuthentication(options => options.DefaultScheme = TestOrCookieScheme)
                .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuthHandler.SchemeName, _ => { })
                .AddPolicyScheme(TestOrCookieScheme, null, options => options.ForwardDefaultSelector = context =>
                    context.Request.Headers.ContainsKey(TestAuthHandler.RoleHeader)
                        ? TestAuthHandler.SchemeName
                        : IdentityConstants.ApplicationScheme);
        });
    }
}

[CollectionDefinition(Name)]
public sealed class ApiTestGroup : ICollectionFixture<ApiFactory>
{
    public const string Name = "api";
}
