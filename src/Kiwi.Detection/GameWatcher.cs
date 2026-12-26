using Kiwi.Core.Contracts;
using Kiwi.Core.Models;

namespace Kiwi.Detection;

/// <summary>
/// The detection itself, advanced by its caller: <see cref="Scan"/> looks for games opening and closing,
/// <see cref="UpdateFocus"/> only follows the foreground window.
/// A session belongs to one process, and there is one session per executable at a time: a game that
/// restarts itself is reported as closed and then started again.
/// </summary>
internal sealed class GameWatcher(ISystem system, Func<GameList> loadGames, IGameSettingsStore settings, TimeProvider time)
{
    // Windows adds a game to its list some time after the first launch.
    private static readonly TimeSpan ListLifetime = TimeSpan.FromSeconds(30);

    private readonly Dictionary<int, TrackedProcess> _processes = [];
    private readonly Dictionary<string, Session> _sessions = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<ProcessEntry> _entries = [];
    private readonly List<TrackedProcess> _added = [];
    private readonly HashSet<int> _windowed = [];
    private GameList? _games;
    private long _loadedAt;
    private int _scan;
    private volatile int _lastAppId;

    public void Reset()
    {
        _processes.Clear();
        _sessions.Clear();
        _games = null;
    }

    public void Scan(List<GameEvent> events)
    {
        if (_games is null || time.GetElapsedTime(_loadedAt) >= ListLifetime)
        {
            _games = loadGames();
            _loadedAt = time.GetTimestamp();
        }

        ReadProcesses();
        EndSessions(events);
        UpdateFocus(events);

        // Windowed processes first: of several processes of one executable, the one with a window is the game.
        system.GetWindowProcesses(_windowed);
        foreach (var id in _windowed)
        {
            if (_processes.TryGetValue(id, out var process))
            {
                TryStart(process, hasWindow: true, events);
            }
        }

        // A process without a window can only be the user's Include, checked once when it appears.
        foreach (var process in _added)
        {
            if (!_windowed.Contains(process.Id))
            {
                TryStart(process, hasWindow: false, events);
            }
        }
    }

    public void UpdateFocus(List<GameEvent> events)
    {
        var foreground = system.GetForegroundProcess();
        RememberApp(foreground);
        if (_sessions.Count == 0)
        {
            return;
        }

        // Losses first, so that two games are never in the foreground at once.
        foreach (var session in _sessions.Values)
        {
            if (session.IsForeground && !IsInForeground(session, foreground))
            {
                session.IsForeground = false;
                events.Add(new GameFocusChanged(session.Game, false));
            }
        }

        foreach (var session in _sessions.Values)
        {
            if (!session.IsForeground && IsInForeground(session, foreground))
            {
                session.IsForeground = true;
                events.Add(new GameFocusChanged(session.Game, true));
            }
        }
    }

    public Game? GetForegroundApp()
    {
        var id = system.GetForegroundProcess();
        var path = id == 0 || id == system.CurrentProcessId ? null : system.GetProcessPath(id);
        // An app that cannot be read is not replaced by another: the user would include the wrong one.
        if (id == 0 || id == system.CurrentProcessId || (path is not null && IsShell(path)))
        {
            // Opening the tray menu brings the taskbar or the app itself to the foreground.
            id = _lastAppId;
            path = id == 0 ? null : system.GetProcessPath(id);
        }

        return path is null ? null : new Game(path, NameOf(path, _games ?? loadGames()));
    }

    private void RememberApp(int id)
    {
        if (id != 0 && id != system.CurrentProcessId && _processes.TryGetValue(id, out var process) && !IsShell(process.Name))
        {
            _lastAppId = id;
        }
    }

    private static bool IsShell(string path) =>
        Path.GetFileName(path).Equals("explorer.exe", StringComparison.OrdinalIgnoreCase);

    private void ReadProcesses()
    {
        _scan++;
        _added.Clear();
        system.GetProcesses(_entries);
        foreach (var entry in _entries)
        {
            // A reused id shows up with another name or another parent.
            if (!_processes.TryGetValue(entry.Id, out var process)
                || process.Name != entry.Name || process.ParentId != entry.ParentId)
            {
                process = new TrackedProcess(entry);
                _processes[entry.Id] = process;
                _added.Add(process);
            }

            process.SeenInScan = _scan;
        }

        // Removing during enumeration is allowed for Dictionary.
        foreach (var (id, process) in _processes)
        {
            if (process.SeenInScan != _scan)
            {
                _processes.Remove(id);
            }
        }
    }

    private void EndSessions(List<GameEvent> events)
    {
        foreach (var (path, session) in _sessions)
        {
            var alive = _processes.TryGetValue(session.Process.Id, out var process) && process == session.Process;
            // Ignoring ends the session, so that a later Include reports the game again.
            if (!alive || settings.Get(session.Game.Game).Rule == DetectionRule.Ignore)
            {
                _sessions.Remove(path);
                events.Add(new GameExited(session.Game));
            }
        }
    }

    private void TryStart(TrackedProcess process, bool hasWindow, List<GameEvent> events)
    {
        if (process.Id == system.CurrentProcessId || process.Id == 0)
        {
            return;
        }

        process.Path ??= system.GetProcessPath(process.Id);
        if (process.Path is not { } path || _sessions.ContainsKey(path))
        {
            return;
        }

        // The store finds games by path alone; the friendly name is read only for games.
        var rule = settings.Get(new Game(path, process.Name)).Rule;
        var isGame = rule == DetectionRule.Include
            || (rule == DetectionRule.Automatic && hasWindow && !NonGames.Contains(process.Name) && _games!.Contains(path));
        if (!isGame)
        {
            return;
        }

        var game = new RunningGame(new Game(path, NameOf(path, _games!)), process.Id, OnlineGames.Contains(path));
        var session = new Session(game, process);
        _sessions.Add(path, session);
        session.IsForeground = IsInForeground(session, system.GetForegroundProcess());
        events.Add(new GameStarted(game));
        events.Add(new GameFocusChanged(game, session.IsForeground));
    }

    private bool IsInForeground(Session session, int foreground)
    {
        if (!_processes.TryGetValue(foreground, out var process))
        {
            return false;
        }

        process.Path ??= system.GetProcessPath(foreground);
        if (process.Path is not { } path)
        {
            return false;
        }

        var gamePath = session.Game.Game.ExecutablePath;
        if (path.Equals(gamePath, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        // A child of the game, from the game's own folder, may own the window. A child that is a game
        // on its own, or something else the game opened (a browser), does not count.
        var folder = Path.GetDirectoryName(gamePath) + Path.DirectorySeparatorChar;
        if (_sessions.ContainsKey(path) || !path.StartsWith(folder, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        // The limit guards against a cycle of reused parent ids.
        for (var depth = 0; depth < 8 && _processes.TryGetValue(process.ParentId, out process); depth++)
        {
            if (process == session.Process)
            {
                return true;
            }
        }

        return false;
    }

    private string NameOf(string path, GameList games)
    {
        if (games.NameOf(path) is { } title)
        {
            return title;
        }

        var file = Path.GetFileNameWithoutExtension(path);
        // Minecraft Java runs on a Java runtime.
        if (file.Equals("javaw", StringComparison.OrdinalIgnoreCase)
            && (path.Contains("minecraft", StringComparison.OrdinalIgnoreCase)
                // The package of the Minecraft Launcher from the Microsoft Store.
                || path.Contains("Microsoft.4297127D64EC6_", StringComparison.OrdinalIgnoreCase)))
        {
            return "Minecraft";
        }

        var product = system.GetProductName(path)?.Trim();
        return string.IsNullOrEmpty(product) || IsEngineName(product) ? file : product;
    }

    // Some games ship with the version information of their engine or of Windows.
    private static bool IsEngineName(string product) =>
        product.StartsWith("Unreal", StringComparison.OrdinalIgnoreCase)
        || product.StartsWith("BootstrapPackagedGame", StringComparison.OrdinalIgnoreCase)
        || product.StartsWith("Unity", StringComparison.OrdinalIgnoreCase)
        || product.StartsWith("OpenJDK", StringComparison.OrdinalIgnoreCase)
        || product.StartsWith("Java", StringComparison.OrdinalIgnoreCase)
        || product.Contains("Operating System", StringComparison.OrdinalIgnoreCase);

    private sealed class TrackedProcess(ProcessEntry entry)
    {
        public int Id => entry.Id;

        public int ParentId => entry.ParentId;

        public string Name => entry.Name;

        public string? Path { get; set; }

        public int SeenInScan { get; set; }
    }

    private sealed class Session(RunningGame game, TrackedProcess process)
    {
        public RunningGame Game => game;

        public TrackedProcess Process => process;

        public bool IsForeground { get; set; }
    }
}
