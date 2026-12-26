using Kiwi.Core.Models;

namespace Kiwi.App;

/// <summary>What the interface needs from the session cycle. Safe to call from the UI thread: nothing here waits.</summary>
internal interface IMonitor
{
    MonitorState State { get; }

    /// <summary>Raised on any thread, after <see cref="State"/> changes.</summary>
    event Action? StateChanged;

    /// <summary>Something worth telling the user. Raised on any thread.</summary>
    event Action<Notice>? Notified;

    /// <summary>The newest report on disk, or null if there is none.</summary>
    string? LastReportPath { get; }

    /// <summary>Includes the app in the foreground from now on. Does nothing if it cannot be identified.</summary>
    void MonitorForegroundApp();

    /// <summary>
    /// Saves the choices of a game before returning, and then acts on them: a game that is now ignored, or an online one
    /// that was turned off, stops being measured and gets its report as if it had closed; an online game
    /// that is open and was enabled starts being measured. A new target only counts for later sessions.
    /// </summary>
    void Apply(Game game, GameSettings settings);
}

internal abstract record MonitorState
{
    /// <summary>No game is open.</summary>
    public sealed record Waiting : MonitorState;

    /// <param name="ActiveTime">Time in the foreground so far. Call it when showing it.</param>
    /// <param name="ChosenByUser">Measured because the user included it, not found automatically.</param>
    public sealed record Measuring(Game Game, Func<TimeSpan> ActiveTime, bool ChosenByUser) : MonitorState;

    /// <summary>An online game is open and the user has not enabled it.</summary>
    public sealed record OnlineDisabled(Game Game) : MonitorState;
}

/// <summary>A notification.</summary>
/// <param name="ReportPath">What a click opens, or null.</param>
internal sealed record Notice(string Title, string Text, string? ReportPath = null);
