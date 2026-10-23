using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace GuessWho.SharedKernel.Infrastructure;

/// <summary>
/// CSRF protection for the cookie-authenticated JSON API (double-submit pattern): the server hands out a
/// request token in the readable <see cref="TokenCookieName"/> cookie, and the SPA echoes it back in the
/// <see cref="HeaderName"/> header on every state-changing request (Angular's HttpClient does this natively).
/// </summary>
public static class ApiAntiforgery
{
    public const string TokenCookieName = "XSRF-TOKEN";
    public const string HeaderName = "X-XSRF-TOKEN";
    public const string ErrorCode = "antiforgery.invalid";

    private const string ApiPrefix = "/api";

    public static IServiceCollection AddApiAntiforgery(this IServiceCollection services) =>
        services.AddAntiforgery(options =>
        {
            options.HeaderName = HeaderName;
            options.Cookie.Name = "gw_af";
            options.Cookie.SameSite = SameSiteMode.Strict;
            options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        });

    /// <summary>
    /// Rejects state-changing API requests without a valid token. Place after authentication. Endpoints marked
    /// with <c>DisableAntiforgery()</c> are exempt: callers that are not the SPA (e.g. payment webhooks, which
    /// prove their origin with a signature instead) cannot hold a token.
    /// </summary>
    public static IApplicationBuilder UseApiAntiforgery(this IApplicationBuilder app) =>
        app.Use(async (context, next) =>
        {
            if (context.Request.Path.StartsWithSegments(ApiPrefix, StringComparison.OrdinalIgnoreCase)
                && !HttpMethods.IsGet(context.Request.Method)
                && !HttpMethods.IsHead(context.Request.Method)
                && !HttpMethods.IsOptions(context.Request.Method)
                && context.GetEndpoint()?.Metadata.GetMetadata<IAntiforgeryMetadata>() is not { RequiresValidation: false })
            {
                var antiforgery = context.RequestServices.GetRequiredService<IAntiforgery>();
                if (!await antiforgery.IsRequestValidAsync(context))
                {
                    await Results.Problem(
                            statusCode: StatusCodes.Status400BadRequest,
                            detail: "The request could not be verified. Reload the page and try again.",
                            extensions: new Dictionary<string, object?> { ["code"] = ErrorCode })
                        .ExecuteAsync(context);
                    return;
                }
            }

            await next(context);
        });

    /// <summary>
    /// Issues a fresh request token for the current <see cref="HttpContext.User"/>. Tokens are bound to the
    /// signed-in user, so call this again right after signing in or out.
    /// </summary>
    public static void IssueAntiforgeryToken(this HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var tokens = context.RequestServices.GetRequiredService<IAntiforgery>().GetAndStoreTokens(context);
        context.Response.Cookies.Append(TokenCookieName, tokens.RequestToken!, new CookieOptions
        {
            // Must be readable by the SPA, which copies it into the request header.
            HttpOnly = false,
            Secure = context.Request.IsHttps,
            SameSite = SameSiteMode.Strict,
            Path = "/",
            IsEssential = true,
        });
    }
}
