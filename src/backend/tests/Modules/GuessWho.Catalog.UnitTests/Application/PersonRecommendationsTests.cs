using GuessWho.Catalog.Application.Abstractions;
using GuessWho.Catalog.Application.Persons;
using GuessWho.Catalog.Application.Recommendations;
using GuessWho.Catalog.Domain.Persons;
using GuessWho.SharedKernel;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace GuessWho.Catalog.UnitTests.Application;

public class PersonRecommendationsTests
{
    private readonly CatalogTestContext _context = new();
    private readonly IPersonRecommender _recommender = Substitute.For<IPersonRecommender>();

    public PersonRecommendationsTests() =>
        // Every title exists as written unless a test says otherwise.
        _context.Wikipedia.ResolveTitlesAsync(Arg.Any<string>(), Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>())
            .Returns(call => Result.Success<IReadOnlyDictionary<string, string>>(
                call.ArgAt<IReadOnlyCollection<string>>(1).ToDictionary(t => t, t => t)));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private PersonRecommendations Service =>
        new(_recommender, _context.Wikipedia, _context.Persons, _context.PersonCommands, NullLogger<PersonRecommendations>.Instance);

    private void RecommenderReturns(params (string Name, string Title)[] people) =>
        _recommender.RecommendAsync(Arg.Any<int>(), Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<PersonCandidate>>(people.Select(p => new PersonCandidate(p.Name, p.Title)).ToList()));

    [Theory]
    [InlineData(0)]
    [InlineData(51)]
    public async Task Recommend_RejectsCountsOutsideOneToFifty(int count)
    {
        var result = await Service.RecommendAsync(count, Ct);

        result.Error.ShouldBe(PersonRecommendationErrors.CountInvalid);
    }

    [Fact]
    public async Task Recommend_ReturnsCheckedArticles_WithoutPeopleAlreadyInTheCatalog()
    {
        _context.AddPerson("Marie Curie");
        _context.AddPerson("Pelé", true, "Edson Arantes do Nascimento");
        RecommenderReturns(
            ("Marie Curie", "Marie Curie"),
            ("Edson Arantes do Nascimento", "Pele"),
            ("Ada Lovelace", "Ada Lovelace"),
            ("Prince", "Prince (musician)"));

        var result = await Service.RecommendAsync(2, Ct);

        result.Value.ShouldBe([
            new PersonRecommendation("Ada Lovelace", "Ada_Lovelace", "https://en.wikipedia.org/wiki/Ada_Lovelace"),
            new PersonRecommendation("Prince", "Prince_(musician)", "https://en.wikipedia.org/wiki/Prince_%28musician%29"),
        ]);
        await _recommender.Received(1).RecommendAsync(
            Arg.Is<int>(n => n > 2),
            Arg.Is<IReadOnlyCollection<string>>(names => names.Contains("Marie Curie") && names.Contains("Edson Arantes do Nascimento")),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Recommend_DropsMissingArticles_AndArticlesAlreadyInTheCatalogUnderAnotherTitle()
    {
        _context.AddPerson("Gautama Buddha");
        _context.Persons.Items[0].Article.Title.ShouldBe("Gautama_Buddha");
        RecommenderReturns(("The Buddha", "Buddha"), ("Nobody", "Nobody_Real"), ("Ada Lovelace", "Ada Lovelace"));
        _context.Wikipedia.ResolveTitlesAsync(Arg.Any<string>(), Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyDictionary<string, string>>(new Dictionary<string, string>
            {
                ["Buddha"] = "Gautama_Buddha",
                ["Ada_Lovelace"] = "Ada_Lovelace",
            }));

        var result = await Service.RecommendAsync(5, Ct);

        result.Value.Select(r => r.Name).ShouldBe(["Ada Lovelace"]);
    }

    [Fact]
    public async Task Recommend_AsksAgainForTheMissingPeople_ExcludingThoseAlreadyProposed()
    {
        _recommender.RecommendAsync(Arg.Any<int>(), Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>())
            .Returns(
                Result.Success<IReadOnlyList<PersonCandidate>>([new("Ada Lovelace", "Ada Lovelace")]),
                Result.Success<IReadOnlyList<PersonCandidate>>([new("Ada Lovelace", "Ada Lovelace"), new("Alan Turing", "Alan Turing")]));

        var result = await Service.RecommendAsync(2, Ct);

        result.Value.Select(r => r.Name).ShouldBe(["Ada Lovelace", "Alan Turing"]);
        await _recommender.Received(1).RecommendAsync(
            Arg.Any<int>(), Arg.Is<IReadOnlyCollection<string>>(names => names.Contains("Ada Lovelace")), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Recommend_WhenTheModelFails_ReturnsItsError()
    {
        _recommender.RecommendAsync(Arg.Any<int>(), Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>())
            .Returns(Result.Failure<IReadOnlyList<PersonCandidate>>(PersonRecommenderErrors.Failed));

        var result = await Service.RecommendAsync(10, Ct);

        result.Error.ShouldBe(PersonRecommenderErrors.Failed);
    }

    [Fact]
    public async Task Import_AddsEachPersonWithAQueuedImport_AndReportsThoseThatFailed()
    {
        _context.AddPerson("Marie Curie");

        var result = await Service.ImportAsync(new ImportRecommendationsRequest([
            new PersonFromWikipediaInput("https://en.wikipedia.org/wiki/Ada_Lovelace", "Ada Lovelace"),
            new PersonFromWikipediaInput("https://en.wikipedia.org/wiki/Marie_Curie", "Marie Curie"),
            new PersonFromWikipediaInput("https://en.wikipedia.org/wiki/Prince_(musician)", "Prince"),
        ]), Ct);

        result.Value.Count.ShouldBe(3);
        result.Value[0].Person!.DisplayName.ShouldBe("Ada Lovelace");
        result.Value[1].Person.ShouldBeNull();
        result.Value[1].Error!.Code.ShouldBe(PersonErrors.AlreadyExists.Code);
        result.Value[2].Person!.WikipediaTitle.ShouldBe("Prince_(musician)");
        _context.Persons.Items.Count.ShouldBe(3);
        _context.ImportJobs.Items.Count.ShouldBe(2);
        _context.Dispatcher.Dispatched.Count.ShouldBe(2);
    }

    [Fact]
    public async Task Import_RejectsAnEmptyOrTooLongList()
    {
        (await Service.ImportAsync(new ImportRecommendationsRequest([]), Ct)).Error
            .ShouldBe(PersonRecommendationErrors.ImportEmpty);

        var tooMany = Enumerable.Range(0, 51)
            .Select(i => new PersonFromWikipediaInput($"https://en.wikipedia.org/wiki/P{i}"))
            .ToList();
        (await Service.ImportAsync(new ImportRecommendationsRequest(tooMany), Ct)).Error
            .ShouldBe(PersonRecommendationErrors.ImportTooMany);
    }
}
