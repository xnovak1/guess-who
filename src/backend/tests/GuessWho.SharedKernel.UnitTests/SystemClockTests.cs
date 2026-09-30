using GuessWho.SharedKernel;

namespace GuessWho.SharedKernel.UnitTests;

public class SystemClockTests
{
    [Fact]
    public void Today_IsUtcDateOfUtcNow()
    {
        var clock = new SystemClock(TimeProvider.System);

        var before = DateOnly.FromDateTime(DateTime.UtcNow);
        var today = clock.Today;
        var after = DateOnly.FromDateTime(DateTime.UtcNow);

        today.ShouldBeInRange(before, after);
        clock.UtcNow.Offset.ShouldBe(TimeSpan.Zero);
    }
}
