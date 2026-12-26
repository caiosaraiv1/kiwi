using Kiwi.Core.Models;
using Kiwi.TestData;

namespace Kiwi.Core.Tests;

public class SampleSessionsTests
{
    private static readonly TimeSpan SwapChainChange = TimeSpan.FromSeconds(185.5);

    [Fact]
    public void Rdr2_is_ordered_and_within_the_duration()
    {
        var session = SampleSessions.Rdr2();

        AssertOrdered(session.Frames.Select(f => f.Time), session.Duration);
        AssertOrdered(session.Sensors.Select(s => s.Time), session.Duration);
        Assert.All(session.Frames, f => Assert.True(f.FrameTimeMs > 0 && !f.AfterGap));
        Assert.Equal(TimeSpan.FromSeconds(2), session.Sensors[0].Time);
        Assert.Equal(378, session.Sensors.Count);
        Assert.Equal(new FocusChange(TimeSpan.Zero, true), Assert.Single(session.FocusChanges));
    }

    // Figures of docs/etapa-0.md, which summarizes each swap chain on its own.
    [Fact]
    public void Rdr2_matches_the_stage_0_results()
    {
        var session = SampleSessions.Rdr2();
        var first = session.Frames.Where(f => f.Time < SwapChainChange).ToList();
        var main = session.Frames.Where(f => f.Time > SwapChainChange).ToList();

        Assert.Equal(TimeSpan.FromSeconds((12 * 60) + 38), session.Duration);
        Assert.Equal(15_263, first.Count);
        Assert.Equal(86.3, AverageFps(first), 0.05);
        Assert.Equal(62_564, main.Count);
        Assert.Equal(109.6, AverageFps(main), 0.05);
        Assert.Equal(571, main.Sum(f => f.FrameTimeMs) / 1000, 0.5);
        Assert.Equal(63.9, 1000 / Slowest(main.Select(f => f.FrameTimeMs).ToList()).Average(), 0.05);
        Assert.Equal(870, session.Frames.Max(f => f.FrameTimeMs), 0.5);
        Assert.Equal(67, session.Sensors.Max(s => s.Readings.GpuTemperature));
        Assert.All(session.Sensors, s => Assert.Null(s.Readings.CpuTemperature));
    }

    [Fact]
    public void Raw_excerpt_has_the_header_and_both_swap_chains()
    {
        using var reader = SampleSessions.Rdr2RawExcerpt();
        var header = reader.ReadLine()!.Split(',');
        var rows = reader.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.TrimEnd('\r').Split(','))
            .ToList();
        var swapChains = rows.Select(row => row[Array.IndexOf(header, "SwapChainAddress")]).ToList();

        Assert.Equal("Application", header[0]);
        Assert.Equal(40, rows.Count);
        Assert.All(rows, row => Assert.Equal(header.Length, row.Length));
        Assert.Single(swapChains.Take(20).Distinct());
        Assert.Single(swapChains.Skip(20).Distinct());
        Assert.NotEqual(swapChains[0], swapChains[^1]);
    }

    [Fact]
    public void Stutters_frames_match_the_expected_figures()
    {
        var session = SampleSessions.Stutters();
        var counted = session.Frames
            .Where(f => !f.AfterGap && IsActive(session, f))
            .Select(f => f.FrameTimeMs)
            .ToList();

        Assert.Equal(SampleSessions.StutterFigures.FrameCount, counted.Count);
        Assert.Equal(SampleSessions.StutterFigures.CountedTimeMs, counted.Sum());
        Assert.Equal(SampleSessions.StutterFigures.StutterCount,
            counted.Count(ms => ms == SampleSessions.StutterFigures.StutterFrameTimeMs));
        Assert.Equal(SampleSessions.StutterFigures.OnePercentLowFps, 1000 / Slowest(counted).Average(), 1e-9);
        Assert.Equal(SampleSessions.StutterFigures.MaxFrameTimeMs, counted.Max());
        Assert.Single(session.Frames, f => f.AfterGap);
    }

    [Fact]
    public void Stutters_has_a_frame_that_ends_in_the_foreground_but_starts_outside_it()
    {
        var session = SampleSessions.Stutters();
        var regained = session.FocusChanges[2].Time;

        var frame = Assert.Single(session.Frames, f => Start(f) < regained && f.Time > regained);

        Assert.Equal(400, frame.FrameTimeMs);
        Assert.False(frame.AfterGap);
    }

    [Fact]
    public void Stutters_times_and_sensors_match_the_expected_figures()
    {
        var session = SampleSessions.Stutters();
        var lost = session.FocusChanges[1].Time;
        var regained = session.FocusChanges[2].Time;
        var active = session.Sensors.Where(s => s.Time < lost || s.Time > regained).Select(s => s.Readings).ToList();
        var temperatures = active.Where(r => r.GpuTemperature is not null).Select(r => (double)r.GpuTemperature!.Value).ToList();

        AssertOrdered(session.Frames.Select(f => f.Time), session.Duration);
        AssertOrdered(session.Sensors.Select(s => s.Time), session.Duration);
        Assert.Equal(SampleSessions.StutterFigures.TotalSeconds, session.Duration.TotalSeconds);
        Assert.Equal(SampleSessions.StutterFigures.ActiveSeconds, (session.Duration - (regained - lost)).TotalSeconds);
        Assert.Equal(SampleSessions.StutterFigures.ActiveSensorSamples, active.Count);
        Assert.Equal(SampleSessions.StutterFigures.GpuTemperatureAverage, temperatures.Average(), 1e-9);
        Assert.Equal(SampleSessions.StutterFigures.GpuTemperatureMaximum, temperatures.Max());
        Assert.All(active, r => Assert.Equal(
            (SampleSessions.StutterFigures.CpuLoad, SampleSessions.StutterFigures.GpuLoad, SampleSessions.StutterFigures.GpuClock),
            ((double)r.CpuLoad!.Value, (double)r.GpuLoad!.Value, (double)r.GpuClock!.Value)));
        Assert.All(active, r => Assert.True(r.CpuTemperature is null && r.CpuClock is null));
    }

    private static TimeSpan Start(Frame frame) => frame.Time - TimeSpan.FromMilliseconds(frame.FrameTimeMs);

    // The rule of SessionSummary: the whole interval of the frame is in the foreground.
    private static bool IsActive(SessionData session, Frame frame) =>
        frame.Time < session.FocusChanges[1].Time || Start(frame) > session.FocusChanges[2].Time;

    private static IEnumerable<double> Slowest(IReadOnlyCollection<double> frameTimes) =>
        frameTimes.OrderDescending().Take(Math.Max(1, frameTimes.Count / 100));

    private static double AverageFps(IReadOnlyCollection<Frame> frames) =>
        frames.Count * 1000 / frames.Sum(f => f.FrameTimeMs);

    private static void AssertOrdered(IEnumerable<TimeSpan> times, TimeSpan duration)
    {
        var previous = TimeSpan.Zero;
        foreach (var time in times)
        {
            Assert.InRange(time, previous, duration);
            previous = time;
        }
    }
}
