namespace GuessWho.SharedKernel;

/// <summary>Application clock. The game day is the UTC calendar date.</summary>
public interface IClock
{
    DateTimeOffset UtcNow { get; }

    DateOnly Today { get; }
}

public sealed class SystemClock(TimeProvider timeProvider) : IClock
{
    public DateTimeOffset UtcNow => timeProvider.GetUtcNow();

    public DateOnly Today => DateOnly.FromDateTime(UtcNow.UtcDateTime);
}
