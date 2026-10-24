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

public static class ClockExtensions
{
    /// <summary>Time left until the next game day starts (UTC midnight).</summary>
    public static TimeSpan UntilEndOfDay(this IClock clock)
    {
        ArgumentNullException.ThrowIfNull(clock);

        var nextDay = new DateTimeOffset(clock.Today.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        return nextDay - clock.UtcNow;
    }
}
