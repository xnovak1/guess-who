using System.Net;
using System.Text;
using GuessWho.Catalog.Application.Abstractions;
using GuessWho.Catalog.Infrastructure.Wikipedia;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace GuessWho.Catalog.UnitTests.Infrastructure;

public sealed class WikipediaClientTests : IDisposable
{
    private readonly StubHandler _handler = new();
    private readonly HttpClient _http;

    public WikipediaClientTests() => _http = new HttpClient(_handler);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _http.Dispose();
        _handler.Dispose();
    }

    private WikipediaClient Client =>
        new(_http, Options.Create(new WikipediaOptions()), NullLogger<WikipediaClient>.Instance);

    [Fact]
    public async Task ResolveTitles_FollowsNormalizationAndRedirects_AndDropsMissingAndDisambiguationPages()
    {
        // The shape of the MediaWiki Action API (formatversion=2) answer.
        _handler.Responses.Enqueue("""
            {"batchcomplete":true,"query":{
              "normalized":[{"fromencoded":false,"from":"Marie_Curie","to":"Marie Curie"},
                            {"fromencoded":false,"from":"Gautama_Buddha","to":"Gautama Buddha"},
                            {"fromencoded":false,"from":"No_such_person","to":"No such person"}],
              "redirects":[{"from":"Gautama Buddha","to":"The Buddha"}],
              "pages":[{"pageid":1,"ns":0,"title":"Marie Curie"},
                       {"pageid":2,"ns":0,"title":"The Buddha"},
                       {"pageid":3,"ns":0,"title":"Mercury","pageprops":{"disambiguation":""}},
                       {"ns":0,"title":"No such person","missing":true}]}}
            """);

        var result = await Client.ResolveTitlesAsync("en", ["Marie_Curie", "Gautama_Buddha", "Mercury", "No_such_person"], Ct);

        result.Value.ShouldBe(new Dictionary<string, string>
        {
            ["Marie_Curie"] = "Marie_Curie",
            ["Gautama_Buddha"] = "The_Buddha",
        });
        var request = _handler.Requests.ShouldHaveSingleItem();
        request.Host.ShouldBe("en.wikipedia.org");
        Uri.UnescapeDataString(request.Query).ShouldContain("titles=Marie_Curie|Gautama_Buddha|Mercury|No_such_person");
        request.Query.ShouldContain("redirects=1");
    }

    [Fact]
    public async Task ResolveTitles_AsksAtMostFiftyTitlesPerRequest()
    {
        var titles = Enumerable.Range(1, 60).Select(i => $"Person_{i}").ToList();
        _handler.Responses.Enqueue("""{"query":{"pages":[]}}""");
        _handler.Responses.Enqueue("""{"query":{"pages":[]}}""");

        var result = await Client.ResolveTitlesAsync("en", titles, Ct);

        result.IsSuccess.ShouldBeTrue();
        _handler.Requests.Count.ShouldBe(2);
    }

    [Fact]
    public async Task ResolveTitles_WhenWikipediaFails_IsUnavailable()
    {
        _handler.Status = HttpStatusCode.InternalServerError;

        var result = await Client.ResolveTitlesAsync("en", ["Marie_Curie"], Ct);

        result.Error.ShouldBe(WikipediaErrors.Unavailable);
    }

    private sealed class StubHandler : HttpMessageHandler
    {
        public Queue<string> Responses { get; } = new();

        public List<Uri> Requests { get; } = [];

        public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request.RequestUri!);
            return Task.FromResult(new HttpResponseMessage(Status)
            {
                Content = new StringContent(Responses.TryDequeue(out var body) ? body : "{}", Encoding.UTF8, "application/json"),
            });
        }
    }
}
