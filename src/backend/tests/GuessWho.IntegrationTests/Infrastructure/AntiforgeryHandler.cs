using System.Net;
using GuessWho.SharedKernel.Infrastructure;

namespace GuessWho.IntegrationTests.Infrastructure;

/// <summary>
/// Behaves like the SPA: before a state-changing request it makes sure it holds an antiforgery token
/// (fetching one from <c>/api/auth/me</c> if needed) and echoes it in the <c>X-XSRF-TOKEN</c> header.
/// </summary>
internal sealed class AntiforgeryHandler(CookieContainer cookies, Uri baseAddress) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (request.Method != HttpMethod.Get
            && request.Method != HttpMethod.Head
            && !request.Headers.Contains(ApiAntiforgery.HeaderName))
        {
            var token = Token();
            if (token is null)
            {
                using var session = new HttpRequestMessage(HttpMethod.Get, new Uri(baseAddress, "/api/auth/me"));
                if (request.Headers.TryGetValues(TestAuthHandler.RoleHeader, out var role))
                {
                    session.Headers.Add(TestAuthHandler.RoleHeader, role);
                }

                (await base.SendAsync(session, cancellationToken)).Dispose();
                token = Token();
            }

            request.Headers.Add(ApiAntiforgery.HeaderName, token);
        }

        return await base.SendAsync(request, cancellationToken);
    }

    private string? Token() => cookies.GetCookies(baseAddress)[ApiAntiforgery.TokenCookieName]?.Value;
}
