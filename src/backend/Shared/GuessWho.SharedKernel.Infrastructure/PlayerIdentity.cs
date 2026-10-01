using System.Security.Claims;
using Microsoft.AspNetCore.Http;

namespace GuessWho.SharedKernel.Infrastructure;

/// <summary>
/// Who is playing: a signed-in user plays as their user id; anyone else gets a random anonymous id kept
/// in an HttpOnly cookie. Anonymous ids are random (v4) GUIDs, so one player cannot guess another's id.
/// </summary>
public static class PlayerIdentity
{
    public const string CookieName = "gw_pid";

    private static readonly TimeSpan CookieLifetime = TimeSpan.FromDays(365);
    private static readonly object NewPlayerIdKey = new();

    /// <summary>The player of the request, or <c>null</c> for a first-time anonymous visitor.</summary>
    public static Guid? GetPlayerId(this HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (UserId(context.User) is { } userId)
        {
            return userId;
        }

        return context.GetAnonymousPlayerId();
    }

    /// <summary>The anonymous player id of the request (ignoring any signed-in user), if there is one.</summary>
    public static Guid? GetAnonymousPlayerId(this HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.Items.TryGetValue(NewPlayerIdKey, out var issued))
        {
            return (Guid)issued!;
        }

        return Guid.TryParseExact(context.Request.Cookies[CookieName], "N", out var anonymousId)
               && anonymousId != Guid.Empty
            ? anonymousId
            : null;
    }

    /// <summary>Drops the anonymous player cookie, once its games have moved to a signed-in user.</summary>
    public static void ForgetAnonymousPlayer(this HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        context.Items.Remove(NewPlayerIdKey);
        context.Response.Cookies.Delete(CookieName, new CookieOptions { Path = "/" });
    }

    /// <summary>The player of the request; issues an anonymous player cookie when there is none yet.</summary>
    public static Guid GetOrCreatePlayerId(this HttpContext context)
    {
        if (context.GetPlayerId() is { } playerId)
        {
            return playerId;
        }

        var newId = Guid.NewGuid();
        context.Items[NewPlayerIdKey] = newId;
        context.Response.Cookies.Append(CookieName, newId.ToString("N"), new CookieOptions
        {
            HttpOnly = true,
            Secure = context.Request.IsHttps,
            SameSite = SameSiteMode.Lax,
            Path = "/",
            MaxAge = CookieLifetime,
            IsEssential = true,
        });
        return newId;
    }

    private static Guid? UserId(ClaimsPrincipal? user) =>
        user?.Identity?.IsAuthenticated == true
        && Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var id)
            ? id
            : null;
}
