using System.Security.Claims;
using GuessWho.SharedKernel.Infrastructure;
using Microsoft.AspNetCore.Http;

namespace GuessWho.SharedKernel.UnitTests;

public class PlayerIdentityTests
{
    private static string SetCookie(HttpContext context) => context.Response.Headers.SetCookie.ToString();

    [Fact]
    public void AnonymousVisitor_GetsANewRandomPlayerCookie()
    {
        var context = new DefaultHttpContext();

        var playerId = context.GetOrCreatePlayerId();

        playerId.ShouldNotBe(Guid.Empty);
        playerId.Version.ShouldBe(4); // random, not time-ordered: it must not be guessable
        var cookie = SetCookie(context);
        cookie.ShouldStartWith($"{PlayerIdentity.CookieName}={playerId:N}");
        cookie.ShouldContain("httponly", Case.Insensitive);
        cookie.ShouldContain("samesite=lax", Case.Insensitive);
        cookie.ShouldContain("path=/", Case.Insensitive);
        cookie.ShouldContain("max-age=", Case.Insensitive);
    }

    [Fact]
    public void SecureFlag_FollowsTheRequestScheme()
    {
        var https = new DefaultHttpContext();
        https.Request.Scheme = "https";
        https.GetOrCreatePlayerId();

        SetCookie(https).ShouldContain("secure", Case.Insensitive);
    }

    [Fact]
    public void ReturningVisitor_KeepsTheirPlayerId()
    {
        var id = Guid.NewGuid();
        var context = new DefaultHttpContext();
        context.Request.Headers.Cookie = $"{PlayerIdentity.CookieName}={id:N}";

        context.GetOrCreatePlayerId().ShouldBe(id);
        context.GetPlayerId().ShouldBe(id);
        SetCookie(context).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("not-a-guid")]
    [InlineData("00000000000000000000000000000000")]
    public void TamperedCookie_IsReplaced(string value)
    {
        var context = new DefaultHttpContext();
        context.Request.Headers.Cookie = $"{PlayerIdentity.CookieName}={value}";

        context.GetPlayerId().ShouldBeNull();
        var playerId = context.GetOrCreatePlayerId();

        playerId.ShouldNotBe(Guid.Empty);
        SetCookie(context).ShouldStartWith($"{PlayerIdentity.CookieName}={playerId:N}");
    }

    [Fact]
    public void SignedInUser_PlaysAsThemselves()
    {
        var userId = Guid.NewGuid();
        var context = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId.ToString())], "test")),
        };
        context.Request.Headers.Cookie = $"{PlayerIdentity.CookieName}={Guid.NewGuid():N}";

        context.GetOrCreatePlayerId().ShouldBe(userId);
        SetCookie(context).ShouldBeEmpty();
    }

    [Fact]
    public void GetPlayerId_NeverIssuesACookie()
    {
        var context = new DefaultHttpContext();

        context.GetPlayerId().ShouldBeNull();
        SetCookie(context).ShouldBeEmpty();
    }

    [Fact]
    public void RepeatedCallsInOneRequest_ReturnTheSameNewId()
    {
        var context = new DefaultHttpContext();

        context.GetOrCreatePlayerId().ShouldBe(context.GetOrCreatePlayerId());
    }

    [Fact]
    public void AnonymousPlayerId_IsReadEvenForASignedInUser()
    {
        var anonymous = Guid.NewGuid();
        var user = Guid.NewGuid();
        var context = new DefaultHttpContext();
        context.Request.Headers.Cookie = $"{PlayerIdentity.CookieName}={anonymous:N}";
        context.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, user.ToString())], "cookie"));

        context.GetPlayerId().ShouldBe(user);
        context.GetAnonymousPlayerId().ShouldBe(anonymous);
    }

    [Fact]
    public void ForgetAnonymousPlayer_ExpiresTheCookie()
    {
        var context = new DefaultHttpContext();
        context.GetOrCreatePlayerId();
        context.Response.Headers.Remove("Set-Cookie");

        context.ForgetAnonymousPlayer();

        context.GetAnonymousPlayerId().ShouldBeNull();
        SetCookie(context).ShouldStartWith($"{PlayerIdentity.CookieName}=;");
        SetCookie(context).ShouldContain("expires=Thu, 01 Jan 1970", Case.Insensitive);
    }
}
