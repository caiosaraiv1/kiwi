using Kiwi.Core.Analysis;
using Kiwi.Core.Models;

namespace Kiwi.Core.Tests.Analysis;

public class SuggestionTests
{
    private static readonly SensorReadings Busy = new(GpuLoad: 99);
    private static readonly SensorReadings Spare = new(GpuLoad: 50);
    private static readonly SensorReadings Middle = new(GpuLoad: 90);

    private static IReadOnlyList<Suggestion> Suggest(Recording recording) =>
        new SessionAnalyzer().Analyze(recording.Build(), previous: null).Suggestions;

    private static SuggestionKind[] Kinds(Recording recording) => Suggest(recording).Select(s => s.Kind).ToArray();

    [Fact]
    public void Gpu_limit_cites_its_data()
    {
        // 30 samples below the target with a busy GPU, out of 100.
        var suggestion = Assert.Single(Suggest(new Recording().Play(60, 40, Busy).Play(140, 70, Middle)));

        Assert.Equal(SuggestionKind.GpuLimit, suggestion.Kind);
        Assert.Equal("Placa de vídeo no limite", suggestion.Title);
        Assert.Equal(
            "Em 30% do tempo o FPS ficou abaixo da meta de 60 FPS com a placa de vídeo acima de 95% de uso. "
            + "Nesses trechos, a média foi de 40,0 FPS.",
            suggestion.Evidence);
        Assert.Contains("FSR", suggestion.Advice);
    }

    [Theory]
    [InlineData(40, 160, true)] // 20% of the samples.
    [InlineData(38, 162, false)]
    public void Gpu_limit_needs_a_relevant_share(int slow, int rest, bool fires)
    {
        var kinds = Kinds(new Recording().Play(slow, 40, Busy).Play(rest, 70, Middle));

        Assert.Equal(fires ? [SuggestionKind.GpuLimit] : [], kinds);
    }

    // 5 minutes in 53: under a tenth of the session, but it is what the report opens with.
    [Theory]
    [InlineData(99, SuggestionKind.GpuLimit)]
    [InlineData(50, SuggestionKind.PossibleCpuLimit)]
    public void The_cause_of_the_worst_stretch_always_gets_its_advice(float load, SuggestionKind cause)
    {
        var recording = new Recording().Play(1440, 70, Middle).Play(300, 43, new(GpuLoad: load)).Play(1440, 70, Middle);
        var analysis = new SessionAnalyzer().Analyze(recording.Build(), previous: null);

        Assert.Equal(cause, analysis.Worst!.Cause);
        Assert.Equal(cause, Assert.Single(analysis.Suggestions).Kind);
    }

    // The average load is far below 95%, and the average FPS above the target.
    [Fact]
    public void A_mix_is_not_hidden_by_the_averages()
    {
        var kinds = Kinds(new Recording().Play(100, 40, Busy).Play(100, 140, Spare));

        Assert.Equal([SuggestionKind.GpuLimit], kinds);
    }

    [Theory]
    [InlineData(95, 40)] // Not above 95%.
    [InlineData(99, 57.1)] // Within the slack of the target.
    public void Gpu_limit_boundaries(float load, double fps)
    {
        Assert.Empty(Kinds(new Recording().Play(200, fps, new SensorReadings(GpuLoad: load))));
    }

    [Fact]
    public void Cpu_limit_when_the_gpu_waits()
    {
        var suggestion = Assert.Single(Suggest(new Recording().Play(200, 45.5, Spare)));

        Assert.Equal(SuggestionKind.PossibleCpuLimit, suggestion.Kind);
        Assert.Equal(
            "Em 100% do tempo o FPS ficou abaixo da meta de 60 FPS com a placa de vídeo em apenas 50% de uso, "
            + "em média. Nesses trechos, a média foi de 45,5 FPS.",
            suggestion.Evidence);
    }

    [Fact]
    public void Cpu_limit_needs_the_gpu_below_80()
    {
        Assert.Empty(Kinds(new Recording().Play(200, 45, new SensorReadings(GpuLoad: 80))));
    }

    [Theory]
    [InlineData(30, 60)]
    [InlineData(72, 100)]
    [InlineData(120, 144)]
    public void A_limiter_is_not_a_cpu_limit(double cap, double target)
    {
        Assert.Empty(Kinds(new Recording { TargetFps = target }.Play(200, cap, Spare)));
    }

    [Fact]
    public void An_uneven_pace_near_a_cap_is_still_a_cpu_limit()
    {
        var recording = new Recording();
        for (var i = 0; i < 3000; i++) recording.Frame(i % 2 == 0 ? 25 : 41, readings: Spare); // 30 FPS on average.

        Assert.Equal([SuggestionKind.PossibleCpuLimit], Kinds(recording));
    }

    [Fact]
    public void The_longer_limit_comes_first()
    {
        var recording = new Recording().Play(60, 40, Busy).Play(100, 45, Spare);

        Assert.Equal([SuggestionKind.PossibleCpuLimit, SuggestionKind.GpuLimit], Kinds(recording));
    }

    [Fact]
    public void Missing_sensors_trigger_nothing()
    {
        Assert.Empty(Kinds(new Recording().Play(200, 30, new SensorReadings(CpuLoad: 30))));
        Assert.Empty(Kinds(new Recording().Play(200, 200, new SensorReadings())));
    }

    [Fact]
    public void Too_little_data_triggers_nothing()
    {
        Assert.Empty(Kinds(new Recording().Play(58, 40, Busy)));
        Assert.Equal([SuggestionKind.GpuLimit], Kinds(new Recording().Play(60, 40, Busy)));
    }

    [Theory]
    [InlineData(80, 20, true)]
    [InlineData(78, 22, false)]
    public void Headroom_most_of_the_time(int fast, int other, bool fires)
    {
        var kinds = Kinds(new Recording().Play(fast * 2, 100, Spare).Play(other * 2, 62.5, Spare));

        Assert.Equal(fires ? [SuggestionKind.Headroom] : [], kinds);
    }

    [Theory]
    [InlineData(77, 50)] // Not far enough above the target.
    [InlineData(200, 80)] // Not enough GPU to spare.
    public void Headroom_boundaries(double fps, float load)
    {
        Assert.Empty(Kinds(new Recording().Play(200, fps, new SensorReadings(GpuLoad: load))));
    }

    [Fact]
    public void Headroom_does_not_appear_with_a_limit()
    {
        var recording = new Recording().Play(320, 100, Spare).Play(80, 40, Busy);

        Assert.Equal([SuggestionKind.GpuLimit], Kinds(recording));
    }

    // Three clean minutes, which the rule ignores, then 6000 frames: 1% of them are the 60 slowest.
    private static Recording WithHitches(int hitches, double ms)
    {
        var recording = new Recording().Play(180, 100, Middle);
        for (var i = 0; i < hitches; i++) recording.Frames(1000, 10, Middle).Frames(8, ms); // One stutter each.
        return recording.Frames(6000 - (hitches * 1008), 10);
    }

    [Fact]
    public void Stutter_cites_the_low_and_the_average()
    {
        var suggestion = Assert.Single(Suggest(WithHitches(3, 60)));

        Assert.Equal(SuggestionKind.Stutter, suggestion.Kind);
        Assert.Equal("Travadinhas", suggestion.Title);
        Assert.Equal(
            "Depois dos 3 primeiros minutos, foram 3 travadinhas. O 1% low foi de 33,3 FPS, contra a média de 98,0 FPS.",
            suggestion.Evidence);
    }

    [Fact]
    public void Stutter_needs_a_few_of_them_and_a_low_far_below_the_average()
    {
        Assert.Empty(Kinds(WithHitches(2, 60)));
        Assert.Empty(Kinds(WithHitches(3, 25))); // 1% low of 62.5 FPS, average of 98.
    }

    [Fact]
    public void Loading_at_the_start_is_not_a_reason_for_the_stutter_rule()
    {
        var recording = new Recording();
        for (var i = 0; i < 10; i++) recording.Play(10, 100, Middle).Frame(500);
        recording.Play(120, 100);

        var analysis = new SessionAnalyzer().Analyze(recording.Build(), previous: null);

        Assert.Equal(10, analysis.Summary.StutterCount);
        Assert.True(analysis.Summary.OnePercentLowFps < analysis.Summary.AverageFps / 2);
        Assert.Empty(analysis.Suggestions);
    }

    [Theory]
    [InlineData(5000, false)] // 51 s after the mark.
    [InlineData(6000, true)] // 61 s.
    public void Stutter_needs_a_minute_after_the_start(int frames, bool fires)
    {
        var recording = new Recording().Play(180, 100, Middle);
        for (var i = 0; i < 3; i++) recording.Frames(1000, 10).Frames(8, 60);
        recording.Frames(frames - 3024, 10);

        Assert.Equal(fires ? [SuggestionKind.Stutter] : [], Kinds(recording));
    }

    private static SensorReadings Gpu(float temperature, float clock, float load = 99) =>
        new(GpuLoad: load, GpuTemperature: temperature, GpuClock: clock);

    [Fact]
    public void Overheating_when_the_clock_falls_as_the_temperature_rises()
    {
        var recording = new Recording().Play(40, 60, Gpu(70, 3200)).Play(40, 60, Gpu(85, 2800));

        var suggestion = Assert.Single(Suggest(recording));

        Assert.Equal(SuggestionKind.Overheating, suggestion.Kind);
        Assert.Equal(
            "Com a placa de vídeo sob carga, o clock médio foi de 3.200 MHz até 75 °C e caiu para 2.800 MHz "
            + "a partir de 80 °C.",
            suggestion.Evidence);
    }

    [Theory]
    [InlineData(79, 2800, 99)] // Not hot.
    [InlineData(85, 3100, 99)] // The clock fell less than 5%.
    [InlineData(85, 2000, 40)] // Not under load.
    public void Overheating_boundaries(float temperature, float clock, float load)
    {
        var recording = new Recording()
            .Play(40, 60, Gpu(70, 3200)).Play(40, 60, Gpu(temperature, clock, load));

        Assert.Empty(Kinds(recording));
    }

    [Fact]
    public void A_menu_is_not_overheating()
    {
        var recording = new Recording().Play(100, 60, Gpu(85, 3200)).Play(100, 60, Gpu(60, 500, load: 10));

        Assert.Empty(Kinds(recording));
    }

    [Fact]
    public void Processor_overheating_when_there_is_cpu_data()
    {
        var recording = new Recording()
            .Play(40, 60, new SensorReadings(CpuLoad: 50, CpuTemperature: 70, CpuClock: 4500))
            .Play(40, 60, new SensorReadings(CpuLoad: 50, CpuTemperature: 90, CpuClock: 3600));

        var suggestion = Assert.Single(Suggest(recording));

        Assert.Contains("o processador sob carga", suggestion.Evidence);
        Assert.Contains("3.600 MHz", suggestion.Evidence);
    }

    [Fact]
    public void Overheating_comes_first_and_rules_out_headroom()
    {
        var recording = new Recording().Play(100, 90, Gpu(70, 3200, 99)).Play(100, 40, Gpu(85, 2500));
        var fast = new Recording().Play(60, 90, Gpu(70, 3200)).Play(300, 90, Gpu(70, 3200, 50))
            .Play(30, 90, Gpu(85, 2500));

        Assert.Equal([SuggestionKind.Overheating, SuggestionKind.GpuLimit], Kinds(recording));
        Assert.Equal([SuggestionKind.Overheating], Kinds(fast));
    }
}
