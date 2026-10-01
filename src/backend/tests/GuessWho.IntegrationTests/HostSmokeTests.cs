using System.Net;
using GuessWho.IntegrationTests.Infrastructure;

namespace GuessWho.IntegrationTests;

[Collection(ApiTestGroup.Name)]
public class HostSmokeTests(ApiFactory factory)
{
    [Theory]
    [InlineData("/health")]
    [InlineData("/alive")]
    public async Task HealthEndpoints_ReturnHealthy(string path)
    {
        using var client = factory.CreateClient();

        var response = await client.GetAsync(new Uri(path, UriKind.Relative), TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).ShouldBe("Healthy");
    }

    [Fact]
    public async Task UnknownApiRoute_ReturnsProblemDetails404()
    {
        using var client = factory.CreateClient();

        var response = await client.GetAsync(
            new Uri("/api/does-not-exist", UriKind.Relative), TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");
    }
}
