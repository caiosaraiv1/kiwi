using System.Text;
using System.Text.Json;
using Kiwi.Core.Models;
using static Kiwi.Report.Format;

namespace Kiwi.Report;

/// <param name="Name">As said by the pointer's label; "" for a value without one, null to stay silent.</param>
/// <param name="Hidden">Not drawn as a line: an edge of the band.</param>
internal sealed record Series(
    string Color, string? Name, double?[] Values, int Decimals, string Unit, bool Hidden = false);

/// <param name="X">Active minutes, shared by all series.</param>
/// <param name="Legend">Series name and figure, per color. The FPS chart explains its band instead.</param>
internal sealed record Chart(
    string Id, string Title, string? Comment, string Description, Axis Axis, string[] AxisNames,
    double[] X, Series[] Series, (string Color, string Name, string Value)[] Legend, double? Target = null);

/// <summary>The charts: their HTML, readable without scripts, and the data for uPlot.</summary>
internal static class Charts
{
    private const string Gpu = "Placa de vídeo", Cpu = "Processador";

    public static List<Chart> Of(SessionData session, SessionAnalysis analysis, ActiveTimeline timeline)
    {
        var summary = analysis.Summary;
        var charts = new List<Chart>();
        var buckets = Downsampling.Fps(session.Frames, timeline, Downsampling.FpsBuckets);
        if (buckets.Any(b => b.Frames > 0)) charts.Add(Fps(analysis, buckets, timeline.Total));

        var samples = Downsampling.Sensors(session.Sensors, timeline);
        var size = Math.Max(1, (int)Math.Ceiling(samples.Count / (double)Downsampling.SensorPoints));
        var x = Enumerable.Range(0, (samples.Count + size - 1) / size)
            .Select(i => (samples[i * size].Active
                + samples[Math.Min(samples.Count, (i + 1) * size) - 1].Active).TotalMinutes / 2)
            .ToArray();

        void Sensor(
            string id, string title, string? comment, string figure, int figureDecimals, string unit, double scale,
            bool maximum, int decimals, Func<double, (Axis, string[])> axis,
            params (string Color, string Name, Func<SensorReadings, float?> Sensor, SensorStats? Stats)[] lines)
        {
            var series = new List<Series>();
            var legend = new List<(string, string, string)>();
            var highest = 0.0;

            foreach (var (color, name, sensor, stats) in lines)
            {
                var values = Downsampling.Reduce(samples, size, sensor, maximum);
                if (values.All(v => v is null)) continue;

                for (var i = 0; i < values.Length; i++) values[i] /= scale;
                highest = Math.Max(highest, values.Max() ?? 0);
                series.Add(new Series(color, name.ToLowerInvariant(), values, decimals, unit));
                if (stats is null) continue;

                var value = (maximum ? stats.Maximum : stats.Average) / scale;
                var shown = Number(value, figureDecimals) + unit;
                legend.Add((color, name, $"{figure} {shown}"));
            }

            if (series.Count == 0) return;

            var (vertical, names) = axis(highest);
            var said = string.Join(", ", legend.Select(l => $"{l.Item2.ToLowerInvariant()} com {l.Item3}"));
            charts.Add(new Chart(
                id, title, comment,
                $"Gráfico de {char.ToLowerInvariant(title[0])}{title[1..]} ao longo de {Duration(timeline.Total)} de jogo ativo: {said}.",
                vertical, names, x, [.. series], [.. legend]));
        }

        Sensor(
            "uso", "Uso", Narrative.LoadComment(samples), "média", 0, "%", 1, maximum: false, 0,
            _ => (Axis.Of(0, 50), ["0%", "50%", "100%"]),
            ("gpu", Gpu, r => r.GpuLoad, summary.GpuLoad), ("cpu", Cpu, r => r.CpuLoad, summary.CpuLoad));
        Sensor(
            "temperatura", "Temperatura", Narrative.TemperatureComment(summary), "máxima", 0, " °C", 1,
            maximum: true, 0, highest => TemperatureAxis(samples, highest),
            ("gpu", Gpu, r => r.GpuTemperature, summary.GpuTemperature),
            ("cpu", Cpu, r => r.CpuTemperature, summary.CpuTemperature));
        Sensor(
            "clock", "Clock", Narrative.ClockComment(samples, summary.Info.SafeMode), "média", 2, " GHz", 1000,
            maximum: false, 2,
            highest => highest <= 5.6 ? (Axis.Of(0, 2.5), ["0", "2,5", "5 GHz"])
                : highest <= 6.7 ? (Axis.Of(0, 3), ["0", "3", "6 GHz"])
                : (Axis.Of(0, 4), ["0", "4", "8 GHz"]),
            ("gpu", Gpu, r => r.GpuClock, summary.GpuClock), ("cpu", Cpu, r => r.CpuClock, summary.CpuClock));
        // The whole computer, so neither color of a part.
        var total = samples.Max(s => s.Readings.MemoryTotal);
        Sensor(
            "memoria", "Memória RAM", Narrative.MemoryComment(summary, total), "máxima", 1, " GB", 1024,
            maximum: true, 1, highest => MemoryAxis(total / 1024 ?? highest),
            ("ink2", "Computador", r => r.MemoryUsed, summary.MemoryUsed));
        return charts;
    }

    // Up to the memory of the computer, so that the height of the line shows how full it was.
    private static (Axis, string[]) MemoryAxis(double total)
    {
        var top = Math.Max(1, Math.Ceiling(total));
        return (Axis.Of(0, top / 2), ["0", Number(top / 2, top % 2 == 0 ? 0 : 1), $"{Integer(top)} GB"]);
    }

    private static (Axis, string[]) TemperatureAxis(
        List<(TimeSpan Active, SensorReadings Readings)> samples, double highest)
    {
        var cold = samples.Any(s => s.Readings.GpuTemperature < 30 || s.Readings.CpuTemperature < 30);
        var (bottom, step) = cold ? (0, 50) : highest <= 97 ? (30, 30) : (30, 45);
        return (Axis.Of(bottom, step), [$"{bottom} °C", $"{bottom + step} °C", $"{bottom + 2 * step} °C"]);
    }

    private static Chart Fps(SessionAnalysis analysis, FpsBucket[] buckets, TimeSpan active)
    {
        var target = analysis.Summary.Info.TargetFps;
        var x = Enumerable.Range(0, buckets.Length)
            .Select(i => (i + 0.5) * active.TotalMinutes / buckets.Length).ToArray();
        double?[] Values(Func<FpsBucket, double> value) =>
            buckets.Select(b => b.Frames == 0 ? (double?)null : Math.Round(value(b), 1)).ToArray();

        var full = buckets.Where(b => b.Frames > 0).ToArray();
        var lowest = full.Select(b => b.Lowest).Order().ElementAt((int)(0.01 * (full.Length - 1)));
        var highest = full.Select(b => b.Mean).Order().ElementAt((int)Math.Ceiling(0.995 * (full.Length - 1)));
        var axis = Axis.Fps(Math.Min(lowest, target), Math.Max(highest, target));

        var description = $"Gráfico de FPS ao longo de {Duration(active)} de jogo ativo. Média de "
            + $"{Integer(analysis.Summary.AverageFps)} FPS, meta de {Integer(target)}.";
        return new Chart(
            "fps", "FPS", Narrative.FpsComment(analysis), description, axis,
            [.. axis.Grid.Select(v => Integer(v))], x,
            [
                new Series("kiwi", "", Values(b => b.Mean), 0, " FPS"),
                new Series("kiwi", null, Values(b => b.Highest), 0, "", Hidden: true),
                new Series("kiwi", null, Values(b => b.Lowest), 0, "", Hidden: true),
            ],
            [], target);
    }

    /// <param name="worst">The worst stretch in active minutes.</param>
    public static void WriteHtml(
        StringBuilder html, Chart chart, double minutes, (double From, double To)? worst)
    {
        // Heights of the design: the FPS plot is taller, with room for the name of the worst stretch.
        var height = chart.Id == "fps" ? 280 : 180;
        double Y(double value) =>
            height * (chart.Axis.Maximum - value) / (chart.Axis.Maximum - chart.Axis.Minimum);
        static string Across(double share, double offset = 0) =>
            $"calc((100% - 50px) * {share.ToString("0.#####", System.Globalization.CultureInfo.InvariantCulture)} + {Css(offset)}px)";

        html.Append($"<section class=\"chart\" aria-labelledby=\"t-{chart.Id}\"><div class=\"chart-head\"><div>")
            .Append($"<h3 id=\"t-{chart.Id}\">{chart.Title}</h3>");
        if (chart.Comment is not null) html.Append($"<p class=\"muted\">{Escape(chart.Comment)}</p>");
        html.Append("</div><ul class=\"legend small muted\">");
        if (chart.Id == "fps")
            html.Append("<li><span class=\"swatch band\"></span>Do menor ao maior FPS de cada momento</li>");
        foreach (var (color, name, value) in chart.Legend)
        {
            html.Append($"<li><span class=\"swatch\" style=\"background:var(--{color})\"></span>{name} ")
                .Append($"<strong>{value}</strong></li>");
        }

        html.Append($"</ul></div><div class=\"area\" style=\"height:{height + 36}px\">");
        if (worst is { } stretch)
        {
            var (from, to) = (stretch.From / minutes, stretch.To / minutes);
            html.Append($"<div class=\"shade\" style=\"left:{Across(from)};width:{Across(to - from)};height:{height}px\"></div>");
            if (chart.Id == "fps")
            {
                // Near the right edge the name is aligned with the end of the stretch.
                var place = from > 0.9 ? $"right:calc(100% - {Across(to)})" : $"left:{Across(from, 8)}";
                html.Append($"<span style=\"{place};top:2px\">Pior trecho</span>");
            }
        }

        for (var i = 0; i < chart.Axis.Grid.Length; i++)
        {
            var y = Y(chart.Axis.Grid[i]);
            html.Append($"<div class=\"grid\" style=\"top:{Css(y)}px\"></div>")
                .Append($"<span class=\"y\" style=\"top:{Css(y - 8)}px\">{chart.AxisNames[i]}</span>");
        }

        html.Append($"<div class=\"plot\" data-chart=\"{chart.Id}\" style=\"height:{height}px\" tabindex=\"0\" ")
            .Append($"role=\"img\" aria-label=\"{Escape(chart.Description)} Use as setas para ler cada momento.\"></div>");
        if (chart.Target is { } target)
        {
            // On whole pixels, or the thin dashes blur and lose their color.
            var y = Math.Round(Y(target));
            html.Append($"<div class=\"goal\" style=\"top:{Css(y - 1)}px\"></div>")
                .Append($"<span class=\"goal-name\" style=\"top:{Css(y + 6)}px\">Meta {Integer(target)}</span>");
        }

        foreach (var (minute, name) in Ticks(minutes))
        {
            var share = minute / minutes;
            var place = minute == 0 ? "left:0"
                : share > 0.96 ? $"right:calc(100% - {Across(share)})"
                : $"left:{Across(share)};transform:translateX(-50%)";
            html.Append($"<span style=\"{place};top:{height + 12}px\">{name}</span>");
        }

        var top = chart.Id == "fps" ? 20 : 0;
        html.Append($"<div class=\"pointer\" hidden style=\"top:{top}px;height:{height - top}px\"></div>")
            .Append($"<div class=\"tip\" hidden aria-live=\"polite\" style=\"top:{height - 34}px\"></div>")
            .Append("</div></section>");
    }

    /// <summary>Round minutes, at most five of them.</summary>
    public static IEnumerable<(double Minute, string Name)> Ticks(double minutes)
    {
        double[] steps = [1, 2, 3, 4, 5, 6, 8, 10, 12, 15, 20, 24, 30, 45, 60, 90, 120, 180, 240, 360, 480, 720];
        var step = steps.FirstOrDefault(s => minutes / s <= 4.02, Math.Ceiling(minutes / 4));
        // A little over, so that 95.99 minutes still ends in 96.
        for (var i = 0; i * step <= minutes * 1.005; i++)
        {
            yield return (Math.Min(i * step, minutes), i == 0 ? "0 min" : Integer(i * step));
        }
    }

    public static string Json(IReadOnlyList<Chart> charts, double minutes)
    {
        using var buffer = new MemoryStream();
        // The default encoder escapes <, > and &, so nothing can close the script element.
        using (var json = new Utf8JsonWriter(buffer))
        {
            json.WriteStartObject();
            json.WriteNumber("minutes", minutes);
            json.WriteStartArray("charts");
            foreach (var chart in charts)
            {
                json.WriteStartObject();
                json.WriteString("id", chart.Id);
                json.WriteNumber("min", chart.Axis.Minimum);
                json.WriteNumber("max", chart.Axis.Maximum);
                json.WriteStartArray("x");
                foreach (var x in chart.X) json.WriteNumberValue(Math.Round(x, 4));
                json.WriteEndArray();
                json.WriteStartArray("series");
                foreach (var series in chart.Series)
                {
                    json.WriteStartObject();
                    json.WriteString("color", series.Color);
                    json.WriteString("name", series.Name);
                    json.WriteString("unit", series.Unit);
                    json.WriteNumber("decimals", series.Decimals);
                    json.WriteBoolean("hidden", series.Hidden);
                    json.WriteStartArray("y");
                    foreach (var y in series.Values)
                    {
                        if (y is { } value) json.WriteNumberValue(Math.Round(value, 3));
                        else json.WriteNullValue();
                    }

                    json.WriteEndArray();
                    json.WriteEndObject();
                }

                json.WriteEndArray();
                json.WriteEndObject();
            }

            json.WriteEndArray();
            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length);
    }
}
