using Kiwi.App.Monitoring;
using Kiwi.Core.Analysis;
using Kiwi.Core.Models;
using Kiwi.TestData;
using static Kiwi.App.Tests.Rig;

namespace Kiwi.App.Tests;

public sealed class TextTests : IDisposable
{
    private readonly string _folder =
        Directory.CreateTempSubdirectory("kiwi-app-names").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static SessionInfo Info(string name) =>
        new(Guid.NewGuid(), new Game(@"C:\a.exe", name), new DateTimeOffset(2026, 12, 24, 20, 14, 30, TimeSpan.Zero), 60, false);

    private string NameOf(string game) => Path.GetFileName(ReportFiles.NewPath(_folder, Info(game)));

    [Theory]
    [InlineData("Red Dead Redemption 2", "Red Dead Redemption 2")]
    [InlineData("Marvel's Spider-Man: Miles Morales", "Marvel's Spider-Man Miles Morales")]
    [InlineData("a<b>c\"d/e\\f|g?h*i\tj", "a b c d e f g h i j")]
    [InlineData("S.T.A.L.K.E.R. ...", "S.T.A.L.K.E.R")]
    [InlineData("CON", "CON")]
    [InlineData("???", "Jogo")]
    public void Report_names_are_readable_and_valid(string game, string expected) =>
        Assert.Equal($"2026-12-24 20h14 {expected}.html", NameOf(game));

    [Fact]
    public void Long_names_are_cut_and_taken_names_are_numbered()
    {
        var name = NameOf(new string('a', 79) + "\U0001F95D rest");
        Assert.Equal($"2026-12-24 20h14 {new string('a', 79)}.html", name);

        File.WriteAllText(Path.Combine(_folder, NameOf("Hades")), "");
        Assert.Equal("2026-12-24 20h14 Hades (2).html", NameOf("Hades"));
    }

    [Fact]
    public void The_last_report_is_the_newest_that_still_exists()
    {
        Assert.Null(ReportFiles.Newest(Path.Combine(_folder, "missing")));
        Assert.Null(ReportFiles.Newest(_folder));
        var older = Path.Combine(_folder, "2026-12-23 23h00 Zelda.html");
        var newer = Path.Combine(_folder, "2026-12-24 08h00 Hades.html");
        foreach (var path in (string[])[older, newer, Path.Combine(_folder, "notas.html")]) File.WriteAllText(path, "");
        Assert.Equal(newer, ReportFiles.Newest(_folder));
        File.Delete(newer);
        Assert.Equal(older, ReportFiles.Newest(_folder));
    }

    [Theory]
    [InlineData(SuggestionKind.GpuLimit, "A placa de vídeo foi o limite em parte da sessão.")]
    [InlineData(SuggestionKind.PossibleCpuLimit, "O processador pode ter sido o limite em parte da sessão.")]
    [InlineData(SuggestionKind.Overheating, "Há sinais de aquecimento.")]
    [InlineData(SuggestionKind.Stutter, "O jogo teve travadinhas.")]
    [InlineData(SuggestionKind.Headroom, "Há folga para aumentar a qualidade gráfica.")]
    [InlineData(null, "Nenhum ajuste sugerido.")]
    public void The_ready_notice_says_the_first_suggestion(SuggestionKind? kind, string sentence)
    {
        var analysis = new SessionAnalyzer().Analyze(SampleSessions.Rdr2(), previous: null);
        analysis = analysis with
        {
            Summary = analysis.Summary with { AverageFps = 64.6 },
            Suggestions = kind is { } k ? [new Suggestion(k, "t", "e", "a")] : [],
        };

        var notice = Notices.Ready(analysis, "r.html");

        Assert.Equal($"{analysis.Summary.Info.Game.Name}: relatório pronto", notice.Title);
        Assert.Equal($"FPS médio de 65. {sentence}", notice.Text);
        Assert.Equal("r.html", notice.ReportPath);
    }
}
