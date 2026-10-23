using System.Security.Claims;
using GuessWho.Billing.Contracts;
using GuessWho.Game.Contracts;
using GuessWho.Identity.Application;
using GuessWho.Identity.Infrastructure.Persistence;
using GuessWho.SharedKernel;
using GuessWho.SharedKernel.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Routing;

namespace GuessWho.Identity.Infrastructure.Endpoints;

/// <summary>
/// Username + password accounts with a cookie session. Signing in (or up) moves the games the visitor
/// played anonymously to their account, except for administrators (see <see cref="CompleteSignInAsync"/>).
/// </summary>
internal static class AuthEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        var auth = endpoints.MapGroup("/api/auth")
            .WithTags("Auth")
            .AddEndpointFilter(async (context, next) =>
            {
                // Exactly what the antiforgery token writer sets, so it does not warn about overriding it.
                context.HttpContext.Response.Headers.CacheControl = "no-cache, no-store";
                return await next(context);
            });

        auth.MapGet("/me", GetSession);
        auth.MapPost("/register", Register).RequireRateLimiting(RateLimitPolicies.Auth);
        auth.MapPost("/login", Login).RequireRateLimiting(RateLimitPolicies.Auth);
        auth.MapPost("/logout", Logout);
        auth.MapPost("/change-password", ChangePassword).RequireAuthorization();
    }

    /// <summary>The signed-in user, if any. Also hands out the antiforgery token the SPA needs.</summary>
    private static async Task<Ok<SessionResponse>> GetSession(
        HttpContext http, ISupporterDirectory supporters, CancellationToken cancellationToken)
    {
        http.IssueAntiforgeryToken();
        return TypedResults.Ok(await SessionResponse.ForAsync(http.User, supporters, cancellationToken));
    }

    private static async Task<Results<Ok<SessionResponse>, ProblemHttpResult>> Register(
        CredentialsRequest request,
        HttpContext http,
        UserManager<User> users,
        SignInManager<User> signIn,
        IGameApi game,
        ISupporterDirectory supporters,
        TimeProvider time,
        CancellationToken cancellationToken)
    {
        if (http.User.Identity?.IsAuthenticated == true)
        {
            return IdentityErrors.AlreadySignedIn.ToProblem();
        }

        var username = CredentialRules.ValidateUsername(request.Username);
        if (username.IsFailure)
        {
            return username.Error.ToProblem();
        }

        var password = CredentialRules.ValidatePassword(request.Password);
        if (password.IsFailure)
        {
            return password.Error.ToProblem();
        }

        var user = new User { Id = Guid.CreateVersion7(), UserName = username.Value, CreatedAt = time.GetUtcNow() };
        var created = await users.CreateAsync(user, password.Value);
        if (!created.Succeeded)
        {
            return ToError(created).ToProblem();
        }

        var role = await users.AddToRoleAsync(user, Roles.User);
        if (!role.Succeeded)
        {
            return ToError(role).ToProblem();
        }

        return TypedResults.Ok(await CompleteSignInAsync(http, user, signIn, game, supporters, cancellationToken));
    }

    private static async Task<Results<Ok<SessionResponse>, ProblemHttpResult>> Login(
        CredentialsRequest request,
        HttpContext http,
        UserManager<User> users,
        SignInManager<User> signIn,
        IGameApi game,
        ISupporterDirectory supporters,
        CancellationToken cancellationToken)
    {
        var username = CredentialRules.ValidateUsername(request.Username);
        var user = username.IsSuccess ? await users.FindByNameAsync(username.Value) : null;
        if (user is null || string.IsNullOrEmpty(request.Password))
        {
            return IdentityErrors.InvalidCredentials.ToProblem();
        }

        var check = await signIn.CheckPasswordSignInAsync(user, request.Password, lockoutOnFailure: true);
        if (check.IsLockedOut)
        {
            return IdentityErrors.LockedOut.ToProblem();
        }

        if (!check.Succeeded)
        {
            return IdentityErrors.InvalidCredentials.ToProblem();
        }

        return TypedResults.Ok(await CompleteSignInAsync(http, user, signIn, game, supporters, cancellationToken));
    }

    private static async Task<NoContent> Logout(HttpContext http, SignInManager<User> signIn)
    {
        await signIn.SignOutAsync();
        http.User = new ClaimsPrincipal(new ClaimsIdentity());
        http.IssueAntiforgeryToken();
        return TypedResults.NoContent();
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> ChangePassword(
        ChangePasswordRequest request,
        HttpContext http,
        UserManager<User> users,
        SignInManager<User> signIn)
    {
        var user = await users.GetUserAsync(http.User);
        if (user is null)
        {
            return IdentityErrors.InvalidCredentials.ToProblem();
        }

        var password = CredentialRules.ValidatePassword(request.NewPassword);
        if (password.IsFailure)
        {
            return password.Error.ToProblem();
        }

        var changed = await users.ChangePasswordAsync(user, request.CurrentPassword ?? string.Empty, password.Value);
        if (!changed.Succeeded)
        {
            return ToError(changed).ToProblem();
        }

        // The security stamp changed; renew this session's cookie so only other sessions are signed out.
        await signIn.RefreshSignInAsync(user);
        return TypedResults.NoContent();
    }

    private static async Task<SessionResponse> CompleteSignInAsync(
        HttpContext http,
        User user,
        SignInManager<User> signIn,
        IGameApi game,
        ISupporterDirectory supporters,
        CancellationToken cancellationToken)
    {
        await signIn.SignInAsync(user, isPersistent: true);
        http.User = await signIn.CreateUserPrincipalAsync(user);

        // Administrators often play anonymously to try out a puzzle. Those games stay anonymous (and the
        // cookie stays, so signing out returns to them) instead of counting as the administrator's own.
        if (!http.User.IsInRole(Roles.Admin) && http.GetAnonymousPlayerId() is { } anonymousPlayerId)
        {
            await game.MergePlayerAsync(anonymousPlayerId, user.Id, cancellationToken);
            http.ForgetAnonymousPlayer();
        }

        // Antiforgery tokens are bound to the user, so the anonymous one no longer validates.
        http.IssueAntiforgeryToken();
        return await SessionResponse.ForAsync(http.User, supporters, cancellationToken);
    }

    private static Error ToError(IdentityResult result)
    {
        var codes = result.Errors.Select(e => e.Code).ToHashSet(StringComparer.Ordinal);
        if (codes.Contains(nameof(IdentityErrorDescriber.DuplicateUserName)))
        {
            return IdentityErrors.UsernameTaken;
        }

        if (codes.Contains(nameof(IdentityErrorDescriber.InvalidUserName)))
        {
            return IdentityErrors.UsernameInvalid;
        }

        if (codes.Contains(nameof(IdentityErrorDescriber.PasswordMismatch)))
        {
            return IdentityErrors.CurrentPasswordWrong;
        }

        return IdentityErrors.Rejected(string.Join(" ", result.Errors.Select(e => e.Description)));
    }

    internal sealed record CredentialsRequest(string? Username, string? Password);

    internal sealed record ChangePasswordRequest(string? CurrentPassword, string? NewPassword);

    /// <param name="User">The signed-in user; <c>null</c> for anonymous visitors.</param>
    internal sealed record SessionResponse(UserResponse? User)
    {
        public static async Task<SessionResponse> ForAsync(
            ClaimsPrincipal principal, ISupporterDirectory supporters, CancellationToken cancellationToken)
        {
            if (principal.Identity?.IsAuthenticated != true
                || !Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var id))
            {
                return new SessionResponse(User: null);
            }

            return new SessionResponse(new UserResponse(
                id,
                principal.Identity.Name ?? string.Empty,
                principal.FindAll(ClaimTypes.Role).Select(c => c.Value).Order(StringComparer.Ordinal).ToList(),
                await supporters.IsSupporterAsync(id, cancellationToken)));
        }
    }

    /// <param name="IsSupporter">Whether the user has donated (shown as a supporter badge).</param>
    internal sealed record UserResponse(Guid Id, string Username, IReadOnlyList<string> Roles, bool IsSupporter);
}
