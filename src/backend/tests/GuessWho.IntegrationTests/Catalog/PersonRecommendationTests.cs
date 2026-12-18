using System.Net;
using System.Net.Http.Json;
using GuessWho.Catalog.Application.Persons;
using GuessWho.Catalog.Application.Recommendations;
using GuessWho.Catalog.Domain.Imports;
using GuessWho.IntegrationTests.Infrastructure;
using GuessWho.SharedKernel.Infrastructure;

namespace GuessWho.IntegrationTests.Catalog;

/// <summary>
/// Recommending famous people and importing the accepted ones. Without a summarizer model the app recommends from
/// its built-in list.
/// </summary>
[Collection(ApiTestGroup.Name)]
public class PersonRecommendationTests(ApiFactory factory)
{
    private const string Recommendations = $"{AdminCatalog.Persons}/recommendations";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly HttpClient _admin = factory.CreateClient(Roles.Admin);

    [Fact]
    public async Task Recommend_RequiresAdminRole()
    {
        using var user = factory.CreateClient(Roles.User);

        var response = await user.PostAsJsonAsync(Recommendations, new { count = 10 }, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Recommend_RejectsTooManyPeople()
    {
        var response = await _admin.PostAsJsonAsync(Recommendations, new { count = 51 }, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task RecommendThenImport_AddsTheAcceptedPeople_WhoAreNotRecommendedAgain()
    {
        var response = await _admin.PostAsJsonAsync(Recommendations, new { count = 10 }, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var recommended = (await response.Content.ReadFromJsonAsync<List<PersonRecommendation>>(AdminCatalog.Json, Ct))!;
        recommended.Count.ShouldBe(10);
        recommended.ShouldAllBe(r => r.WikipediaUrl.StartsWith("https://en.wikipedia.org/wiki/", StringComparison.Ordinal));

        // The admin declines all but two.
        var accepted = recommended.Take(2).ToList();
        var import = await _admin.PostAsJsonAsync(
            $"{Recommendations}/import",
            new ImportRecommendationsRequest(accepted.Select(r => new PersonFromWikipediaInput(r.WikipediaUrl, r.Name)).ToList()),
            AdminCatalog.Json,
            Ct);
        import.StatusCode.ShouldBe(HttpStatusCode.OK);
        var results = (await import.Content.ReadFromJsonAsync<List<ImportRecommendationResult>>(AdminCatalog.Json, Ct))!;
        results.Select(r => r.Person?.DisplayName).ShouldBe(accepted.Select(r => (string?)r.Name));
        foreach (var result in results)
        {
            result.Person!.Import.ShouldNotBeNull();
            (await AdminCatalog.WaitForJobAsync(_admin, result.Person.Import.Id, Ct)).Status.ShouldBe(ImportJobStatus.Succeeded);
        }

        // Importing the same person again is reported, not fatal.
        var again = await _admin.PostAsJsonAsync(
            $"{Recommendations}/import",
            new ImportRecommendationsRequest([new PersonFromWikipediaInput(accepted[0].WikipediaUrl, accepted[0].Name)]),
            AdminCatalog.Json,
            Ct);
        var repeated = (await again.Content.ReadFromJsonAsync<List<ImportRecommendationResult>>(AdminCatalog.Json, Ct))!;
        repeated.ShouldHaveSingleItem().Error!.Code.ShouldBe("person.already_exists");

        var next = await _admin.PostAsJsonAsync(Recommendations, new { count = 50 }, Ct);
        var nextNames = (await next.Content.ReadFromJsonAsync<List<PersonRecommendation>>(AdminCatalog.Json, Ct))!
            .Select(r => r.Name);
        nextNames.ShouldNotContain(accepted[0].Name);
        nextNames.ShouldNotContain(accepted[1].Name);
    }
}
