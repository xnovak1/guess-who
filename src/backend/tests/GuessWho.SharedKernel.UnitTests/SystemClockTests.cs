using GuessWho.SharedKernel;
using NSubstitute;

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

    [Theory]
    [InlineData("2026-10-01T09:30:00Z", 14.5)]
    [InlineData("2026-10-01T00:00:00Z", 24)]
    [InlineData("2026-10-01T23:59:00Z", 1.0 / 60)]
    public void UntilEndOfDay_IsTheTimeLeftUntilUtcMidnight(string now, double hours)
    {
        var clock = Substitute.For<IClock>();
        var utcNow = DateTimeOffset.Parse(now, System.Globalization.CultureInfo.InvariantCulture);
        clock.UtcNow.Returns(utcNow);
        clock.Today.Returns(DateOnly.FromDateTime(utcNow.UtcDateTime));

        clock.UntilEndOfDay().ShouldBe(TimeSpan.FromHours(hours), TimeSpan.FromSeconds(1));
    }
}
