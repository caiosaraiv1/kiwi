using System.Globalization;
using Kiwi.Core.Models;

namespace Kiwi.App.Monitoring;

/// <summary>The names of the reports, such as "2026-12-24 20h14 Red Dead Redemption 2.html".</summary>
internal static class ReportFiles
{
    private const int MaxNameLength = 80;

    // Only files named by Kiwi, so that sorting by name is sorting by the start of the session.
    private const string Pattern = "????-??-?? ??h?? *.html";

    /// <summary>A path in the folder that no file uses yet.</summary>
    public static string NewPath(string folder, SessionInfo info)
    {
        var name = info.StartedAt.ToString("yyyy-MM-dd HH'h'mm", CultureInfo.InvariantCulture)
            + " " + Sanitize(info.Game.Name);
        var path = Path.Combine(folder, name + ".html");
        for (var n = 2; File.Exists(path); n++) path = Path.Combine(folder, $"{name} ({n}).html");
        return path;
    }

    public static string? Newest(string folder)
    {
        try
        {
            return Directory.EnumerateFiles(folder, Pattern).Max(StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    // Reserved device names need no care: the date in front means the file is never called just "CON".
    private static string Sanitize(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var clean = string.Join(' ', new string([.. name.Select(c => invalid.Contains(c) ? ' ' : c)])
            .Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (clean.Length > MaxNameLength)
        {
            // Never half of a surrogate pair.
            var length = char.IsHighSurrogate(clean[MaxNameLength - 1]) ? MaxNameLength - 1 : MaxNameLength;
            clean = clean[..length];
        }

        clean = clean.TrimEnd('.', ' ');
        return clean.Length > 0 ? clean : "Jogo";
    }
}
