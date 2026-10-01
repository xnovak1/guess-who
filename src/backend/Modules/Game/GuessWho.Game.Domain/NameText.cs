using System.Globalization;
using System.Text;

namespace GuessWho.Game.Domain;

/// <summary>Text normalization shared by the name matching and answer verification rules.</summary>
internal static class NameText
{
    // Words that wrap a guess ("is it ...", "my guess is ..."), in normalized form; longest first.
    private static readonly string[] GuessPrefixes =
    [
        "i think you are thinking of", "are you thinking of", "i think it is", "i think it s", "i think you are",
        "is the person you are thinking of", "is your person", "is the person", "is the answer", "the answer is",
        "my guess is", "could it be", "i guess", "is it", "it is", "it s", "are you", "you are", "is this",
        "is that", "was it", "is he", "is she",
    ];

    // Generational suffixes and regnal numbers do not need to be typed to guess a person.
    private static readonly HashSet<string> SuffixTokens =
    [
        "jr", "sr", "junior", "senior", "ii", "iii", "iv", "v", "vi", "vii", "viii", "ix", "x",
    ];

    private static readonly Dictionary<char, string> Transliterations = new()
    {
        ['ł'] = "l", ['ø'] = "o", ['đ'] = "d", ['ð'] = "d", ['þ'] = "th", ['ß'] = "ss", ['æ'] = "ae", ['œ'] = "oe",
        ['ı'] = "i",
    };

    /// <summary>Lower case, no diacritics, letters and digits separated by single spaces.</summary>
    public static string Normalize(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var decomposed = text.ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        var pendingSpace = false;
        foreach (var character in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            if (char.IsLetterOrDigit(character))
            {
                if (pendingSpace && builder.Length > 0)
                {
                    builder.Append(' ');
                }

                pendingSpace = false;
                builder.Append(Transliterations.TryGetValue(character, out var replacement) ? replacement : character);
            }
            else
            {
                pendingSpace = true;
            }
        }

        return builder.ToString();
    }

    /// <summary>Removes one leading guess phrase such as "is it" from normalized text.</summary>
    public static string StripGuessPrefix(string normalized)
    {
        foreach (var prefix in GuessPrefixes)
        {
            if (normalized.StartsWith(prefix + " ", StringComparison.Ordinal))
            {
                return normalized[(prefix.Length + 1)..];
            }
        }

        return normalized;
    }

    /// <summary>Drops trailing suffix tokens ("jr", "ii") unless that would leave nothing.</summary>
    public static string[] CoreTokens(string normalized)
    {
        var tokens = normalized.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var end = tokens.Length;
        while (end > 1 && SuffixTokens.Contains(tokens[end - 1]))
        {
            end--;
        }

        return tokens[..end];
    }

    /// <summary>Optimal string alignment distance: edits, counting an adjacent transposition as one.</summary>
    public static int Distance(string a, string b)
    {
        var d = new int[a.Length + 1, b.Length + 1];
        for (var i = 0; i <= a.Length; i++)
        {
            d[i, 0] = i;
        }

        for (var j = 0; j <= b.Length; j++)
        {
            d[0, j] = j;
        }

        for (var i = 1; i <= a.Length; i++)
        {
            for (var j = 1; j <= b.Length; j++)
            {
                var cost = a[i - 1] == b[j - 1] ? 0 : 1;
                d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + cost);
                if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1])
                {
                    d[i, j] = Math.Min(d[i, j], d[i - 2, j - 2] + 1);
                }
            }
        }

        return d[a.Length, b.Length];
    }
}
