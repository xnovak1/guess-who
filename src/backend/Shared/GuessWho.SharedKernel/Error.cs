namespace GuessWho.SharedKernel;

public enum ErrorType
{
    None,
    Validation,

    /// <summary>The caller is not signed in, or their credentials are wrong.</summary>
    Unauthorized,
    NotFound,
    Conflict,
    Forbidden,

    /// <summary>Too many attempts in a short time.</summary>
    TooManyRequests,

    /// <summary>A dependency or required data is temporarily missing; retrying later may succeed.</summary>
    Unavailable,
    Unexpected,
}

/// <summary>A domain or application failure with a stable machine-readable code.</summary>
public sealed record Error(string Code, string Description, ErrorType Type)
{
    public static readonly Error None = new(string.Empty, string.Empty, ErrorType.None);

    public static Error Validation(string code, string description) => new(code, description, ErrorType.Validation);

    public static Error Unauthorized(string code, string description) => new(code, description, ErrorType.Unauthorized);

    public static Error TooManyRequests(string code, string description) => new(code, description, ErrorType.TooManyRequests);

    public static Error NotFound(string code, string description) => new(code, description, ErrorType.NotFound);

    public static Error Conflict(string code, string description) => new(code, description, ErrorType.Conflict);

    public static Error Forbidden(string code, string description) => new(code, description, ErrorType.Forbidden);

    public static Error Unavailable(string code, string description) => new(code, description, ErrorType.Unavailable);

    public static Error Unexpected(string code, string description) => new(code, description, ErrorType.Unexpected);
}
