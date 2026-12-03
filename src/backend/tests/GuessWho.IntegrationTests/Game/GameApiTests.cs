using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using GuessWho.Catalog.Application.Persons;
using GuessWho.Catalog.Contracts;
using GuessWho.IntegrationTests.Infrastructure;
using GuessWho.SharedKernel;
using GuessWho.SharedKernel.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace GuessWho.IntegrationTests.Game;

[Collection(ApiTestGroup.Name)]
public sealed class GameApiTests(ApiFactory factory) : IAsyncLifetime
{
    private const string Today = "/api/game/today";
    private const string Questions = "/api/game/today/questions";
    private const string Image = "/api/game/today/image";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private PuzzleDto _puzzle = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        factory.AnswerEngine.RawOutput = """{"answer":"yes"}""";

        // Today's person is whoever the catalog resolves; make sure someone is playable first.
        using var admin = factory.CreateClient(Roles.Admin);
        (await admin.PostAsJsonAsync(
            "/api/catalog/admin/persons",
            new PersonInput("Game Test Person", ["Gamer Alias"], "en", $"Game_Test_{Guid.NewGuid():N}"),
            Json,
            Ct)).EnsureSuccessStatusCode();

        await using var scope = factory.Services.CreateAsyncScope();
        var today = scope.ServiceProvider.GetRequiredService<IClock>().Today;
        _puzzle = (await scope.ServiceProvider.GetRequiredService<ICatalogApi>().GetPuzzleAsync(today, Ct))!;
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static async Task<GameStateDto> StateAsync(HttpClient player) =>
        (await player.GetFromJsonAsync<GameStateDto>(Today, Json, Ct))!;

    private static async Task<HttpResponseMessage> AskAsync(HttpClient player, string text) =>
        await player.PostAsJsonAsync(Questions, new { text }, Json, Ct);

    private static async Task<AskResponseDto> AskOkAsync(HttpClient player, string text)
    {
        var response = await AskAsync(player, text);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<AskResponseDto>(Json, Ct))!;
    }

    private async Task<(string ContentType, byte[] Content)> StoredPhotoAsync(Guid personId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        await using var photo = await scope.ServiceProvider.GetRequiredService<ICatalogApi>().OpenPersonImageAsync(personId, Ct);
        photo.ShouldNotBeNull();
        using var buffer = new MemoryStream();
        await photo.Content.CopyToAsync(buffer, Ct);
        return (photo.ContentType, buffer.ToArray());
    }

    private static async Task<string?> ProblemCodeAsync(HttpResponseMessage response)
    {
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(Json, Ct);
        return problem?.Extensions.TryGetValue("code", out var code) == true ? code?.ToString() : null;
    }

    [Fact]
    public async Task FirstVisit_ShowsAFreshGame_AndIssuesAnAnonymousPlayerCookie()
    {
        using var player = factory.CreateClient();

        var response = await player.GetAsync(new Uri(Today, UriKind.Relative), Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Headers.CacheControl!.NoStore.ShouldBeTrue();
        response.Headers.GetValues("Set-Cookie").ShouldContain(c => c.StartsWith(PlayerIdentity.CookieName + "=", StringComparison.Ordinal));
        var state = (await response.Content.ReadFromJsonAsync<GameStateDto>(Json, Ct))!;
        state.Progress.ShouldBe("NotStarted");
        state.Questions.ShouldBeEmpty();
        state.QuestionsLeft.ShouldBe(100);
        state.Solution.ShouldBeNull();
    }

    [Fact]
    public async Task Questions_AreAnsweredFromTheKnowledgeAndRemembered()
    {
        using var player = factory.CreateClient();

        var asked = await AskOkAsync(player, "Was this person born in Europe?");

        asked.Question.Answer.ShouldBe("Yes");
        asked.Question.Number.ShouldBe(1);
        factory.AnswerEngine.LastRequest!.PersonName.ShouldBe(_puzzle.DisplayName);
        factory.AnswerEngine.LastRequest.KnowledgeText.ShouldNotBeNullOrWhiteSpace();

        factory.AnswerEngine.RawOutput = "no";
        await AskOkAsync(player, "Is this person alive?");

        var state = await StateAsync(player);
        state.Progress.ShouldBe("InProgress");
        state.Questions.Select(q => (q.Text, q.Answer)).ShouldBe(
            [("Is this person alive?", "No"), ("Was this person born in Europe?", "Yes")]);
    }

    [Fact]
    public async Task CorrectGuess_SolvesTheGame_RevealsThePhoto_AndEndsQuestions()
    {
        using var player = factory.CreateClient();
        await AskOkAsync(player, "Is this person famous?");
        (await player.GetAsync(new Uri(Image, UriKind.Relative), Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        var guess = await AskOkAsync(player, $"Is it {_puzzle.DisplayName}?");

        guess.Question.Answer.ShouldBe("Correct");
        guess.State.Progress.ShouldBe("Solved");
        guess.State.Solution.ShouldBe(new SolutionDto(_puzzle.DisplayName, Image));

        // Today's person is whoever the shared catalog resolved, possibly one another test gave a new photo,
        // so compare with the photo the catalog holds for that person rather than the stub's lead image.
        var (expectedType, expectedBytes) = await StoredPhotoAsync(_puzzle.PersonId);
        var image = await player.GetAsync(new Uri(Image, UriKind.Relative), Ct);
        image.StatusCode.ShouldBe(HttpStatusCode.OK);
        image.Content.Headers.ContentType!.MediaType.ShouldBe(expectedType);
        (await image.Content.ReadAsByteArrayAsync(Ct)).ShouldBe(expectedBytes);

        var afterwards = await AskAsync(player, "Is this person tall?");
        afterwards.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await ProblemCodeAsync(afterwards)).ShouldBe("game.already_solved");
    }

    [Fact]
    public async Task Image_IsNeverServedToPlayersWhoHaveNotSolvedTheGame()
    {
        using var stranger = factory.CreateClient();

        var response = await stranger.GetAsync(new Uri(Image, UriKind.Relative), Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await ProblemCodeAsync(response)).ShouldBe("game.not_solved");
    }

    [Theory]
    [InlineData("Yes, the person won a Nobel Prize.")]
    [InlineData(null)]
    public async Task UnusableEngineOutput_IsAnsweredWithDontKnow(string? raw)
    {
        using var player = factory.CreateClient();
        factory.AnswerEngine.RawOutput = raw;

        (await AskOkAsync(player, "Did this person win a prize?")).Question.Answer.ShouldBe("DontKnow");
    }

    [Fact]
    public async Task EmptyQuestion_IsRejected()
    {
        using var player = factory.CreateClient();

        var response = await AskAsync(player, "   ");

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await ProblemCodeAsync(response)).ShouldBe("game.question_empty");
    }

    [Fact]
    public async Task PlayersOnlySeeTheirOwnGame()
    {
        using var first = factory.CreateClient();
        using var second = factory.CreateClient();

        await AskOkAsync(first, "Is this person an artist?");

        (await StateAsync(second)).Progress.ShouldBe("NotStarted");
    }

    [Fact]
    public async Task Questions_AreRateLimitedPerClient()
    {
        await using var strict = factory.WithWebHostBuilder(builder =>
            builder.UseSetting("RateLimiting:QuestionsPerMinute", "2"));
        using var player = ApiFactory.CreateClientFor(strict);

        (await AskAsync(player, "Question one?")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await AskAsync(player, "Question two?")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await AskAsync(player, "Question three?")).StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
    }

    private sealed record GameStateDto(
        DateOnly Date, string Progress, List<QuestionDto> Questions, int QuestionsLeft, SolutionDto? Solution);

    private sealed record QuestionDto(int Number, string Text, string Answer, DateTimeOffset AskedAt);

    private sealed record SolutionDto(string Name, string ImageUrl);

    private sealed record AskResponseDto(QuestionDto Question, GameStateDto State);
}
