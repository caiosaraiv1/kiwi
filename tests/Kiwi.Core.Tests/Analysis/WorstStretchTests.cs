using Kiwi.Core.Analysis;
using Kiwi.Core.Models;
using Kiwi.TestData;

namespace Kiwi.Core.Tests.Analysis;

public class WorstStretchTests
{
    private static readonly SensorReadings Busy = new(GpuLoad: 99);
    private static readonly SensorReadings Spare = new(GpuLoad: 50);
    private static readonly SensorReadings Middle = new(GpuLoad: 90);

    private static WorstStretch? Find(Recording recording) =>
        new SessionAnalyzer().Analyze(recording.Build(), previous: null).Worst;

    [Fact]
    public void Finds_the_drop_with_its_figures()
    {
        // From 300 s to 900 s at 40 FPS, and 60 s more of slow time in the start, which is left out.
        var worst = Find(new Recording().Play(60, 40, Middle).Play(240, 100).Play(600, 40, Busy).Play(300, 100, Middle));

        Assert.NotNull(worst);
        Assert.Equal(300, worst.Start.TotalSeconds, 1e-6);
        Assert.Equal(900, worst.End.TotalSeconds, 1e-6);
        Assert.Equal(600, worst.ActiveTime.TotalSeconds, 1e-6);
        Assert.Equal(40, worst.AverageFps, 1e-6);
        Assert.Equal(600 * 100 / 660.0, worst.PercentOfSlowTime, 1e-6);
        Assert.Equal(SuggestionKind.GpuLimit, worst.Cause);
    }

    [Fact]
    public void A_brief_recovery_does_not_break_it_but_a_lasting_one_does()
    {
        var brief = Find(new Recording().Play(180, 100, Busy).Play(300, 40).Play(30, 60).Play(300, 40));
        var lasting = Find(new Recording().Play(180, 100, Busy).Play(300, 40).Play(600, 100).Play(240, 40));

        Assert.Equal(630, brief!.ActiveTime.TotalSeconds, 1);
        Assert.Equal(300, lasting!.ActiveTime.TotalSeconds, 1);
        Assert.Equal(480, lasting.End.TotalSeconds, 1);
    }

    [Theory]
    [InlineData(120, true)]
    [InlineData(90, false)]
    public void Needs_two_minutes(int seconds, bool found) =>
        Assert.Equal(found, Find(new Recording().Play(180, 100, Busy).Play(seconds, 40).Play(300, 100)) is not null);

    [Fact]
    public void Time_in_the_background_is_inside_it_but_not_active()
    {
        var worst = Find(new Recording().Play(180, 100, Busy).Play(120, 40)
            .Focus(false).Frame(5).Play(60, 10).Focus(true).Frame(5).Play(120, 40));

        Assert.Equal(240, worst!.ActiveTime.TotalSeconds, 1);
        Assert.Equal(300, (worst.End - worst.Start).TotalSeconds, 1);
    }

    [Fact]
    public void The_cause_is_given_only_when_clear()
    {
        Assert.Equal(SuggestionKind.PossibleCpuLimit, Find(new Recording().Play(180, 100, Spare).Play(300, 43))!.Cause);
        Assert.Null(Find(new Recording().Play(180, 100, Middle).Play(300, 43))!.Cause);
        Assert.Null(Find(new Recording().Play(180, 100, new SensorReadings()).Play(300, 43))!.Cause);
        // Steady at a usual cap: a limiter.
        Assert.Null(Find(new Recording().Play(180, 100, Spare).Play(300, 30))!.Cause);
    }

    [Fact]
    public void Sessions_without_a_lasting_drop_have_none()
    {
        Assert.Null(Find(new Recording()));
        Assert.Null(Find(new Recording().Play(600, 60, Busy)));
        Assert.Null(new SessionAnalyzer().Analyze(SampleSessions.Rdr2(), previous: null).Worst);
    }

    [Fact]
    public void Lists_when_each_stutter_began()
    {
        var analysis = new SessionAnalyzer().Analyze(SampleSessions.Stutters(), previous: null);

        // Each block is 999 frames of 10 ms and then the stutter.
        Assert.Equal(
            Enumerable.Range(0, 10).Select(block => (block * 10_090.0) + 9_990),
            analysis.Stutters.Select(start => start.TotalMilliseconds));
        Assert.Equal(analysis.Summary.StutterCount, analysis.Stutters.Count);
    }
}
