using Kiwi.Core.Models;

namespace Kiwi.App.Ui;

/// <summary>The three lists of the settings window.</summary>
internal sealed record GameSections(IReadOnlyList<SavedGame> Games, IReadOnlyList<SavedGame> Online, IReadOnlyList<SavedGame> Ignored)
{
    public bool IsEmpty => Games.Count + Online.Count + Ignored.Count == 0;

    public static GameSections From(IEnumerable<SavedGame> saved, Func<Game, bool> isOnline)
    {
        List<SavedGame> games = [], online = [], ignored = [];
        foreach (var entry in saved)
        {
            var section = entry.Settings.Rule == DetectionRule.Ignore ? ignored : isOnline(entry.Game) ? online : games;
            section.Add(entry);
        }

        return new(games, online, ignored);
    }
}

/// <summary>Limits of the FPS target fields.</summary>
internal static class FpsTarget
{
    public const int Minimum = 20;
    public const int Maximum = 500;
    public const int Step = 5;

    /// <summary>The next multiple of the step, so that 144 goes to 145 or 140.</summary>
    public static int Up(int value) => Math.Clamp((value / Step + 1) * Step, Minimum, Maximum);

    public static int Down(int value) => Math.Clamp((value + Step - 1) / Step * Step - Step, Minimum, Maximum);

    /// <summary>What was typed, within the limits, or null if it is not a number. "120" and "120 FPS" are accepted.</summary>
    public static int? Parse(string text)
    {
        var number = text.Trim();
        if (number.EndsWith("FPS", StringComparison.OrdinalIgnoreCase))
        {
            number = number[..^3].TrimEnd();
        }

        return number.Length > 0 && number.All(char.IsAsciiDigit)
            ? int.TryParse(number, out var value) ? Math.Clamp(value, Minimum, Maximum) : Maximum
            : null;
    }
}
