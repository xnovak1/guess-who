namespace GuessWho.SharedKernel.Infrastructure;

/// <summary>Rate limiting policies defined by the host and applied by module endpoints.</summary>
public static class RateLimitPolicies
{
    /// <summary>Questions to the answer engine, which may call a paid LLM API.</summary>
    public const string GameQuestions = "game-questions";

    /// <summary>Sign-in and registration attempts, against password guessing.</summary>
    public const string Auth = "auth";

    /// <summary>Password changes, which check the current password and so allow guessing it.</summary>
    public const string ChangePassword = "change-password";
}
