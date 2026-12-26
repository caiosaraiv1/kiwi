using System.Runtime.CompilerServices;
using Kiwi.Core.Contracts;
using Kiwi.Core.Models;

namespace Kiwi.Detection;

/// <summary>
/// Finds games by polling: processes every two seconds, the foreground window four times a second.
/// Only one <see cref="WatchAsync"/> at a time.
/// </summary>
public sealed class GameDetector : IGameDetector
{
    private static readonly TimeSpan FocusInterval = TimeSpan.FromMilliseconds(250);
    private const int TicksPerScan = 8;

    private readonly GameWatcher _watcher;

    public GameDetector(IGameSettingsStore settings)
    {
        var library = new GameLibrary(
            new WindowsRegistry(),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            [.. DriveInfo.GetDrives().Where(drive => drive.DriveType == DriveType.Fixed).Select(drive => drive.Name)]);
        _watcher = new GameWatcher(new WindowsSystem(), library.Load, settings, TimeProvider.System);
    }

    internal GameDetector(GameWatcher watcher) => _watcher = watcher;

    public async IAsyncEnumerable<GameEvent> WatchAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        _watcher.Reset();
        using var timer = new PeriodicTimer(FocusInterval);
        var events = new List<GameEvent>();
        for (var tick = 0; !cancellationToken.IsCancellationRequested; tick = (tick + 1) % TicksPerScan)
        {
            if (tick == 0)
            {
                _watcher.Scan(events);
            }
            else
            {
                _watcher.UpdateFocus(events);
            }

            foreach (var gameEvent in events)
            {
                yield return gameEvent;
            }

            events.Clear();

            try
            {
                await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                yield break;
            }
        }
    }

    public Game? GetForegroundApp() => _watcher.GetForegroundApp();

    public bool IsOnline(Game game) => OnlineGames.Contains(game.ExecutablePath);
}
