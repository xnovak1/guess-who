namespace GuessWho.Game.Domain;

/// <summary>
/// Decides deterministically whether a question is a guess of one of the given names. Accepts the full
/// name, an alias or the surname alone, wrapped in phrases like "Is it ...?", ignoring case, diacritics,
/// punctuation, generational suffixes and a small typo in longer names.
/// </summary>
public static class NameGuessMatcher
{
    private const int MinSurnameLength = 3;

    public static bool IsGuessOf(string question, IEnumerable<string> names)
    {
        ArgumentNullException.ThrowIfNull(names);

        var guessTokens = NameText.CoreTokens(NameText.StripGuessPrefix(NameText.Normalize(question)));
        if (guessTokens.Length == 0)
        {
            return false;
        }

        var guess = string.Join(' ', guessTokens);
        foreach (var name in names)
        {
            var nameTokens = NameText.CoreTokens(NameText.Normalize(name));
            if (nameTokens.Length == 0)
            {
                continue;
            }

            if (IsCloseEnough(guess, string.Join(' ', nameTokens)))
            {
                return true;
            }

            // The surname alone ("Curie") identifies a person with a multi-word name.
            var surname = nameTokens[^1];
            if (nameTokens.Length > 1 && guessTokens.Length == 1
                && surname.Length >= MinSurnameLength && IsCloseEnough(guess, surname))
            {
                return true;
            }
        }

        return false;
    }

    // Exact match, or one edit for names of 6+ characters (two for 14+).
    private static bool IsCloseEnough(string guess, string name)
    {
        if (guess == name)
        {
            return true;
        }

        var allowedEdits = name.Length >= 14 ? 2 : name.Length >= 6 ? 1 : 0;
        return allowedEdits > 0
               && Math.Abs(guess.Length - name.Length) <= allowedEdits
               && NameText.Distance(guess, name) <= allowedEdits;
    }
}
