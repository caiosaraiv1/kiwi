using Kiwi.Core.Contracts;
using Kiwi.Core.Models;

namespace Kiwi.Detection.Tests;

internal sealed class FakeSystem : ISystem
{
    private readonly Dictionary<int, (ProcessEntry Entry, string? Path)> _processes = [];
    private readonly HashSet<int> _windows = [];

    public int CurrentProcessId => 4000;

    public int Foreground { get; set; }

    public Dictionary<string, string> ProductNames { get; } = [];

    public List<int> PathQueries { get; } = [];

    public void Start(int id, string path, bool window = true, int parent = 1)
    {
        _processes[id] = (new ProcessEntry(id, parent, Path.GetFileName(path)), path);
        if (window)
        {
            _windows.Add(id);
        }
    }

    public void ShowWindow(int id) => _windows.Add(id);

    public void Exit(int id)
    {
        _processes.Remove(id);
        _windows.Remove(id);
    }

    public void GetProcesses(List<ProcessEntry> processes)
    {
        processes.Clear();
        processes.AddRange(_processes.Values.Select(process => process.Entry));
    }

    public string? GetProcessPath(int processId)
    {
        PathQueries.Add(processId);
        return _processes.TryGetValue(processId, out var process) ? process.Path : null;
    }

    public void GetWindowProcesses(HashSet<int> processIds)
    {
        processIds.Clear();
        processIds.UnionWith(_windows);
    }

    public int GetForegroundProcess() => Foreground;

    public string? GetProductName(string path) => ProductNames.GetValueOrDefault(path);
}

internal sealed class FakeSettings : IGameSettingsStore
{
    private readonly Dictionary<Game, GameSettings> _settings = [];

    public void SetRule(string path, DetectionRule rule) =>
        Save(new Game(path, "any"), GameSettings.Default with { Rule = rule });

    public GameSettings Get(Game game) => _settings.GetValueOrDefault(game, GameSettings.Default);

    public void Save(Game game, GameSettings settings) => _settings[game] = settings;

    public IReadOnlyList<SavedGame> GetAll() => [.. _settings.Select(pair => new SavedGame(pair.Key, pair.Value))];

    public double DefaultTargetFps { get; set; } = GameSettings.Default.TargetFps;
}

internal sealed class FakeRegistry : IRegistry
{
    private readonly Dictionary<string, Dictionary<string, string>> _keys = new(StringComparer.OrdinalIgnoreCase);

    public void Set(string key, string name, string value)
    {
        if (!_keys.TryGetValue(key, out var values))
        {
            _keys[key] = values = new(StringComparer.OrdinalIgnoreCase);
        }

        values[name] = value;
    }

    public IReadOnlyList<string> GetSubKeyNames(string key) =>
    [
        .. _keys.Keys
            .Where(candidate => candidate.StartsWith(key + @"\", StringComparison.OrdinalIgnoreCase))
            .Select(candidate => candidate[(key.Length + 1)..].Split('\\')[0])
            .Distinct(),
    ];

    public string? GetString(string key, string name) => _keys.GetValueOrDefault(key)?.GetValueOrDefault(name);
}

internal sealed class FakeTime : TimeProvider
{
    private long _timestamp;

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public override long GetTimestamp() => _timestamp;

    public void Advance(TimeSpan time) => _timestamp += time.Ticks;
}
