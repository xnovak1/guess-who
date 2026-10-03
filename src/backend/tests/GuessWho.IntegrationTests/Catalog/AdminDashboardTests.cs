using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using GuessWho.Catalog.Application.Persons;
using GuessWho.Catalog.Contracts;
using GuessWho.IntegrationTests.Infrastructure;
using GuessWho.SharedKernel;
using GuessWho.SharedKernel.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace GuessWho.IntegrationTests.Catalog;

[Collection(ApiTestGroup.Name)]
public class AdminDashboardTests(ApiFactory factory)
{
    private const string Dashboard = "/api/catalog/admin/dashboard";
    private const string Overview = "/api/stats/admin/overview";
    private const string TodayPlayers = "/api/stats/admin/today/players";
    private const string Password = "correct horse battery";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    // Far-future days that no other test class schedules.
    private static int _nextDay;

    private readonly HttpClient _admin = factory.CreateClient(Roles.Admin);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static DateOnly UniqueFutureDate() => new DateOnly(2200, 1, 1).AddDays(Interlocked.Increment(ref _nextDay));

    private static string Iso(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string Token() => "dash" + Guid.NewGuid().ToString("N")[..8];

    private async Task<PersonDetails> CreatePersonAsync(string name, params string[] aliases)
    {
        var response = await _admin.PostAsJsonAsync(
            "/api/catalog/admin/persons", new PersonInput(name, aliases, "en", $"Dash_{Guid.NewGuid():N}"), Json, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        return (await response.Content.ReadFromJsonAsync<PersonChangeResult>(Json, Ct))!.Person;
    }

    private async Task ScheduleAsync(DateOnly date, Guid personId) =>
        (await _admin.PutAsJsonAsync($"/api/catalog/admin/puzzles/{Iso(date)}", new { personId }, Json, Ct))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);

    private async Task<PageDto<T>> GetPageAsync<T>(string url) =>
        (await _admin.GetFromJsonAsync<PageDto<T>>(url, Json, Ct))!;

    private static async Task<string?> ProblemCodeAsync(HttpResponseMessage response)
    {
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(Json, Ct);
        return problem?.Extensions.TryGetValue("code", out var code) == true ? code?.ToString() : null;
    }

    [Theory]
    [InlineData(null, HttpStatusCode.Unauthorized)]
    [InlineData(Roles.User, HttpStatusCode.Forbidden)]
    public async Task DashboardEndpoints_RequireAdminRole(string? role, HttpStatusCode expected)
    {
        using var client = factory.CreateClient(role);

        foreach (var url in new[] { $"{Dashboard}/today", $"{Dashboard}/persons", $"{Dashboard}/games", Overview, TodayPlayers })
        {
            (await client.GetAsync(new Uri(url, UriKind.Relative), Ct)).StatusCode.ShouldBe(expected, url);
        }
    }

    [Fact]
    public async Task Persons_ShowScheduleStatus_AndFilterByNameAliasAndStatus()
    {
        var token = Token();
        var planned = await CreatePersonAsync($"Planned {token}");
        await CreatePersonAsync("Someone Else", $"alias {token}");
        var date = UniqueFutureDate();
        await ScheduleAsync(date, planned.Id);

        var all = await GetPageAsync<PersonRowDto>($"{Dashboard}/persons?search={token}");
        all.Total.ShouldBe(2);

        var plannedOnly = await GetPageAsync<PersonRowDto>($"{Dashboard}/persons?search={token}&status=planned");
        var row = plannedOnly.Items.ShouldHaveSingleItem();
        row.Id.ShouldBe(planned.Id);
        row.Status.ShouldBe("Planned");
        row.NextPlanned.ShouldBe(date);
        row.LastPlayed.ShouldBeNull();
        row.IsPlayable.ShouldBeTrue();

        var unassigned = await GetPageAsync<PersonRowDto>($"{Dashboard}/persons?search={token}&status=NotAssigned");
        unassigned.Items.ShouldHaveSingleItem().DisplayName.ShouldBe("Someone Else");
    }

    [Fact]
    public async Task Persons_AreSortedAndPagedOnTheServer()
    {
        var token = Token();
        await CreatePersonAsync($"Abe {token}");
        await CreatePersonAsync($"Zed {token}");
        await CreatePersonAsync($"Max {token}");

        var first = await GetPageAsync<PersonRowDto>($"{Dashboard}/persons?search={token}&sort=name&desc=true&pageSize=2");
        first.Total.ShouldBe(3);
        first.Items.Select(p => p.DisplayName).ShouldBe([$"Zed {token}", $"Max {token}"]);

        var second = await GetPageAsync<PersonRowDto>($"{Dashboard}/persons?search={token}&sort=name&desc=true&pageSize=2&page=2");
        second.Items.ShouldHaveSingleItem().DisplayName.ShouldBe($"Abe {token}");
    }

    [Theory]
    [InlineData("persons?sort=name&playable=true")]
    [InlineData("persons?sort=status&desc=true&active=true")]
    [InlineData("persons?sort=lastPlayed")]
    [InlineData("persons?sort=nextPlanned&desc=true")]
    [InlineData("persons?sort=timesPlayed&search=50%25_off")]
    [InlineData("games?sort=person&includePast=true")]
    [InlineData("games?sort=solveRate&desc=true&from=2026-01-01&to=2300-01-01")]
    [InlineData("games?sort=averageQuestions")]
    public async Task EverySortAndFilter_IsSupported(string query) =>
        (await _admin.GetAsync(new Uri($"{Dashboard}/{query}", UriKind.Relative), Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);

    [Theory]
    [InlineData(Dashboard + "/persons?sort=password", "paging.invalid_sort")]
    [InlineData(Dashboard + "/persons?status=famous", "dashboard.invalid_status")]
    [InlineData(Dashboard + "/games?sort=secret", "paging.invalid_sort")]
    [InlineData(TodayPlayers + "?sort=id", "paging.invalid_sort")]
    public async Task InvalidListQueries_AreValidationProblems(string url, string code)
    {
        var response = await _admin.GetAsync(new Uri(url, UriKind.Relative), Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await ProblemCodeAsync(response)).ShouldBe(code);
    }

    [Fact]
    public async Task Games_StartWithToday_AndIncludeScheduledFutureDays()
    {
        var token = Token();
        var person = await CreatePersonAsync($"Future {token}");
        var date = UniqueFutureDate();
        await ScheduleAsync(date, person.Id);

        var firstPage = await GetPageAsync<GameRowDto>($"{Dashboard}/games");
        firstPage.Items[0].State.ShouldBe("Today");

        var found = await GetPageAsync<GameRowDto>($"{Dashboard}/games?search={token}");
        var row = found.Items.ShouldHaveSingleItem();
        row.Date.ShouldBe(date);
        row.State.ShouldBe("Upcoming");
        row.PersonId.ShouldBe(person.Id);
        row.Players.ShouldBe(0);
    }

    [Fact]
    public async Task TodayAndOverview_CountTodaysPlayers_AndNameRegisteredOnes()
    {
        await CreatePersonAsync($"Today {Token()}");
        var before = (await _admin.GetFromJsonAsync<TodayDto>($"{Dashboard}/today", Json, Ct))!;
        before.Person.ShouldNotBeNull();

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            scope.ServiceProvider.GetRequiredService<IClock>().Today.ShouldBe(before.Date);
            (await scope.ServiceProvider.GetRequiredService<ICatalogApi>().GetPuzzleAsync(before.Date, Ct))!
                .PersonId.ShouldBe(before.Person.Id);
        }

        var username = "d_" + Guid.NewGuid().ToString("N")[..10];
        using var player = factory.CreateClient();
        (await player.PostAsJsonAsync("/api/auth/register", new { username, password = Password }, Json, Ct))
            .StatusCode.ShouldBe(HttpStatusCode.OK);
        (await player.PostAsJsonAsync("/api/game/today/questions", new { text = "Is it a scientist?" }, Json, Ct))
            .StatusCode.ShouldBe(HttpStatusCode.OK);

        var after = (await _admin.GetFromJsonAsync<TodayDto>($"{Dashboard}/today", Json, Ct))!;
        after.Summary.Players.ShouldBe(before.Summary.Players + 1);

        var overview = (await _admin.GetFromJsonAsync<OverviewDto>(Overview, Json, Ct))!;
        overview.Users.Registered.ShouldBeGreaterThanOrEqualTo(1);
        overview.TodayActivity.Registered.ShouldBeGreaterThanOrEqualTo(1);
        var players = (await _admin.GetFromJsonAsync<PageDto<RegisteredPlayerDto>>(
            $"{TodayPlayers}?search={username}&solved=false&sort=questions", Json, Ct))!;
        players.Items.ShouldHaveSingleItem().ShouldBe(new RegisteredPlayerDto(username, false, 1));
        overview.RecentDays[^1].Date.ShouldBe(after.Date);
        overview.Catalog.Playable.ShouldBeGreaterThanOrEqualTo(1);
    }

    private sealed record PageDto<T>(List<T> Items, int Total, int Page, int PageSize);

    private sealed record PersonRowDto(
        Guid Id, string DisplayName, bool IsPlayable, string Status, DateOnly? LastPlayed, DateOnly? NextPlanned, int TimesPlayed);

    private sealed record GameRowDto(DateOnly Date, string State, Guid? PersonId, string? PersonName, int Players, int Solved);

    private sealed record SummaryDto(int Players, int Solved, double? AverageQuestions);

    private sealed record TodayDto(DateOnly Date, PersonDetails? Person, SummaryDto Summary);

    private sealed record UsersDto(int Registered, int NewThisWeek);

    private sealed record RegisteredPlayerDto(string Username, bool Solved, int Questions);

    private sealed record TodayActivityDto(int Players, int Registered, int Anonymous);

    private sealed record DayDto(DateOnly Date, int Players, int Solved);

    private sealed record CatalogDto(int People, int Playable, int ScheduledAhead);

    private sealed record OverviewDto(UsersDto Users, TodayActivityDto TodayActivity, CatalogDto Catalog, List<DayDto> RecentDays);
}
