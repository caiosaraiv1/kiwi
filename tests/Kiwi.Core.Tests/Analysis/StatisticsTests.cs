using Kiwi.Core.Analysis;
using Kiwi.Core.Models;
using Kiwi.TestData;
using Figures = Kiwi.TestData.SampleSessions.StutterFigures;

namespace Kiwi.Core.Tests.Analysis;

public class StatisticsTests
{
    private static SessionAnalysis Analyze(SessionData session, SessionSummary? previous = null) =>
        new SessionAnalyzer().Analyze(session, previous);

    [Fact]
    public void Synthetic_session_gives_its_figures()
    {
        var session = SampleSessions.Stutters();

        var summary = Analyze(session).Summary;

        Assert.Equal(session.Info, summary.Info);
        Assert.Equal(Figures.TotalSeconds, summary.TotalTime.TotalSeconds);
        Assert.Equal(Figures.ActiveSeconds, summary.ActiveTime.TotalSeconds);
        Assert.Equal(Figures.FrameCount, summary.FrameCount);
        Assert.Equal(Figures.AverageFps, summary.AverageFps, 1e-9);
        Assert.Equal(Figures.OnePercentLowFps, summary.OnePercentLowFps, 1e-9);
        Assert.Equal(Figures.MaxFrameTimeMs, summary.MaxFrameTimeMs);
        Assert.Equal(Figures.StutterCount, summary.StutterCount);
        Assert.Equal(Figures.PercentBelowTarget, summary.PercentBelowTarget, 1e-9);
        Assert.Equal(new SensorStats(Figures.CpuLoad, Figures.CpuLoad), summary.CpuLoad);
        Assert.Equal(new SensorStats(Figures.GpuLoad, Figures.GpuLoad), summary.GpuLoad);
        Assert.Equal(new SensorStats(Figures.GpuClock, Figures.GpuClock), summary.GpuClock);
        Assert.Equal(Figures.GpuTemperatureAverage, summary.GpuTemperature!.Average, 1e-9);
        Assert.Equal(Figures.GpuTemperatureMaximum, summary.GpuTemperature.Maximum);
        Assert.Null(summary.CpuTemperature);
        Assert.Null(summary.CpuClock);
    }

    // The session includes the first stretch, so it differs from the 109.6 FPS of the main one (stage 0).
    // The GPU is at its limit, but far above the target of 60: neither limit nor headroom. The stutter rule
    // fires because of the first minute (loading), which holds 9 of 10 of the slowest 1% of frames.
    [Fact]
    public void Rdr2_is_plausible()
    {
        var analysis = Analyze(SampleSessions.Rdr2());

        var summary = analysis.Summary;
        Assert.Equal(77_827, summary.FrameCount);
        Assert.InRange(summary.AverageFps, 100, 109);
        Assert.Equal(30.5, summary.OnePercentLowFps, 0.05);
        Assert.InRange(summary.StutterCount, 25, 50);
        Assert.InRange(summary.PercentBelowTarget, 0, 10);
        Assert.Equal(SuggestionKind.Stutter, Assert.Single(analysis.Suggestions).Kind);
    }

    [Fact]
    public void Empty_session_has_zeros_nulls_and_no_suggestion()
    {
        var analysis = Analyze(new Recording().Build());

        Assert.Equal(0, analysis.Summary.FrameCount);
        Assert.Equal(0, analysis.Summary.AverageFps);
        Assert.Equal(0, analysis.Summary.OnePercentLowFps);
        Assert.Equal(0, analysis.Summary.PercentBelowTarget);
        Assert.Null(analysis.Summary.GpuLoad);
        Assert.Empty(analysis.Suggestions);
    }

    [Fact]
    public void Session_all_in_the_background_has_no_figures()
    {
        var slow = new SensorReadings(GpuLoad: 99);
        var session = new Recording().Focus(false).Play(120, 30, slow).Build();

        var analysis = Analyze(session);

        Assert.Equal(TimeSpan.Zero, analysis.Summary.ActiveTime);
        Assert.Equal(0, analysis.Summary.FrameCount);
        Assert.Null(analysis.Summary.GpuLoad);
        Assert.Empty(analysis.Suggestions);
    }

    [Fact]
    public void One_frame()
    {
        var summary = Analyze(new Recording().Frame(20).Build()).Summary;

        Assert.Equal(1, summary.FrameCount);
        Assert.Equal(50, summary.AverageFps);
        Assert.Equal(50, summary.OnePercentLowFps);
        Assert.Equal(20, summary.MaxFrameTimeMs);
        Assert.Equal(100, summary.PercentBelowTarget);
    }

    [Fact]
    public void Frames_after_a_gap_are_left_out()
    {
        var summary = Analyze(new Recording().Frame(500, afterGap: true).Frame(900, afterGap: true).Build()).Summary;

        Assert.Equal(0, summary.FrameCount);
        Assert.Equal(0, summary.MaxFrameTimeMs);
        Assert.Equal(TimeSpan.FromSeconds(1.4), summary.ActiveTime);
    }

    // 199 frames: the slowest 1% is 1.99 frames, so only one.
    [Theory]
    [InlineData(199, 1000 / 40.0)]
    [InlineData(200, 1000 / 30.0)]
    public void One_percent_low_rounds_down(int frames, double expected)
    {
        var session = new Recording().Frame(40).Frame(20).Frames(frames - 2, 10).Build();

        Assert.Equal(expected, Analyze(session).Summary.OnePercentLowFps, 1e-9);
    }

    [Fact]
    public void A_frame_exactly_at_the_target_is_not_below_it()
    {
        var session = new Recording { TargetFps = 50 }.Frame(20).Frame(30).Build();

        Assert.Equal(60, Analyze(session).Summary.PercentBelowTarget);
    }

    [Fact]
    public void A_frame_is_active_only_if_wholly_in_the_foreground()
    {
        // Ends as the focus is lost, spans the absence, then starts as it returns.
        var session = new Recording().Frame(10).Focus(false).Frame(50).Focus(true).Frame(20).Build();

        var summary = Analyze(session).Summary;

        Assert.Equal(2, summary.FrameCount);
        Assert.Equal(20, summary.MaxFrameTimeMs);
        Assert.Equal(TimeSpan.FromMilliseconds(30), summary.ActiveTime);
    }

    [Theory]
    [InlineData(10, 20, 1)] // Twice the median and 10 ms more.
    [InlineData(10, 19.9, 0)]
    [InlineData(3, 11, 1)] // At high FPS the floor of 8 ms rules.
    [InlineData(3, 10.9, 0)]
    [InlineData(33, 66, 1)]
    [InlineData(33, 65, 0)]
    public void A_stutter_is_relative_to_the_pace(double pace, double frame, int expected)
    {
        var session = new Recording().Frames(100, pace).Frame(frame).Frames(100, pace).Build();

        Assert.Equal(expected, Analyze(session).Summary.StutterCount);
    }

    [Theory]
    [InlineData(10, 1)] // 100 ms after the first: the same hitch.
    [InlineData(60, 2)] // 600 ms after the second: another.
    public void Slow_frames_close_together_are_one_stutter(int between, int expected)
    {
        var session = new Recording().Frames(100, 10).Frame(50).Frame(40).Frames(between - 4, 10).Frame(50).Build();

        Assert.Equal(expected, Analyze(session).Summary.StutterCount);
    }

    [Fact]
    public void A_lasting_slowdown_is_not_one_stutter_per_frame()
    {
        var session = new Recording().Frames(200, 10).Frames(600, 40).Build();

        Assert.Equal(1, Analyze(session).Summary.StutterCount);
    }

    [Fact]
    public void Frames_without_a_known_pace_are_not_stutters()
    {
        Assert.Equal(0, Analyze(new Recording().Frames(29, 10).Frame(100).Build()).Summary.StutterCount);
        Assert.Equal(1, Analyze(new Recording().Frames(30, 10).Frame(100).Build()).Summary.StutterCount);

        var back = new Recording().Frames(100, 10).Focus(false).Frame(1000).Focus(true).Frame(100).Build();
        Assert.Equal(0, Analyze(back).Summary.StutterCount);
    }

    [Fact]
    public void Compares_with_the_previous_session()
    {
        var previous = Analyze(new Recording().Frames(100, 20).Build()).Summary;

        var comparison = Analyze(new Recording().Frames(100, 10).Build(), previous).Comparison!;

        Assert.Same(previous, comparison.Previous);
        Assert.Equal(50, comparison.AverageFpsChange, 1e-9);
        Assert.Equal(50, comparison.OnePercentLowFpsChange, 1e-9);
        Assert.Equal(-100, comparison.PercentBelowTargetChange, 1e-9);
    }

    [Fact]
    public void No_comparison_without_frames_on_both_sides()
    {
        var empty = new Recording().Build();
        var session = new Recording().Frame(10).Build();

        Assert.Null(Analyze(session).Comparison);
        Assert.Null(Analyze(session, Analyze(empty).Summary).Comparison);
        Assert.Null(Analyze(empty, Analyze(session).Summary).Comparison);
    }
}
