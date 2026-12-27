using System.Text.Json;
using System.Text.RegularExpressions;
using Kiwi.Core.Models;
using Kiwi.TestData;
using static Kiwi.Report.Tests.Sessions;

namespace Kiwi.Report.Tests;

public sealed partial class DocumentTests
{
    private static readonly SensorReadings All = new(40, 70, 4500, 98, 65, 2900);

    [GeneratedRegex("""(src|href)\s*=\s*["']?(https?:)?//|url\(\s*["']?(https?:)?//|@import|<link""")]
    private static partial Regex External();

    private static JsonDocument Data(string report)
    {
        const string open = "<script type=\"application/json\" id=\"dados\">";
        var start = report.IndexOf(open, StringComparison.Ordinal) + open.Length;
        return JsonDocument.Parse(report[start..report.IndexOf("</script>", start, StringComparison.Ordinal)]);
    }

    private static string[] ChartIds(string report) =>
        [.. Data(report).RootElement.GetProperty("charts").EnumerateArray().Select(c => c.GetProperty("id").GetString()!)];

    private static void AssertWellFormed(string report)
    {
        Assert.StartsWith("<!DOCTYPE html>", report);
        Assert.EndsWith("</html>\n", report);
        Assert.Contains("<html lang=\"pt-BR\">", report);
        Assert.DoesNotMatch(External(), report);
        foreach (var placeholder in (string[])["{{title}}", "{{style}}", "{{body}}", "{{data}}", "{{script}}"])
            Assert.DoesNotContain(placeholder, report);
        var body = Body(report);
        foreach (var tag in (string[])["main", "section", "div", "ul", "li", "p", "span", "svg"])
            Assert.Equal(Regex.Count(body, $@"<{tag}[\s>]"), Regex.Count(body, $"</{tag}>"));
    }

    [Fact]
    public void Rdr2SampleGivesACompleteOfflineDocument()
    {
        var report = Html(SampleSessions.Rdr2());

        AssertWellFormed(report);
        Assert.Equal(["fps", "uso", "temperatura", "clock"], ChartIds(report));
        Assert.Contains("Red Dead Redemption 2", report);
        Assert.Contains("25 de dezembro de 2026, 21:16 às 21:29", report);
        Assert.Contains("apagados em 24 de janeiro", report);
        // On target, but with 39 stutters.
        Assert.DoesNotContain("Nada a ajustar", report);
        Assert.Contains("uPlot (v1.6.32)", report);
        Assert.Contains("Copyright (c) 2022 Leon Sorokin", report);
        Assert.Contains("SIL OPEN FONT LICENSE", report);
        Assert.Contains("data:font/woff2;base64,", report);
        Assert.True(report.Length < 300_000, $"{report.Length} characters");
    }

    [Fact]
    public void StuttersSampleShowsItsFigures()
    {
        var report = Html(SampleSessions.Stutters());

        AssertWellFormed(report);
        Assert.Contains($"<strong class=\"value\">{SampleSessions.StutterFigures.StutterCount}</strong>", report);
        Assert.Contains("5 min de jogo ativo, 6 min no total", report);
    }

    [Fact]
    public void SameSessionGivesTheSameDocument() =>
        Assert.Equal(Html(SampleSessions.Stutters()), Html(SampleSessions.Stutters()));

    [Fact]
    public void EmptySessionStillGivesADocument()
    {
        var session = new SessionData(Info(), TimeSpan.FromMinutes(6), [], [], []);

        var report = Html(session);

        AssertWellFormed(report);
        Assert.Empty(ChartIds(report));
        Assert.Contains("Não há quadros para analisar.", report);
        Assert.Contains("Faltam dados para sugerir um ajuste.", report);
        Assert.DoesNotContain("class=\"slice\"", Body(report));
        Assert.DoesNotContain("A comparação aparece", report);
        Assert.DoesNotContain("A sessão em detalhe", report);
    }

    [Fact]
    public void EverythingFromTheDataIsEscaped()
    {
        const string hostile = "</script><img src=x onerror=\"a('&')\">";
        var session = At(6, _ => 60, All, Info(hostile, hardware: new Hardware(hostile, hostile)));
        var analysis = Analyze(session) with
        {
            Suggestions = [new Suggestion(SuggestionKind.Stutter, "t", hostile, hostile + ".")],
        };

        var report = Html(session, analysis);

        AssertWellFormed(report);
        Assert.DoesNotContain("<img", report);
        Assert.DoesNotContain("onerror=\"", report);
        Assert.Equal(2, Regex.Count(report, "</script>"));
        // Title, game, hardware twice, and the heading and body of the suggestion.
        Assert.Equal(6, Regex.Count(report, "&lt;/script&gt;"));
    }

    [Fact]
    public void PlaceholderInAGameNameIsOnlyText()
    {
        var report = Html(At(6, _ => 60, info: Info("{{script}}")));

        Assert.Contains("<title>Kiwi: {{script}}</title>", report);
    }

    [Fact]
    public void MissingCpuTemperatureIsBlamedOnPawnIO()
    {
        var report = Html(At(6, _ => 60, All with { CpuTemperature = null, CpuClock = null }));

        Assert.Contains("precisa do driver PawnIO", report);
        Assert.Contains("A placa de vídeo ficou abaixo de 80 °C", report);
        Assert.DoesNotContain("processador com 70 °C", report);
    }

    [Fact]
    public void SafeModeSaysSoAndDoesNotAskForPawnIO()
    {
        var readings = new SensorReadings(GpuLoad: 98, GpuTemperature: 65, GpuClock: 2900);

        var report = Html(At(6, _ => 60, readings, Info(safeMode: true)));

        Assert.Contains("Medido em modo seguro", report);
        Assert.DoesNotContain("PawnIO", report);
        Assert.Contains("Ficou abaixo de 80 °C durante toda a sessão.", report);
        Assert.Contains("Ficou estável do começo ao fim.", report);
        Assert.DoesNotContain("var(--cpu)", Body(report));
    }

    [Fact]
    public void ChartsWithoutReadingsAreLeftOut()
    {
        Assert.Equal(["fps"], ChartIds(Html(At(6, _ => 60))));
        Assert.Equal(["fps", "uso"], ChartIds(Html(At(6, _ => 60, new SensorReadings(GpuLoad: 50)))));
    }

    [Fact]
    public void MemoryIsShownAgainstTheTotalOfTheComputer()
    {
        var report = Html(At(6, _ => 60, All with { MemoryUsed = 14.3f * 1024, MemoryTotal = 31.9f * 1024 }));

        AssertWellFormed(report);
        Assert.Equal(["fps", "uso", "temperatura", "clock", "memoria"], ChartIds(report));
        Assert.Contains("Computador <strong>máxima 14,3 GB</strong>", report);
        Assert.Contains("32 GB</span>", report);
        Assert.Contains("No pico, 45% da memória estava em uso", report);
        Assert.Contains("Gráfico de memória RAM ao longo de 6 min", report);
    }

    [Fact]
    public void NearlyFullMemoryIsPointedOut()
    {
        var report = Html(At(6, _ => 60, All with { MemoryUsed = 15_000, MemoryTotal = 16_000 }));

        Assert.Contains("Ficou perto do limite: no pico, 94% da memória", report);
    }

    [Fact]
    public void UnknownHardwareLeavesNoEmptyLine()
    {
        var report = Body(Html(At(6, _ => 60, All)));

        Assert.Contains("<footer><p>Os quadros", report);
    }

    [Fact]
    public void KnownHardwareIsInTheFooter()
    {
        var info = Info(hardware: new Hardware("Ryzen 7 5700X", "Radeon RX 9060 XT"));

        Assert.Contains("<p>Ryzen 7 5700X, Radeon RX 9060 XT</p>", Html(At(6, _ => 60, All, info)));
    }

    [Fact]
    public void DataOfTheFpsChartHasTheTargetAxisAndBoundedPoints()
    {
        var chart = Data(Html(At(20, _ => 130, info: Info(target: 120)))).RootElement.GetProperty("charts")[0];

        Assert.InRange(chart.GetProperty("x").GetArrayLength(), 1, Downsampling.FpsBuckets);
        Assert.True(chart.GetProperty("min").GetDouble() <= 120);
        Assert.True(chart.GetProperty("max").GetDouble() >= 130);
    }
}
