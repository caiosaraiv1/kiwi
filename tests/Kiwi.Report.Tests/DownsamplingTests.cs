using Kiwi.Core.Models;
using Kiwi.TestData;
using static Kiwi.Report.Tests.Sessions;

namespace Kiwi.Report.Tests;

public sealed class DownsamplingTests
{
    public static TheoryData<bool> Samples => [false, true];

    [Theory]
    [MemberData(nameof(Samples))]
    public void KeepsTheCountedFramesAndTheSlowestOne(bool rdr2)
    {
        var session = rdr2 ? SampleSessions.Rdr2() : SampleSessions.Stutters();
        var summary = Analyze(session).Summary;
        var timeline = new ActiveTimeline(session.FocusChanges, session.Duration);

        var buckets = Downsampling.Fps(session.Frames, timeline, Downsampling.FpsBuckets);

        Assert.Equal(summary.ActiveTime, timeline.Total);
        Assert.InRange(buckets.Length, 1, Downsampling.FpsBuckets);
        Assert.Equal(summary.FrameCount, buckets.Sum(b => b.Frames));
        Assert.Equal(summary.AverageFps, buckets.Sum(b => b.Frames) * 1000 / buckets.Sum(b => b.TimeMs), 6);
        var full = buckets.Where(b => b.Frames > 0).ToList();
        Assert.Equal(1000 / summary.MaxFrameTimeMs, full.Min(b => b.Lowest), 6);
        Assert.All(full, b => Assert.True(b.Lowest <= b.Mean + 1e-9 && b.Mean <= b.Highest + 1e-9));
    }

    [Fact]
    public void FpsIsFramesOverTimeNotTheMeanOfEachFrame()
    {
        // 100 frames of 10 ms and one of 1000 ms: 101 frames in 2 s.
        Frame[] frames =
        [
            .. Enumerable.Range(1, 100).Select(i => new Frame(TimeSpan.FromMilliseconds(10 * i), 10)),
            new Frame(TimeSpan.FromMilliseconds(2000), 1000),
        ];
        var timeline = new ActiveTimeline([new(TimeSpan.Zero, true)], TimeSpan.FromSeconds(2));

        var bucket = Assert.Single(Downsampling.Fps(frames, timeline, 1));

        Assert.Equal(50.5, bucket.Mean, 6);
        Assert.Equal(1, bucket.Lowest, 6);
    }

    [Fact]
    public void ASensorPeakSurvivesTheReduction()
    {
        var samples = Enumerable.Range(0, 10)
            .Select(i => (TimeSpan.FromSeconds(i), new SensorReadings(GpuTemperature: i == 7 ? 90 : 60)))
            .ToList();

        Assert.Equal([60, 90], Downsampling.Reduce(samples, 5, r => r.GpuTemperature, maximum: true));
        Assert.Equal([60, 66], Downsampling.Reduce(samples, 5, r => r.GpuTemperature, maximum: false));
        Assert.Equal([null, null], Downsampling.Reduce(samples, 5, r => r.CpuTemperature, maximum: false));
    }

    [Fact]
    public void SamplesInTheBackgroundAreLeftOut()
    {
        var session = SampleSessions.Stutters();
        var timeline = new ActiveTimeline(session.FocusChanges, session.Duration);

        var samples = Downsampling.Sensors(session.Sensors, timeline);

        Assert.Equal(SampleSessions.StutterFigures.ActiveSensorSamples, samples.Count);
        Assert.All(samples, s => Assert.Equal(SampleSessions.StutterFigures.GpuClock, s.Readings.GpuClock!.Value));
    }
}
