using System.Runtime.CompilerServices;
using System.Threading.Channels;
using Kiwi.Core;
using Kiwi.Core.Contracts;
using Kiwi.Core.Models;

namespace Kiwi.App.Tests;

/// <summary>Time that only passes when a test says so.</summary>
internal sealed class FakeTimeProvider : TimeProvider
{
    private static readonly DateTimeOffset Start = new(2026, 12, 24, 20, 14, 0, TimeSpan.Zero);
    private readonly Lock _lock = new();
    private readonly List<FakeTimer> _timers = [];
    private long _now;

    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public override long GetTimestamp() => Interlocked.Read(ref _now);

    public override DateTimeOffset GetUtcNow() => Start + new TimeSpan(GetTimestamp());

    /// <summary>Whether something is waiting for time to pass.</summary>
    public bool HasTimer
    {
        get
        {
            lock (_lock) return _timers.Any(timer => timer.Due is not null);
        }
    }

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = new FakeTimer(this, callback, state);
        lock (_lock) _timers.Add(timer);
        timer.Change(dueTime, period);
        return timer;
    }

    public void Advance(TimeSpan time)
    {
        List<FakeTimer> due;
        lock (_lock)
        {
            var now = Interlocked.Add(ref _now, time.Ticks);
            due = [.. _timers.Where(timer => timer.Due <= now)];
            foreach (var timer in due) timer.Due = null;
        }

        foreach (var timer in due) timer.Fire();
    }

    private sealed class FakeTimer(FakeTimeProvider time, TimerCallback callback, object? state) : ITimer
    {
        public long? Due;

        public void Fire() => callback(state);

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            lock (time._lock) Due = dueTime == Timeout.InfiniteTimeSpan ? null : time.GetTimestamp() + dueTime.Ticks;
            return true;
        }

        public void Dispose()
        {
            lock (time._lock) time._timers.Remove(this);
        }

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }
}

internal sealed class FakeDetector : IGameDetector
{
    private readonly Channel<GameEvent> _events = Channel.CreateUnbounded<GameEvent>();
    private int _sent;
    private volatile int _delivered;

    public Game? Foreground { get; set; }

    /// <summary>Whether the monitor took every event sent.</summary>
    public bool Delivered => _delivered == _sent;

    public void Send(GameEvent gameEvent)
    {
        _sent++;
        _events.Writer.TryWrite(gameEvent);
    }

    public async IAsyncEnumerable<GameEvent> WatchAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        while (true)
        {
            GameEvent gameEvent;
            try
            {
                gameEvent = await _events.Reader.ReadAsync(cancellationToken);
            }
            catch (OperationCanceledException)
            {
                yield break;
            }

            yield return gameEvent;
            _delivered++;
        }
    }

    public Game? GetForegroundApp() => Foreground;

    public bool IsOnline(Game game) => false;
}

internal sealed class FakeCapture : IFrameCapture
{
    private readonly List<FakeStream> _streams = [];

    public FakeStream[] Streams
    {
        get
        {
            lock (_streams) return [.. _streams];
        }
    }

    public async IAsyncEnumerable<Frame> CaptureAsync(
        RunningGame game, SessionClock clock, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var stream = new FakeStream(game);
        lock (_streams) _streams.Add(stream);
        while (true)
        {
            Frame frame;
            try
            {
                if (!await stream.Frames.Reader.WaitToReadAsync(cancellationToken)) break;
                if (!stream.Frames.Reader.TryRead(out frame)) continue;
            }
            catch (OperationCanceledException)
            {
                break;
            }

            yield return frame;
            stream.Consumed++;
        }

        stream.Closed = true;
    }
}

internal sealed class FakeStream(RunningGame game)
{
    private int _sent;

    public RunningGame Game => game;

    public Channel<Frame> Frames { get; } = Channel.CreateUnbounded<Frame>();

    public volatile int Consumed;

    public volatile bool Closed;

    public bool AllConsumed => Consumed == _sent;

    public void Send(TimeSpan time, double milliseconds = 10)
    {
        _sent++;
        Frames.Writer.TryWrite(new Frame(time, milliseconds));
    }

    public void Fail(string message) => Frames.Writer.Complete(new CaptureException(message));

    public void End() => Frames.Writer.Complete();
}

internal sealed class FakeSensors : ISensorReaderFactory
{
    public List<bool> Opened { get; } = [];

    public int Disposed;

    public int Reads;

    public bool Fails { get; set; }

    /// <summary>Holds Open until set.</summary>
    public ManualResetEventSlim Gate { get; } = new(initialState: true);

    public ISensorReader Open(bool safeMode)
    {
        Gate.Wait(TimeSpan.FromSeconds(30));
        lock (Opened) Opened.Add(safeMode);
        return new Reader(this);
    }

    private sealed class Reader(FakeSensors sensors) : ISensorReader
    {
        public Hardware Hardware { get; } = new("Ryzen", "Radeon");

        public SensorReadings Read()
        {
            Interlocked.Increment(ref sensors.Reads);
            return sensors.Fails ? throw new InvalidOperationException("driver") : new SensorReadings(GpuLoad: 50);
        }

        public void Dispose() => Interlocked.Increment(ref sensors.Disposed);
    }
}

internal sealed class FakeStore : ISessionStore
{
    private readonly Lock _lock = new();
    private readonly Dictionary<Guid, Stored> _sessions = [];
    private readonly List<string> _calls = [];

    public bool FailAppends { get; set; }

    public HashSet<Guid> Broken { get; } = [];

    public string[] Calls
    {
        get
        {
            lock (_lock) return [.. _calls];
        }
    }

    public Stored[] Sessions
    {
        get
        {
            lock (_lock) return [.. _sessions.Values];
        }
    }

    public int Count(string call) => Calls.Count(c => c == call);

    public void Add(Stored session)
    {
        lock (_lock) _sessions.Add(session.Info.Id, session);
    }

    public void Log(string call)
    {
        lock (_lock) _calls.Add(call);
    }

    public void Begin(SessionInfo info)
    {
        Log("Begin");
        Add(new Stored(info));
    }

    public void AppendFrames(Guid sessionId, ReadOnlySpan<Frame> frames)
    {
        if (FailAppends) throw new IOException("disk full");
        lock (_lock) _sessions[sessionId].Frames.AddRange(frames);
        Log("AppendFrames");
    }

    public void AppendSensors(Guid sessionId, ReadOnlySpan<SensorSample> samples)
    {
        if (FailAppends) throw new IOException("disk full");
        lock (_lock) _sessions[sessionId].Sensors.AddRange(samples);
    }

    public void AppendFocusChange(Guid sessionId, FocusChange change)
    {
        if (FailAppends) throw new IOException("disk full");
        lock (_lock) _sessions[sessionId].Focus.Add(change);
    }

    public void End(Guid sessionId, TimeSpan duration)
    {
        lock (_lock) _sessions[sessionId].Duration = duration;
        Log("End");
    }

    public IReadOnlyList<SessionInfo> GetPending()
    {
        lock (_lock) return [.. _sessions.Values.Where(s => s.Summary is null).Select(s => s.Info)];
    }

    public SessionData? Load(Guid sessionId)
    {
        Log("Load");
        if (Broken.Contains(sessionId)) throw new InvalidDataException("broken");
        lock (_lock)
        {
            if (!_sessions.TryGetValue(sessionId, out var s) || s.Frames.Count + s.Sensors.Count + s.Focus.Count == 0)
                return null;
            var last = new[]
            {
                s.Frames.Count > 0 ? s.Frames[^1].Time : TimeSpan.Zero,
                s.Sensors.Count > 0 ? s.Sensors[^1].Time : TimeSpan.Zero,
                s.Focus.Count > 0 ? s.Focus[^1].Time : TimeSpan.Zero,
            }.Max();
            return new SessionData(s.Info, s.Duration ?? last, [.. s.Frames], [.. s.Sensors], [.. s.Focus]);
        }
    }

    public void SaveSummary(SessionSummary summary)
    {
        lock (_lock) _sessions[summary.Info.Id].Summary = summary;
        Log("SaveSummary");
    }

    public SessionSummary? GetPreviousSummary(Game game, DateTimeOffset before) => null;

    public void Delete(Guid sessionId)
    {
        lock (_lock) _sessions.Remove(sessionId);
        Log("Delete");
    }

    public void DeleteRawDataBefore(DateTimeOffset cutoff) => Log("DeleteRawDataBefore");

    public void Dispose()
    {
    }

    internal sealed class Stored(SessionInfo info)
    {
        public SessionInfo Info => info;

        public List<Frame> Frames { get; } = [];

        public List<SensorSample> Sensors { get; } = [];

        public List<FocusChange> Focus { get; } = [];

        public TimeSpan? Duration { get; set; }

        public SessionSummary? Summary { get; set; }
    }
}

internal sealed class FakeSettings : IGameSettingsStore
{
    private readonly Dictionary<Game, SavedGame> _saved = [];

    public double DefaultTargetFps { get; set; } = 60;

    public GameSettings Get(Game game)
    {
        lock (_saved)
        {
            return _saved.TryGetValue(game, out var saved)
                ? saved.Settings
                : GameSettings.Default with { TargetFps = DefaultTargetFps };
        }
    }

    public IReadOnlyList<SavedGame> GetAll()
    {
        lock (_saved) return [.. _saved.Values];
    }

    public void Save(Game game, GameSettings settings)
    {
        lock (_saved) _saved[game] = new SavedGame(game, settings);
    }
}

internal sealed class FakeReports(FakeStore store) : IReportGenerator
{
    public bool Fails { get; set; }

    public void Write(SessionData session, SessionAnalysis analysis, TextWriter output)
    {
        store.Log("Report");
        output.Write(session.Info.Game.Name);
        if (Fails) throw new InvalidOperationException("template");
    }
}
