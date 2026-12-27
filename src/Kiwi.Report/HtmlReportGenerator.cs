using System.Text;
using Kiwi.Core;
using Kiwi.Core.Contracts;
using Kiwi.Core.Models;
using static Kiwi.Report.Format;

namespace Kiwi.Report;

/// <summary>
/// The report of a session: one HTML file that works offline, following the design in the Penpot file.
/// </summary>
public sealed class HtmlReportGenerator : IReportGenerator
{
    public void Write(SessionData session, SessionAnalysis analysis, TextWriter output)
    {
        var timeline = new ActiveTimeline(session.FocusChanges, session.Duration);
        var charts = Charts.Of(session, analysis, timeline);
        var minutes = timeline.Total.TotalMinutes;

        foreach (var (text, placeholder) in Template())
        {
            output.Write(text);
            switch (placeholder)
            {
                case "title": output.Write(Escape($"Kiwi: {session.Info.Game.Name}")); break;
                case "style": WriteStyle(output); break;
                case "body": output.Write(Body(session, analysis, timeline, charts)); break;
                case "data": output.Write(Charts.Json(charts, minutes)); break;
                case "script":
                    output.Write("/*!\n" + Asset("uPlot-LICENSE.txt") + "*/\n");
                    output.Write(Asset("uPlot.iife.min.js"));
                    output.Write(Asset("report.js"));
                    break;
            }
        }
    }

    // The template is cut at its placeholders, so that no text from data is ever searched for one.
    private static IEnumerable<(string Text, string? Placeholder)> Template()
    {
        var parts = Asset("template.html").Split("{{");
        var text = parts[0];
        foreach (var part in parts.Skip(1))
        {
            var end = part.IndexOf("}}", StringComparison.Ordinal);
            yield return (text, part[..end]);
            text = part[(end + 2)..];
        }

        yield return (text, null);
    }

    private static void WriteStyle(TextWriter output)
    {
        output.Write("/*!\nInter Tight, embedded below.\n" + Asset("inter-tight-LICENSE.txt") + "*/\n");
        foreach (var weight in (int[])[400, 600])
        {
            output.Write($"@font-face {{ font-family: \"Inter Tight\"; font-weight: {weight}; "
                + "src: url(data:font/woff2;base64,");
            using var font = Open($"inter-tight-latin-{weight}-normal.woff2");
            using var bytes = new MemoryStream();
            font.CopyTo(bytes);
            output.Write(Convert.ToBase64String(bytes.GetBuffer(), 0, (int)bytes.Length));
            output.Write(") format(\"woff2\"); }\n");
        }

        output.Write(Asset("uPlot.min.css"));
        output.Write('\n');
        output.Write(Asset("report.css"));
    }

    private static string Body(
        SessionData session, SessionAnalysis analysis, ActiveTimeline timeline, List<Chart> charts)
    {
        var summary = analysis.Summary;
        var info = session.Info;
        var html = new StringBuilder();

        var end = info.StartedAt + session.Duration;
        html.Append("<main class=\"page\"><div class=\"top\"><header><div class=\"brand\">")
            .Append(KiwiArt.Mark())
            .Append($"Kiwi</div><p class=\"muted\">{Day(info.StartedAt)} de {info.StartedAt.Year}, ")
            .Append($"{Time(info.StartedAt)} às {Time(end)}</p></header>");

        var (headline, lead) = Narrative.Verdict(session, analysis, timeline);
        html.Append("<div class=\"opening\"><div class=\"verdict\">")
            .Append($"<p class=\"game\">{Escape(info.Game.Name)}</p>")
            .Append($"<h1>{Escape(headline)}</h1><p class=\"lead\">{Escape(lead)}</p>")
            .Append($"<p>{Duration(timeline.Total)} de jogo ativo, {Duration(session.Duration)} no total</p>");
        if (info.SafeMode)
            html.Append("<p>Medido em modo seguro: só o FPS, a placa de vídeo e a memória, sem consultar o processador.</p>");
        html.Append("</div>");
        WriteSlice(html, session, analysis, timeline);
        html.Append("</div></div>");

        WriteFigures(html, analysis);
        WriteAdvice(html, analysis);

        if (charts.Count > 0)
        {
            var minutes = timeline.Total.TotalMinutes;
            (double, double)? worst = analysis.Worst is { } w
                ? (timeline.ActiveAt(w.Start).TotalMinutes, timeline.ActiveAt(w.End).TotalMinutes)
                : null;
            html.Append("<section class=\"detail\" aria-labelledby=\"detalhe\">")
                .Append("<h2 class=\"large\" id=\"detalhe\">A sessão em detalhe</h2>")
                .Append("<noscript><p class=\"muted\">Os gráficos precisam de JavaScript.</p></noscript>");
            foreach (var chart in charts) Charts.WriteHtml(html, chart, minutes, worst);
            html.Append("</section>");
        }

        WriteFooter(html, session, analysis);
        return html.Append("</main>").ToString();
    }

    private static void WriteSlice(
        StringBuilder html, SessionData session, SessionAnalysis analysis, ActiveTimeline timeline)
    {
        // A turn of a few seconds says nothing, and its minutes would all read 0.
        if (!Narrative.HasEnoughFrames(analysis.Summary)) return;

        var rays = Downsampling.Fps(session.Frames, timeline, KiwiArt.Rays);

        var stutters = analysis.Stutters.Select(time => timeline.ActiveAt(time) / timeline.Total).ToList();
        var slice = KiwiArt.Slice(rays, stutters, timeline.Total, out var oneSeedPerStutter);
        var seeds = stutters.Count == 0 ? ""
            : oneSeedPerStutter ? " Cada semente é uma travadinha."
            : " Cada semente marca um momento com travadinhas.";
        html.Append("<div class=\"slice\">").Append(slice)
            .Append($"<p class=\"small muted\">Uma volta é a sessão inteira.{seeds} ")
            .Append("Os raios encurtam quando o FPS cai.</p></div>");
    }

    private static void WriteFigures(StringBuilder html, SessionAnalysis analysis)
    {
        var heading = "Os números da sessão";
        if (analysis.Comparison is { } comparison)
        {
            var date = comparison.Previous.Info.StartedAt;
            var year = date.Year == analysis.Summary.Info.StartedAt.Year ? "" : $" de {date.Year}";
            heading = $"Comparado à sessão de {Day(date)}{year}";
        }

        html.Append($"<section aria-labelledby=\"numeros\"><h2 id=\"numeros\">{heading}</h2>")
            .Append("<div class=\"strip\"><ul class=\"figures\">");
        foreach (var figure in Figures.Of(analysis))
        {
            html.Append($"<li><span>{figure.Name}</span><strong class=\"value\">{Escape(figure.Value)}</strong>")
                .Append($"<span class=\"small muted\">{figure.Hint}</span>");
            if (figure.Change is { } change)
            {
                var path = change.Direction switch
                {
                    Direction.Up => "M2 5L6 1L10 5M6 1V11",
                    Direction.Down => "M2 7L6 11L10 7M6 1V11",
                    _ => "M2 4H10M2 8H10",
                };
                html.Append("<span class=\"change\"><svg width=\"12\" height=\"12\" viewBox=\"0 0 12 12\" ")
                    .Append($"aria-hidden=\"true\"><path d=\"{path}\"/></svg>{Escape(change.Text)}</span>");
            }

            html.Append("</li>");
        }

        html.Append("</ul></div>");
        if (analysis.Comparison is null && analysis.Summary.FrameCount > 0)
            html.Append("<p class=\"note muted\">A comparação aparece a partir da segunda sessão deste jogo.</p>");
        html.Append("</section>");
    }

    private static void WriteAdvice(StringBuilder html, SessionAnalysis analysis)
    {
        html.Append("<section class=\"advice\" aria-labelledby=\"fazer\">")
            .Append("<h2 class=\"large\" id=\"fazer\">O que fazer</h2>");
        if (analysis.Suggestions.Count == 0)
        {
            var summary = analysis.Summary;
            var calm = !Narrative.HasEnoughFrames(summary) ? "Faltam dados para sugerir um ajuste."
                : analysis.Worst is null && summary.AverageFps >= summary.Info.TargetFps
                    && summary.PercentBelowTarget < 5 && summary.StutterCount < 3
                    ? "Nada a ajustar nesta sessão."
                    : "Os dados desta sessão não apontam um ajuste específico.";
            html.Append($"<p class=\"why\">{calm}</p>");
        }
        else
        {
            html.Append("<ul>");
            foreach (var suggestion in analysis.Suggestions)
            {
                html.Append($"<li><h3>{Escape(suggestion.Advice.TrimEnd('.'))}</h3>")
                    .Append($"<p class=\"why\">{Escape(suggestion.Evidence)}</p></li>");
            }

            html.Append("</ul>");
        }

        html.Append("</section>");
    }

    private static void WriteFooter(StringBuilder html, SessionData session, SessionAnalysis analysis)
    {
        var info = session.Info;
        var hardware = string.Join(", ", new[] { info.Hardware?.Cpu, info.Hardware?.Gpu }.OfType<string>());
        // Only when the driver is the reason: the CPU was read, but not its temperature.
        if (!info.SafeMode && analysis.Summary is { CpuTemperature: null, CpuLoad: not null })
        {
            hardware += (hardware.Length > 0 ? ". " : "")
                + "A temperatura do processador precisa do driver PawnIO, que é opcional.";
        }

        html.Append("<footer>");
        if (hardware.Length > 0) html.Append($"<p>{Escape(hardware)}</p>");
        html.Append($"<p>Os quadros desta sessão são apagados em {Day(info.StartedAt + SessionLimits.RawDataRetention)}. ")
            .Append("O resumo fica guardado.</p>")
            .Append("<p>Este arquivo funciona sem internet e não sai do seu computador.</p></footer>");
    }

    private static Stream Open(string name) =>
        typeof(HtmlReportGenerator).Assembly.GetManifestResourceStream(name)
        ?? throw new InvalidOperationException($"Missing resource {name}.");

    private static string Asset(string name)
    {
        using var reader = new StreamReader(Open(name));
        return reader.ReadToEnd().ReplaceLineEndings("\n");
    }
}
