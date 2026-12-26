using Kiwi.Core.Models;

namespace Kiwi.Core.Contracts;

public interface IGameDetector
{
    /// <summary>
    /// Reports games opening, closing and changing focus, until the token is cancelled, which ends the
    /// sequence normally. Games already open are reported first. Online games are reported even if the
    /// user has not enabled them: whether to measure is up to the caller.
    /// User choices apply to running apps too: one saved as <see cref="DetectionRule.Include"/> is
    /// reported as started within seconds. An ignored app is not reported; if it was already, its later
    /// events may or may not come, and the caller ends the session by itself.
    /// </summary>
    IAsyncEnumerable<GameEvent> WatchAsync(CancellationToken cancellationToken);

    /// <summary>The app in the foreground, game or not, or null if it cannot be identified. For "monitor the current app".</summary>
    Game? GetForegroundApp();

    /// <summary>Whether this is a known online game, running or not.</summary>
    bool IsOnline(Game game);
}

public abstract record GameEvent(RunningGame Game);

/// <summary>Always followed by a <see cref="GameFocusChanged"/> with the initial state.</summary>
public sealed record GameStarted(RunningGame Game) : GameEvent(Game);

public sealed record GameFocusChanged(RunningGame Game, bool IsForeground) : GameEvent(Game);

public sealed record GameExited(RunningGame Game) : GameEvent(Game);
