using Kiwi.Core.Models;

namespace Kiwi.Report.Tests;

public sealed class TimelineTests
{
    private static TimeSpan S(double seconds) => TimeSpan.FromSeconds(seconds);

    // In the foreground from 10 s to 70 s and from 100 s to the end, at 160 s.
    private static readonly ActiveTimeline Timeline = new(
        [new(S(10), true), new(S(70), false), new(S(100), true)], S(160));

    [Theory]
    [InlineData(0, 0)]
    [InlineData(10, 0)]
    [InlineData(40, 30)]
    [InlineData(70, 60)]
    [InlineData(85, 60)]
    [InlineData(100, 60)]
    [InlineData(130, 90)]
    [InlineData(999, 120)]
    public void MapsSessionTimeToActiveTime(double session, double active) =>
        Assert.Equal(S(active), Timeline.ActiveAt(S(session)));

    [Fact]
    public void TotalIsTheActiveTime() => Assert.Equal(S(120), Timeline.Total);

    [Fact]
    public void AnIntervalCountsOnlyIfWholeInTheForeground()
    {
        Assert.True(Timeline.Contains(S(10), S(70)));
        Assert.False(Timeline.Contains(S(69), S(71)));
        Assert.False(Timeline.Contains(S(60), S(110)));
        Assert.False(Timeline.Contains(S(5), S(15)));
        Assert.True(Timeline.Contains(S(10)));
        Assert.False(Timeline.Contains(S(70)));
    }

    [Fact]
    public void WithoutFocusChangesNothingIsActive()
    {
        var timeline = new ActiveTimeline([], S(60));

        Assert.Equal(TimeSpan.Zero, timeline.Total);
        Assert.False(timeline.Contains(S(1)));
    }
}
