using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using GuessWho.Catalog.Application.Persons;
using GuessWho.Catalog.Contracts;
using GuessWho.IntegrationTests.Infrastructure;
using GuessWho.SharedKernel;
using GuessWho.SharedKernel.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace GuessWho.IntegrationTests.Statistics;

[Collection(ApiTestGroup.Name)]
public sealed class StatisticsApiTests(ApiFactory factory) : IAsyncLifetime
{
    private const string Password = "correct horse battery";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private string _personName = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        factory.AnswerEngine.RawOutput = """{"answer":"no"}""";

        using var admin = factory.CreateClient(Roles.Admin);
        (await admin.PostAsJsonAsync(
            "/api/catalog/admin/persons",
            new PersonInput("Stats Test Person", [], "en", $"Stats_Test_{Guid.NewGuid():N}"),
            Json,
            Ct)).EnsureSuccessStatusCode();

        await using var scope = factory.Services.CreateAsyncScope();
        var today = scope.ServiceProvider.GetRequiredService<IClock>().Today;
        _personName = (await scope.ServiceProvider.GetRequiredService<ICatalogApi>().GetPuzzleAsync(today, Ct))!.DisplayName;
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static string NewUsername() => "s_" + Guid.NewGuid().ToString("N")[..10];

    private async Task<HttpClient> RegisteredAsync(string username)
    {
        var client = factory.CreateClient();
        (await client.PostAsJsonAsync("/api/auth/register", new { username, password = Password }, Json, Ct))
            .StatusCode.ShouldBe(HttpStatusCode.OK);
        return client;
    }

    private static async Task AskAsync(HttpClient client, string text) =>
        (await client.PostAsJsonAsync("/api/game/today/questions", new { text }, Json, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);

    private async Task PlayAsync(HttpClient client, int wrongQuestions, bool solve)
    {
        for (var i = 0; i < wrongQuestions; i++)
        {
            await AskAsync(client, $"Question number {i}?");
        }

        if (solve)
        {
            await AskAsync(client, $"Is it {_personName}?");
        }
    }

    private static async Task<StatsDto> StatsAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<StatsDto>("/api/stats/me", Json, Ct))!;

    private static async Task<ComparisonDto> CompareAsync(HttpClient client, string period = "today") =>
        (await client.GetFromJsonAsync<ComparisonDto>($"/api/stats/compare?period={period}", Json, Ct))!;

    [Theory]
    [InlineData("/api/stats/me")]
    [InlineData("/api/stats/compare")]
    public async Task Statistics_RequireSignIn(string url)
    {
        using var anonymous = factory.CreateClient();

        (await anonymous.GetAsync(new Uri(url, UriKind.Relative), Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task NewAccount_HasEmptyStats()
    {
        using var client = await RegisteredAsync(NewUsername());

        var stats = await StatsAsync(client);

        stats.Played.ShouldBe(0);
        stats.AverageQuestions.ShouldBeNull();
        stats.RecentDays.Count.ShouldBe(14);
        stats.Distribution.Select(b => b.Label).ShouldBe(["1–5", "6–10", "11–20", "21+"]);
    }

    [Fact]
    public async Task PlayingToday_ShowsInTheStats()
    {
        using var client = await RegisteredAsync(NewUsername());

        await PlayAsync(client, wrongQuestions: 2, solve: true);
        var stats = await StatsAsync(client);

        stats.Played.ShouldBe(1);
        stats.Solved.ShouldBe(1);
        stats.WinRate.ShouldBe(100);
        stats.CurrentStreak.ShouldBe(1);
        stats.AverageQuestions.ShouldBe(3);
        stats.Distribution[0].Count.ShouldBe(1);
        stats.RecentDays[^1].Outcome.ShouldBe("Solved");
    }

    [Fact]
    public async Task UnsolvedDay_CountsAsPlayed()
    {
        using var client = await RegisteredAsync(NewUsername());

        await PlayAsync(client, wrongQuestions: 1, solve: false);
        var stats = await StatsAsync(client);

        stats.Played.ShouldBe(1);
        stats.Solved.ShouldBe(0);
        stats.RecentDays[^1].Outcome.ShouldBe("Unsolved");
    }

    [Fact]
    public async Task AnonymousGame_CountsAfterSigningUp()
    {
        using var client = factory.CreateClient();
        await PlayAsync(client, wrongQuestions: 4, solve: true);

        (await client.PostAsJsonAsync("/api/auth/register", new { username = NewUsername(), password = Password }, Json, Ct))
            .StatusCode.ShouldBe(HttpStatusCode.OK);
        var stats = await StatsAsync(client);

        stats.Solved.ShouldBe(1);
        stats.AverageQuestions.ShouldBe(5);
    }

    [Fact]
    public async Task Compare_RanksPlayersByQuestions()
    {
        var fastName = NewUsername();
        var slowName = NewUsername();
        using var fast = await RegisteredAsync(fastName);
        using var slow = await RegisteredAsync(slowName);
        await PlayAsync(fast, wrongQuestions: 0, solve: true);
        await PlayAsync(slow, wrongQuestions: 30, solve: true);

        var fastView = await CompareAsync(fast);
        var slowView = await CompareAsync(slow, "all");

        fastView.Period.ShouldBe("Today");
        fastView.FasterThan.ShouldNotBeNull();
        fastView.You!.Username.ShouldBe(fastName);
        fastView.You.Score.ShouldBe(1);
        fastView.Leaderboard.ShouldContain(e => e.Username == fastName && e.IsYou);
        slowView.Period.ShouldBe("All");
        slowView.You!.Rank.ShouldBeGreaterThan(fastView.You.Rank);
        slowView.FasterThan!.Value.ShouldBeLessThan(fastView.FasterThan!.Value);
    }

    [Fact]
    public async Task Compare_RejectsUnknownPeriods()
    {
        using var client = await RegisteredAsync(NewUsername());

        var response = await client.GetAsync(new Uri("/api/stats/compare?period=decade", UriKind.Relative), Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    private sealed record StatsDto(
        int Played,
        int Solved,
        int WinRate,
        int CurrentStreak,
        int MaxStreak,
        double? AverageQuestions,
        List<BucketDto> Distribution,
        List<DayDto> RecentDays);

    private sealed record BucketDto(string Label, int Count);

    private sealed record DayDto(DateOnly Date, string Outcome);

    private sealed record ComparisonDto(string Period, int? FasterThan, int PlayerCount, List<EntryDto> Leaderboard, EntryDto? You);

    private sealed record EntryDto(int Rank, string Username, double Score, int SolvedDays, bool IsYou, bool IsSupporter);
}
