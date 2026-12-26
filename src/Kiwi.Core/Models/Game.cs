namespace Kiwi.Core.Models;

/// <summary>A game, identified by its executable path.</summary>
public sealed record Game(string ExecutablePath, string Name)
{
    // Windows paths ignore case, and the sources of game lists disagree about it.
    public bool Equals(Game? other) =>
        other is not null && string.Equals(ExecutablePath, other.ExecutablePath, StringComparison.OrdinalIgnoreCase);

    public override int GetHashCode() => StringComparer.OrdinalIgnoreCase.GetHashCode(ExecutablePath);
}

/// <param name="IsOnline">Known online game. The app measures it only if the user enabled it, and always in safe mode.</param>
public sealed record RunningGame(Game Game, int ProcessId, bool IsOnline);

public enum DetectionRule
{
    /// <summary>Let the automatic layers decide.</summary>
    Automatic,
    Include,
    Ignore,
}

/// <summary>A game with its choices, as listed in the settings window.</summary>
public sealed record SavedGame(Game Game, GameSettings Settings);

/// <summary>What the user chose for one game. A game without choices uses <see cref="Default"/>.</summary>
public sealed record GameSettings(DetectionRule Rule, double TargetFps, bool OnlineEnabled)
{
    public static GameSettings Default { get; } = new(DetectionRule.Automatic, SessionLimits.DefaultTargetFps, OnlineEnabled: false);
}
