using Kiwi.Core.Models;
using static Kiwi.Report.Tests.Sessions;

namespace Kiwi.Report.Tests;

public sealed class TextTests
{
    private static (string Headline, string Lead) Verdict(SessionData session, SessionAnalysis? analysis = null) =>
        Narrative.Verdict(
            session, analysis ?? Analyze(session), new ActiveTimeline(session.FocusChanges, session.Duration));

    // Above the target except from minute 8 to 14.
    private static SessionData WithADrop(float gpuLoad) =>
        At(20, m => m is >= 8 and < 14 ? 45 : 70, new SensorReadings(GpuLoad: gpuLoad));

    [Theory]
    [InlineData(99, "A placa de vídeo segurou o jogo por 6 minutos.")]
    [InlineData(50, "O processador pode ter segurado o jogo por 6 minutos.")]
    [InlineData(90, "O FPS ficou abaixo da meta por 6 minutos.")]
    public void HeadlineFollowsTheCauseOfTheWorstStretch(float gpuLoad, string headline)
    {
        var (said, lead) = Verdict(WithADrop(gpuLoad));

        Assert.Equal(headline, said);
        Assert.Equal(
            "Do minuto 8 ao 14, o FPS médio caiu para 45, abaixo da meta de 60. "
            + "No resto da sessão, o jogo ficou quase sempre acima dela.",
            lead);
    }

    [Fact]
    public void ASlowSessionDoesNotClaimAFall()
    {
        var (headline, lead) = Verdict(At(40, _ => 40));

        Assert.Equal("O FPS ficou abaixo da meta quase a sessão inteira.", headline);
        Assert.Contains("o FPS médio ficou em 40", lead);
    }

    [Theory]
    [InlineData(75, "O jogo se manteve na meta.", "Nenhum quadro ficou abaixo dela.")]
    [InlineData(59, "O jogo ficou perto da meta.", "100% do tempo de jogo ficou abaixo dela")]
    public void WithoutAWorstStretchTheTextFollowsTheAverage(double fps, string headline, string part)
    {
        var session = At(6, _ => fps);

        var (said, lead) = Verdict(session, Analyze(session) with { Worst = null });

        Assert.Equal(headline, said);
        Assert.Contains(part, lead);
    }

    [Fact]
    public void AShortFallBelowTheTargetIsNotCalledOnTarget()
    {
        var session = At(4, _ => 40);

        Assert.Equal("O FPS ficou abaixo da meta.", Verdict(session).Headline);
    }

    [Fact]
    public void FewFramesGiveNoDiagnosis()
    {
        var session = At(1, _ => 60);
        var (headline, lead) = Verdict(session with { Frames = [.. session.Frames.Take(1200)] });

        Assert.Equal("A sessão foi curta demais para um diagnóstico.", headline);
        Assert.StartsWith("Há só 20 s de quadros", lead);
    }

    [Theory]
    [InlineData(98, 43, "A placa de vídeo ficou perto do limite. O processador teve folga.")]
    [InlineData(98, 80, "A placa de vídeo ficou perto do limite quase o tempo todo.")]
    [InlineData(50, 40, "A placa de vídeo teve folga na maior parte do tempo.")]
    [InlineData(85, 40, null)]
    public void LoadCommentOnlyClaimsWhatItSees(float gpu, float cpu, string? comment) =>
        Assert.Equal(comment, Narrative.LoadComment([(TimeSpan.Zero, new SensorReadings(cpu, GpuLoad: gpu))]));

    [Theory]
    [InlineData(71, 75, "As duas ficaram abaixo de 80 °C durante toda a sessão.")]
    [InlineData(83, 75, "A placa de vídeo chegou a 83 °C.")]
    [InlineData(83, 90, "A placa de vídeo chegou a 83 °C e o processador chegou a 90 °C.")]
    [InlineData(71, 82, null)]
    public void TemperatureComment(double gpu, double cpu, string? comment)
    {
        var summary = Summary() with { GpuTemperature = new(60, gpu), CpuTemperature = new(60, cpu) };

        Assert.Equal(comment, Narrative.TemperatureComment(summary));
    }

    [Fact]
    public void UnsteadyClocksAreNotCalledSteady()
    {
        var samples = Enumerable.Range(0, 100)
            .Select(i => (TimeSpan.FromSeconds(i), new SensorReadings(CpuClock: 4500, GpuClock: i < 20 ? 500 : 2900)))
            .ToList();

        Assert.Equal("O clock do processador ficou estável do começo ao fim.", Narrative.ClockComment(samples, false));
    }

    private static IReadOnlyList<Figure> Compare(SessionSummary previous, SessionSummary current) =>
        Figures.Of(new SessionAnalysis(current, new SummaryComparison(previous, 0, 0, 0), [], [], null));

    [Fact]
    public void ComparisonJudgesEachFigureByItsMeaning()
    {
        var figures = Compare(Summary(61, 36, 29, 19), Summary(65, 39, 21, 14));

        Assert.Equal(
            ["Antes 61, melhorou", "Antes 36, melhorou", "Antes 29%, melhorou", "Antes 19, melhorou"],
            figures.Select(f => f.Change!.Text));
        Assert.Equal(
            [Direction.Up, Direction.Up, Direction.Down, Direction.Down], figures.Select(f => f.Change!.Direction));
    }

    [Fact]
    public void ComparisonSaysWorseAndEqualByWhatIsShown()
    {
        var figures = Compare(Summary(65.4, 39, 0.2, 14), Summary(64.6, 30, 0.9, 20));

        Assert.Equal(
            ["Antes 65, igual", "Antes 39, piorou", "Antes <1%, igual", "Antes 14, piorou"],
            figures.Select(f => f.Change!.Text));
    }

    [Fact]
    public void ShareBelowAnotherTargetIsNotJudged()
    {
        var figures = Compare(Summary(target: 120), Summary(target: 60));

        Assert.Equal("Antes 21%, com outra meta", figures[2].Change!.Text);
    }

    [Fact]
    public void WithoutComparisonOrFramesThereIsNoChange()
    {
        var alone = Figures.Of(new SessionAnalysis(Summary(), null, [], [], null));
        var empty = Figures.Of(new SessionAnalysis(Summary(frames: 0), null, [], [], null));

        Assert.All(alone, f => Assert.Null(f.Change));
        Assert.All(empty, f => Assert.Equal("—", f.Value));
    }

    [Theory]
    [InlineData(96, "0 min,24,48,72,96")]
    [InlineData(5, "0 min,2,4")]
    [InlineData(12.6, "0 min,4,8,12")]
    [InlineData(300, "0 min,90,180,270")]
    public void TicksAreRoundMinutes(double minutes, string names) =>
        Assert.Equal(names, string.Join(',', Charts.Ticks(minutes).Select(t => t.Name)));

    [Theory]
    [InlineData(60, 29, 73, 20, 80)]
    [InlineData(120, 58, 146, 40, 160)]
    public void FpsAxisMatchesTheDesign(double target, double low, double high, double bottom, double top)
    {
        var axis = Axis.Fps(Math.Min(low, target), high);

        Assert.Equal(bottom, axis.Grid[0]);
        Assert.Equal(top, axis.Grid[^1]);
    }

    [Fact]
    public void StuttersTooCloseShareASeedAndTheCaptionChanges()
    {
        FpsBucket[] rays = [new(60, 1000, 60, 60)];

        var apart = KiwiArt.Slice(rays, [0.1, 0.5], TimeSpan.FromMinutes(10), out var oneEach);
        var close = KiwiArt.Slice(rays, [0.1, 0.101, 0.5], TimeSpan.FromMinutes(10), out var shared);

        Assert.True(oneEach);
        Assert.False(shared);
        Assert.Equal(2, apart.Split("class=\"seed\"").Length - 1);
        Assert.Equal(2, close.Split("class=\"seed\"").Length - 1);
        Assert.Contains("3 travadinhas", close);
    }
}
