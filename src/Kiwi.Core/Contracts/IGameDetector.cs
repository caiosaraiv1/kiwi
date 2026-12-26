using Kiwi.Core.Models;

namespace Kiwi.Core.Contracts;

public interface IGameDetector
{
    /// <summary>
    /// Reports games opening, closing and changing focus, until the token is cancelled, which ends the
    /// sequence normally. Games already open are reported first. User choices are read again
    /// for each decision, so a change applies without restarting.
    /// </summary>
    IAsyncEnumerable<GameEvent> WatchAsync(CancellationToken cancellationToken);

    /// <summary>The app in the foreground, game or not, or null if it cannot be identified. For "monitor the current app".</summary>
    Game? GetForegroundApp();
}

public abstract record GameEvent(RunningGame Game);

/// <summary>Always followed by a <see cref="GameFocusChanged"/> with the initial state.</summary>
public sealed record GameStarted(RunningGame Game) : GameEvent(Game);

public sealed record GameFocusChanged(RunningGame Game, bool IsForeground) : GameEvent(Game);

public sealed record GameExited(RunningGame Game) : GameEvent(Game);
