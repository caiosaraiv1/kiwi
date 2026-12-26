namespace Kiwi.Report;

/// <summary>A vertical axis: gridlines evenly spaced, with some room above the last one.</summary>
/// <param name="Grid">From the bottom, which is the minimum.</param>
internal sealed record Axis(double[] Grid, double Maximum)
{
    public double Minimum => Grid[0];

    private static readonly double[] Steps =
        [5, 10, 15, 20, 25, 30, 40, 50, 60, 80, 100, 120, 150, 200, 250, 300, 400, 500, 600, 800, 1000, 2000, 5000];

    /// <summary>Four gridlines that hold the values from <paramref name="low"/> to <paramref name="high"/>.</summary>
    public static Axis Fps(double low, double high)
    {
        // In the design, the room above the last line is 57px for each 74.3px between lines.
        const double top = 3 + 57 / 74.333;
        foreach (var step in Steps)
        {
            var bottom = Math.Floor(low / step) * step;
            if (bottom + top * step >= high)
                return new Axis([bottom, bottom + step, bottom + 2 * step, bottom + 3 * step], bottom + top * step);
        }

        return new Axis([0, high / 3, high * 2 / 3, high], high * top / 3);
    }

    /// <summary>Three gridlines, with a quarter of a step above the last one.</summary>
    public static Axis Of(double bottom, double step) =>
        new([bottom, bottom + step, bottom + 2 * step], bottom + 2.25 * step);
}
