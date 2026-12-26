using System.Text;
using static Kiwi.Report.Format;

namespace Kiwi.Report;

/// <summary>
/// The mark and the slice of the session, drawn as in the Penpot file. A kiwi keeps its colors in both themes.
/// </summary>
internal static class KiwiArt
{
    private const string Skin = "#6E4A26", Flesh = "#8DBB3A", Ray = "#B5D66E", Core = "#F4F3D9", Seed = "#1A1C16";

    public const int Rays = 48;
    // Stutters closer than this would draw one seed over another: about the width of a seed.
    private const double SeedGap = 7;

    public static string Mark()
    {
        var svg = new StringBuilder("<svg width=\"24\" height=\"24\" viewBox=\"0 0 24 24\" aria-hidden=\"true\">");
        Circle(svg, 12, 12, Skin);
        Circle(svg, 12, 10.5, Flesh);
        Circle(svg, 12, 4, Core);
        for (var i = 0; i < 6; i++)
        {
            var (x, y) = At(12, 6.6, i * 60);
            svg.Append($"<ellipse cx=\"{Css(x)}\" cy=\"{Css(y)}\" rx=\".85\" ry=\"1.4\" fill=\"{Seed}\" "
                + $"transform=\"rotate({i * 60} {Css(x)} {Css(y)})\"/>");
        }

        return svg.Append("</svg>").ToString();
    }

    /// <summary>One turn is the active time. Rays shorten when the FPS falls, and seeds are stutters.</summary>
    /// <param name="fps">FPS of each of <see cref="Rays"/> or fewer equal parts, empty where there were no frames.</param>
    /// <param name="stutters">Where each stutter is, as a share (0 to 1) of the active time.</param>
    public static string Slice(
        FpsBucket[] fps, IReadOnlyList<double> stutters, TimeSpan active, out bool oneSeedPerStutter)
    {
        var svg = new StringBuilder("<svg viewBox=\"0 0 336 336\" role=\"img\" aria-label=\"")
            .Append($"Fatia da sessão: {Duration(active)} de jogo ativo e {Count(stutters.Count)}.\">");
        Circle(svg, 168, 134, Skin, 168);
        Circle(svg, 168, 128, Flesh, 168);

        var values = fps.Where(b => b.Frames > 0).Select(b => b.Mean).Order().ToArray();
        // Not the maximum: one menu at hundreds of FPS would make every other ray short.
        var peak = values.Length == 0 ? 0 : values[(int)(0.95 * (values.Length - 1))];
        svg.Append($"<path stroke=\"{Ray}\" stroke-width=\"3\" d=\"");
        for (var i = 0; i < fps.Length; i++)
        {
            if (fps[i].Frames == 0) continue;
            var angle = (i + 0.5) * 360 / fps.Length;
            var length = 54 + 66 * Math.Clamp((fps[i].Mean / peak - 0.7) / 0.3, 0, 1);
            var (x1, y1) = At(168, 44, angle);
            var (x2, y2) = At(168, length, angle);
            svg.Append($"M{Css(x1)} {Css(y1)}L{Css(x2)} {Css(y2)}");
        }

        svg.Append("\"/>");
        Circle(svg, 168, 38, Core, 168);

        // Stutters too close to tell apart share a seed, and the caption must not promise one each.
        var angles = new List<double>();
        foreach (var share in stutters)
        {
            if (angles.Count == 0 || share * 360 - angles[^1] >= SeedGap) angles.Add(share * 360);
        }

        oneSeedPerStutter = angles.Count == stutters.Count;
        foreach (var angle in angles)
        {
            var (x, y) = At(168, 66, angle);
            svg.Append($"<ellipse class=\"seed\" cx=\"{Css(x)}\" cy=\"{Css(y)}\" rx=\"4.2\" ry=\"8\" fill=\"{Seed}\" "
                + $"transform=\"rotate({Css(angle)} {Css(x)} {Css(y)})\"/>");
        }

        var quarter = active.TotalMinutes / 4;
        svg.Append("<g aria-hidden=\"true\"><text x=\"168\" y=\"17\" text-anchor=\"middle\">0 min</text>")
            .Append($"<text x=\"316\" y=\"172\">{Integer(quarter)}</text>")
            .Append($"<text x=\"168\" y=\"325\" text-anchor=\"middle\">{Integer(2 * quarter)}</text>")
            .Append($"<text x=\"4\" y=\"172\">{Integer(3 * quarter)}</text></g>");
        return svg.Append("</svg>").ToString();
    }

    private static string Count(int stutters) => stutters switch
    {
        0 => "nenhuma travadinha",
        1 => "1 travadinha",
        _ => $"{Integer(stutters)} travadinhas",
    };

    // The slice is centered at (168, 168) of its view box, and angles start at the top.
    private static (double X, double Y) At(double center, double radius, double degrees)
    {
        var (sin, cos) = Math.SinCos(degrees * Math.PI / 180);
        return (center + radius * sin, center - radius * cos);
    }

    private static void Circle(StringBuilder svg, double center, double radius, string color, double? y = null) =>
        svg.Append($"<circle cx=\"{Css(center)}\" cy=\"{Css(y ?? center)}\" r=\"{Css(radius)}\" fill=\"{color}\"/>");
}
