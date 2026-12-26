namespace Kiwi.Core.Tests;

public class SessionClockTests
{
    [Fact]
    public void Measures_from_the_moment_it_was_created()
    {
        var time = new FakeTime { Timestamp = 5_000 };
        var clock = new SessionClock(time);

        time.Timestamp = 7_500;

        Assert.Equal(FakeTime.Start, clock.StartedAt);
        Assert.Equal(TimeSpan.FromSeconds(2.5), clock.Elapsed);
        Assert.Equal(TimeSpan.FromSeconds(1), clock.At(6_000));
        Assert.Equal(TimeSpan.FromSeconds(-1), clock.At(4_000));
    }

    // One timestamp unit per millisecond.
    private sealed class FakeTime : TimeProvider
    {
        public static readonly DateTimeOffset Start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

        public long Timestamp { get; set; }

        public override long TimestampFrequency => 1_000;

        public override long GetTimestamp() => Timestamp;

        public override DateTimeOffset GetUtcNow() => Start;

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }
}
