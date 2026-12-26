using System.Diagnostics;
using Kiwi.App.Monitoring;
using Kiwi.Core.Analysis;
using Kiwi.Core.Contracts;
using Kiwi.Core.Models;

namespace Kiwi.App.Tests;

/// <summary>A monitor on fakes, with its files in a temporary folder.</summary>
internal sealed class Rig : IAsyncDisposable
{
    public static readonly Game Hades = new(@"C:\Jogos\Hades II\Hades2.exe", "Hades II");
    public static readonly Game Rdr2 = new(@"C:\Jogos\RDR2\RDR2.exe", "Red Dead Redemption 2");

    private readonly CancellationTokenSource _exit = new();
    private readonly List<Notice> _notices = [];
    private Task? _running;

    public Rig()
    {
        Root = Path.Combine(Path.GetTempPath(), "kiwi-app-tests", Guid.NewGuid().ToString("N"));
        Reports = Path.Combine(Root, "Relatórios");
        Generator = new FakeReports(Store);
        Monitor = new GameMonitor(
            Detector, Capture, Sensors, Store, Settings, new SessionAnalyzer(), Generator, Reports, Time);
        Monitor.Notified += notice =>
        {
            lock (_notices) _notices.Add(notice);
        };
    }

    public string Root { get; }

    public string Reports { get; }

    public FakeTimeProvider Time { get; } = new();

    public FakeDetector Detector { get; } = new();

    public FakeCapture Capture { get; } = new();

    public FakeSensors Sensors { get; } = new();

    public FakeStore Store { get; } = new();

    public FakeSettings Settings { get; } = new();

    public FakeReports Generator { get; }

    public GameMonitor Monitor { get; }

    public Notice[] Notices
    {
        get
        {
            lock (_notices) return [.. _notices];
        }
    }

    public string[] ReportFilesOnDisk =>
        Directory.Exists(Reports) ? [.. Directory.GetFiles(Reports).Select(path => Path.GetFileName(path))] : [];

    public void Start() => _running = Monitor.RunAsync(_exit.Token);

    public async Task StopAsync()
    {
        _exit.Cancel();
        await _running!.WaitAsync(TimeSpan.FromSeconds(10));
    }

    /// <summary>Waits for work done on other threads. Nothing here depends on how long it takes.</summary>
    public static async Task Until(Func<bool> condition)
    {
        var waited = Stopwatch.StartNew();
        while (!condition())
        {
            Assert.True(waited.Elapsed < TimeSpan.FromSeconds(10), "Condition never met.");
            await Task.Delay(1);
        }
    }

    public async Task SendAsync(GameEvent gameEvent)
    {
        Detector.Send(gameEvent);
        await Until(() => Detector.Delivered);
    }

    public async Task<RunningGame> OpenAsync(Game game, bool online = false, int processId = 1)
    {
        var running = new RunningGame(game, processId, online);
        await SendAsync(new GameStarted(running));
        await SendAsync(new GameFocusChanged(running, true));
        return running;
    }

    /// <summary>Waits for the recording of the n-th capture to be under way.</summary>
    public async Task<FakeStream> RecordingAsync(int number = 1)
    {
        await Until(() => Capture.Streams.Length >= number && Store.Count("Begin") >= number && Time.HasTimer);
        return Capture.Streams[number - 1];
    }

    public async Task FramesAsync(FakeStream stream, params double[] seconds)
    {
        foreach (var second in seconds) stream.Send(TimeSpan.FromSeconds(second));
        await Until(() => stream.AllConsumed);
    }

    /// <summary>One sensor interval at a time, so that every sample is taken.</summary>
    public async Task TicksAsync(int count)
    {
        for (var i = 0; i < count; i++)
        {
            var reads = Sensors.Reads;
            Time.Advance(TimeSpan.FromSeconds(2));
            await Until(() => Sensors.Reads > reads && Time.HasTimer);
        }
    }

    public async ValueTask DisposeAsync()
    {
        Sensors.Gate.Set();
        if (_running is not null) await StopAsync();
        if (Directory.Exists(Root)) Directory.Delete(Root, recursive: true);
    }
}
