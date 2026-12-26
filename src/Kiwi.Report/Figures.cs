using Kiwi.Core.Models;
using static Kiwi.Report.Format;

namespace Kiwi.Report;

internal enum Direction { Up, Down, Same }

/// <param name="Text">Such as "Antes 61, melhorou".</param>
internal sealed record Change(Direction Direction, string Text);

internal sealed record Figure(string Name, string Value, string Hint, Change? Change);

/// <summary>The four figures of the session, each compared with the previous one if there is one.</summary>
internal static class Figures
{
    public static IReadOnlyList<Figure> Of(SessionAnalysis analysis)
    {
        var summary = analysis.Summary;
        var previous = analysis.Comparison?.Previous;
        var frames = summary.FrameCount > 0;

        Figure Make(
            string name, string hint, Func<SessionSummary, double> value, Func<double, string> show,
            bool higherIsBetter, bool comparable = true)
        {
            if (!frames) return new Figure(name, "—", hint, null);

            var change = previous is null ? null
                : Compare(value(previous), value(summary), show, higherIsBetter, comparable);
            return new Figure(name, show(value(summary)), hint, change);
        }

        // The share below the target means nothing against that of another target.
        var sameTarget = previous?.Info.TargetFps == summary.Info.TargetFps;

        return
        [
            Make("FPS médio", $"Meta de {Integer(summary.Info.TargetFps)} FPS", s => s.AverageFps, Integer, true),
            Make("1% low", "Média do 1% de quadros mais lentos", s => s.OnePercentLowFps, Integer, true),
            Make("Abaixo da meta", "Do tempo de jogo ativo", s => s.PercentBelowTarget, Percent, false, sameTarget),
            Make("Travadinhas", "Na sessão inteira", s => s.StutterCount, Integer, false),
        ];
    }

    /// <summary>Values that look the same are the same: the direction is that of what is shown.</summary>
    private static Change Compare(
        double before, double now, Func<double, string> show, bool higherIsBetter, bool comparable)
    {
        var shown = show(before);
        var difference = Shown(show(now)) - Shown(shown);
        var direction = difference > 0 ? Direction.Up : difference < 0 ? Direction.Down : Direction.Same;
        if (!comparable) return new Change(Direction.Same, $"Antes {shown}, com outra meta");

        var verdict = direction == Direction.Same ? "igual"
            : (direction == Direction.Up) == higherIsBetter ? "melhorou" : "piorou";
        return new Change(direction, $"Antes {shown}, {verdict}");
    }

    private static double Shown(string text) => text == "<1%"
        ? 0.5
        : double.Parse(
            text.TrimEnd('%').Replace(".", ""), System.Globalization.CultureInfo.InvariantCulture);
}
