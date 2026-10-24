using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using GuessWho.Game.Application;
using GuessWho.SharedKernel;
using Microsoft.Extensions.Caching.Hybrid;

namespace GuessWho.Game.Infrastructure.AnswerEngines;

/// <summary>
/// Shares answers between players. Everyone asks about the same person on the same day and many ask the same
/// questions (the starter questions above all), so each distinct question costs one engine call a day, and
/// players asking a question at the same moment wait for the same call. The key covers everything an answer
/// depends on (the day, the person's name, the knowledge text and the question), so a new summary or a new day
/// never gets an old answer and nothing has to be invalidated. Failed calls are not kept, the next ask retries.
/// </summary>
internal sealed partial class CachingAnswerEngine(IAnswerEngine engine, HybridCache cache, IClock clock) : IAnswerEngine
{
    /// <summary>Questions asked just before midnight are still answered for the old day.</summary>
    private static readonly TimeSpan Grace = TimeSpan.FromMinutes(5);

    public async Task<EngineAnswer> AnswerAsync(AnswerRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var key = Key(request, clock.Today);
        var options = new HybridCacheEntryOptions { Expiration = clock.UntilEndOfDay() + Grace };
        var answer = await cache.GetOrCreateAsync(
            key,
            (engine, request),
            static async (state, token) => await state.engine.AnswerAsync(state.request, token),
            options,
            cancellationToken: cancellationToken);

        if (answer.RawOutput is null)
        {
            // Players asking during the call share its failure; anyone asking afterwards gets a new call.
            await cache.RemoveAsync(key, cancellationToken);
        }

        return answer;
    }

    /// <summary>A hash, since the knowledge text is several kilobytes; the parts never contain a NUL.</summary>
    internal static string Key(AnswerRequest request, DateOnly today)
    {
        var parts = string.Join(
            '\0',
            today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            request.PersonName,
            request.KnowledgeText,
            NormalizeQuestion(request.Question));
        return $"game:answer:{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(parts)))}";
    }

    /// <summary>
    /// Questions that differ only in letter case, spacing or closing punctuation ask the same thing.
    /// </summary>
    internal static string NormalizeQuestion(string question) =>
        Whitespace().Replace(question, " ").Trim().TrimEnd('?', '!', '.', ' ').ToUpperInvariant();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}
