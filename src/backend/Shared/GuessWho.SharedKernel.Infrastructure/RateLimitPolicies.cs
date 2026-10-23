namespace GuessWho.SharedKernel.Infrastructure;

/// <summary>Rate limiting policies defined by the host and applied by module endpoints.</summary>
public static class RateLimitPolicies
{
    /// <summary>Questions to the answer engine, which may call a paid LLM API.</summary>
    public const string GameQuestions = "game-questions";

    /// <summary>Sign-in and registration attempts, against password guessing.</summary>
    public const string Auth = "auth";

    /// <summary>Starting donations, each of which calls the payment provider's API.</summary>
    public const string Donations = "donations";
}
