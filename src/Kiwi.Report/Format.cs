using System.Globalization;

namespace Kiwi.Report;

/// <summary>Portuguese by hand: with InvariantGlobalization there is no pt-BR culture.</summary>
internal static class Format
{
    private static readonly string[] Months =
    [
        "janeiro", "fevereiro", "março", "abril", "maio", "junho",
        "julho", "agosto", "setembro", "outubro", "novembro", "dezembro",
    ];

    public static string Number(double value, int decimals = 0) =>
        value.ToString("N" + decimals, CultureInfo.InvariantCulture)
            .Replace(',', ' ').Replace('.', ',').Replace(' ', '.');

    public static string Integer(double value) => Number(Math.Round(value, MidpointRounding.AwayFromZero));

    /// <summary>A share from 0 to 100. Something that happened is never shown as 0%.</summary>
    public static string Percent(double value) => value is > 0 and < 1 ? "<1%" : Integer(value) + "%";

    /// <summary>A number for CSS and SVG, with a point.</summary>
    public static string Css(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    public static string Day(DateTimeOffset date) => $"{date.Day} de {Months[date.Month - 1]}";

    public static string Time(DateTimeOffset date) => date.ToString("HH:mm", CultureInfo.InvariantCulture);

    public static string Duration(TimeSpan time)
    {
        if (time < TimeSpan.FromMinutes(1)) return $"{Integer(time.TotalSeconds)} s";

        var minutes = (int)Math.Round(time.TotalMinutes, MidpointRounding.AwayFromZero);
        return minutes < 60 ? $"{minutes} min"
            : minutes % 60 == 0 ? $"{minutes / 60} h"
            : $"{minutes / 60} h {minutes % 60} min";
    }

    public static string Minutes(TimeSpan time)
    {
        var minutes = Math.Max(1, (int)Math.Round(time.TotalMinutes, MidpointRounding.AwayFromZero));
        return minutes == 1 ? "1 minuto" : $"{minutes} minutos";
    }

    /// <summary>For text and attributes. Everything that comes from outside goes through here.</summary>
    public static string Escape(string text) => text
        .Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;")
        .Replace("\"", "&quot;").Replace("'", "&#39;");
}
