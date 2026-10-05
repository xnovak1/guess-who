using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using GuessWho.Catalog.Application.Persons;
using GuessWho.IntegrationTests.Infrastructure;
using GuessWho.SharedKernel.Infrastructure;
using Microsoft.AspNetCore.Mvc;

namespace GuessWho.IntegrationTests.Identity;

[Collection(ApiTestGroup.Name)]
public sealed class AuthApiTests(ApiFactory factory) : IAsyncLifetime
{
    private const string Me = "/api/auth/me";
    private const string Register = "/api/auth/register";
    private const string Login = "/api/auth/login";
    private const string Logout = "/api/auth/logout";
    private const string ChangePassword = "/api/auth/change-password";
    private const string Password = "correct horse battery";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        factory.AnswerEngine.RawOutput = """{"answer":"no"}""";

        // A playable person, so there is a game today to merge.
        using var admin = factory.CreateClient(Roles.Admin);
        (await admin.PostAsJsonAsync(
            "/api/catalog/admin/persons",
            new PersonInput("Auth Test Person", [], "en", $"Auth_Test_{Guid.NewGuid():N}"),
            Json,
            Ct)).EnsureSuccessStatusCode();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static string NewUsername() => "u_" + Guid.NewGuid().ToString("N")[..10];

    private static async Task<SessionDto> SessionAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<SessionDto>(Me, Json, Ct))!;

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, string url, object body) =>
        client.PostAsJsonAsync(url, body, Json, Ct);

    private static async Task<string?> ProblemCodeAsync(HttpResponseMessage response)
    {
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(Json, Ct);
        return problem?.Extensions.TryGetValue("code", out var code) == true ? code?.ToString() : null;
    }

    private static async Task<HttpClient> RegisteredAsync(ApiFactory factory, string username)
    {
        var client = factory.CreateClient();
        (await PostAsync(client, Register, new { username, password = Password })).StatusCode.ShouldBe(HttpStatusCode.OK);
        return client;
    }

    [Fact]
    public async Task AnonymousVisitor_HasNoUser_AndGetsAnAntiforgeryToken()
    {
        using var client = factory.CreateClientWithoutAntiforgery();

        var response = await client.GetAsync(new Uri(Me, UriKind.Relative), Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.Content.ReadFromJsonAsync<SessionDto>(Json, Ct))!.User.ShouldBeNull();
        response.Headers.GetValues("Set-Cookie")
            .ShouldContain(c => c.StartsWith(ApiAntiforgery.TokenCookieName + "=", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Register_SignsTheNewUserIn()
    {
        var username = NewUsername();
        using var client = factory.CreateClient();

        var response = await PostAsync(client, Register, new { username, password = Password });

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Headers.GetValues("Set-Cookie").ShouldContain(c => c.StartsWith("gw_auth=", StringComparison.Ordinal)
            && c.Contains("httponly", StringComparison.OrdinalIgnoreCase));
        var user = (await response.Content.ReadFromJsonAsync<SessionDto>(Json, Ct))!.User!;
        user.Username.ShouldBe(username);
        user.Roles.ShouldBe([Roles.User]);
        (await SessionAsync(client)).User.ShouldBe(user);
    }

    [Theory]
    [InlineData("ab", Password, "identity.username_invalid")]
    [InlineData("has space", Password, "identity.username_invalid")]
    [InlineData("valid_name", "short", "identity.password_invalid")]
    [InlineData(null, Password, "identity.username_invalid")]
    public async Task Register_RejectsInvalidCredentials(string? username, string password, string code)
    {
        using var client = factory.CreateClient();

        var response = await PostAsync(client, Register, new { username, password });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await ProblemCodeAsync(response)).ShouldBe(code);
    }

    [Fact]
    public async Task Register_RejectsATakenUsername_IgnoringCase()
    {
        var username = NewUsername();
        using var first = await RegisteredAsync(factory, username);
        using var second = factory.CreateClient();

        var response = await PostAsync(second, Register, new { username = username.ToUpperInvariant(), password = Password });

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await ProblemCodeAsync(response)).ShouldBe("identity.username_taken");
    }

    [Fact]
    public async Task LoginAndLogout()
    {
        var username = NewUsername();
        using (var registration = await RegisteredAsync(factory, username))
        {
            (await PostAsync(registration, Logout, new { })).StatusCode.ShouldBe(HttpStatusCode.NoContent);
            (await SessionAsync(registration)).User.ShouldBeNull();
        }

        using var client = factory.CreateClient();
        var wrong = await PostAsync(client, Login, new { username, password = "not the password" });
        wrong.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await ProblemCodeAsync(wrong)).ShouldBe("identity.invalid_credentials");

        var unknown = await PostAsync(client, Login, new { username = NewUsername(), password = Password });
        unknown.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        var ok = await PostAsync(client, Login, new { username, password = Password });
        ok.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await SessionAsync(client)).User!.Username.ShouldBe(username);
    }

    [Fact]
    public async Task Login_LocksTheAccountAfterRepeatedFailures()
    {
        var username = NewUsername();
        using (await RegisteredAsync(factory, username))
        {
        }

        using var client = factory.CreateClient();
        for (var i = 0; i < 5; i++)
        {
            await PostAsync(client, Login, new { username, password = "wrong password" });
        }

        var locked = await PostAsync(client, Login, new { username, password = Password });

        locked.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        (await ProblemCodeAsync(locked)).ShouldBe("identity.locked_out");
    }

    [Fact]
    public async Task ChangePassword_RequiresTheCurrentPassword_AndKeepsTheSession()
    {
        var username = NewUsername();
        using var client = await RegisteredAsync(factory, username);

        var wrong = await PostAsync(client, ChangePassword, new { currentPassword = "nope nope", newPassword = "brand new password" });
        wrong.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await ProblemCodeAsync(wrong)).ShouldBe("identity.current_password_wrong");

        var changed = await PostAsync(client, ChangePassword, new { currentPassword = Password, newPassword = "brand new password" });
        changed.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await SessionAsync(client)).User!.Username.ShouldBe(username);

        using var other = factory.CreateClient();
        (await PostAsync(other, Login, new { username, password = Password })).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await PostAsync(other, Login, new { username, password = "brand new password" })).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task ChangePassword_RequiresSignIn()
    {
        using var client = factory.CreateClient();

        var response = await PostAsync(client, ChangePassword, new { currentPassword = Password, newPassword = "brand new password" });

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task StateChangingRequests_WithoutAntiforgeryToken_AreRejected()
    {
        using var client = factory.CreateClientWithoutAntiforgery();
        await client.GetAsync(new Uri(Me, UriKind.Relative), Ct); // has the cookie, but does not echo it

        var register = await PostAsync(client, Register, new { username = NewUsername(), password = Password });
        var ask = await PostAsync(client, "/api/game/today/questions", new { text = "Is this person alive?" });

        register.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await ProblemCodeAsync(register)).ShouldBe(ApiAntiforgery.ErrorCode);
        ask.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task SigningUp_MovesTheAnonymousGameToTheAccount()
    {
        using var client = factory.CreateClient();
        (await PostAsync(client, "/api/game/today/questions", new { text = "Is this person alive?" }))
            .StatusCode.ShouldBe(HttpStatusCode.OK);

        var response = await PostAsync(client, Register, new { username = NewUsername(), password = Password });

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Headers.GetValues("Set-Cookie").ShouldContain(c =>
            c.StartsWith(PlayerIdentity.CookieName + "=;", StringComparison.Ordinal));
        var game = (await client.GetFromJsonAsync<GameDto>("/api/game/today", Json, Ct))!;
        game.Questions.Select(q => q.Text).ShouldBe(["Is this person alive?"]);
    }

    [Fact]
    public async Task LoggingIn_KeepsTheAccountsFurtherGame()
    {
        var username = NewUsername();
        using (var account = await RegisteredAsync(factory, username))
        {
            await PostAsync(account, "/api/game/today/questions", new { text = "First?" });
            await PostAsync(account, "/api/game/today/questions", new { text = "Second?" });
        }

        using var client = factory.CreateClient();
        await PostAsync(client, "/api/game/today/questions", new { text = "Anonymous?" });
        (await PostAsync(client, Login, new { username, password = Password })).StatusCode.ShouldBe(HttpStatusCode.OK);

        var game = (await client.GetFromJsonAsync<GameDto>("/api/game/today", Json, Ct))!;
        game.Questions.Select(q => q.Text).ShouldBe(["Second?", "First?"]);
    }

    [Fact]
    public async Task AdministratorSigningIn_LeavesTheAnonymousGameAlone()
    {
        using var client = factory.CreateClient();
        var question = $"Anonymous test {Guid.NewGuid():N}?";
        (await PostAsync(client, "/api/game/today/questions", new { text = question }))
            .StatusCode.ShouldBe(HttpStatusCode.OK);

        var login = await PostAsync(client, Login, new { username = ApiFactory.AdminUsername, password = ApiFactory.AdminPassword });

        login.StatusCode.ShouldBe(HttpStatusCode.OK);
        login.Headers.TryGetValues("Set-Cookie", out var cookies);
        (cookies ?? []).ShouldNotContain(c => c.StartsWith(PlayerIdentity.CookieName + "=", StringComparison.Ordinal));
        var adminGame = (await client.GetFromJsonAsync<GameDto>("/api/game/today", Json, Ct))!;
        adminGame.Questions.Select(q => q.Text).ShouldNotContain(question);

        (await PostAsync(client, Logout, new { })).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var anonymousGame = (await client.GetFromJsonAsync<GameDto>("/api/game/today", Json, Ct))!;
        anonymousGame.Questions.Select(q => q.Text).ShouldBe([question]);
    }

    [Fact]
    public async Task ConfiguredAdministrator_CanSignIn_AndUseAdminEndpoints()
    {
        using var admin = factory.CreateClient();
        using var player = await RegisteredAsync(factory, NewUsername());

        var login = await PostAsync(admin, Login, new { username = ApiFactory.AdminUsername, password = ApiFactory.AdminPassword });

        login.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await login.Content.ReadFromJsonAsync<SessionDto>(Json, Ct))!.User!.Roles.ShouldBe([Roles.Admin, Roles.User]);
        (await admin.GetAsync(new Uri("/api/catalog/admin/persons", UriKind.Relative), Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await player.GetAsync(new Uri("/api/catalog/admin/persons", UriKind.Relative), Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    private sealed record SessionDto(UserDto? User);

    private sealed record UserDto(Guid Id, string Username, List<string> Roles)
    {
        public bool Equals(UserDto? other) =>
            other is not null && Id == other.Id && Username == other.Username && Roles.SequenceEqual(other.Roles);

        public override int GetHashCode() => HashCode.Combine(Id, Username);
    }

    private sealed record GameDto(List<QuestionDto> Questions);

    private sealed record QuestionDto(string Text);
}
