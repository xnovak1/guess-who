using System.Globalization;
using System.Text;

namespace GuessWho.Game.Domain;

/// <summary>Text normalization for the answer verification rules.</summary>
internal static class NameText
{
    // Generational suffixes and regnal numbers ("jr", "ii") do not identify a person on their own.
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
}
