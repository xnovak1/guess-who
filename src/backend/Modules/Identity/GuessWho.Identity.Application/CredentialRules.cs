using System.Buffers;
using GuessWho.SharedKernel;

namespace GuessWho.Identity.Application;

/// <summary>What makes a valid username and password, checked before anything touches the user store.</summary>
public static class CredentialRules
{
    public const int UsernameMinLength = 3;
    public const int UsernameMaxLength = 20;
    public const int PasswordMinLength = 8;
    public const int PasswordMaxLength = 128;

    /// <summary>Characters allowed in usernames (also given to ASP.NET Identity).</summary>
    public const string UsernameCharacters = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789._-";

    private static readonly SearchValues<char> UsernameCharacterSet = SearchValues.Create(UsernameCharacters);

    /// <summary>The trimmed username, if it is valid.</summary>
    public static Result<string> ValidateUsername(string? username)
    {
        var trimmed = username?.Trim() ?? string.Empty;
        return trimmed.Length is >= UsernameMinLength and <= UsernameMaxLength
               && !trimmed.AsSpan().ContainsAnyExcept(UsernameCharacterSet)
            ? trimmed
            : IdentityErrors.UsernameInvalid;
    }

    /// <summary>Passwords are used as typed (never trimmed); only the length is constrained.</summary>
    public static Result<string> ValidatePassword(string? password) =>
        password is { Length: >= PasswordMinLength and <= PasswordMaxLength }
            ? password
            : IdentityErrors.PasswordInvalid;
}
