using System.Runtime.InteropServices;
using Kiwi.Core;
using Kiwi.Core.Contracts;
using Kiwi.Core.Models;

namespace Kiwi.App.Monitoring;

internal enum RecordingFailure
{
    None,
    Capture,
    Store,
}

/// <param name="Duration">Total time, later than every record of the session.</param>
/// <param name="EndedByCapture">The capture ran out of frames by itself: the game closed, or it failed.</param>
/// <param name="Reason">The capture's message, when it failed.</param>
internal sealed record RecordingResult(
    SessionInfo Info, TimeSpan Duration, int FrameCount, bool EndedByCapture,
    RecordingFailure Failure = RecordingFailure.None, string? Reason = null);

/// <summary>
/// Records one session of one game: frames as they come, sensors every two seconds, focus changes, all
/// on one clock and written to the store in batches. Starts when created.
/// </summary>
internal sealed class Recording
{
    private const int TicksPerFlush = 2;

    // Only reached if the store stalls for minutes. Frames carry their own time, so dropping some is harmless.
    private const int MaxBufferedFrames = 100_000;

    private readonly IFrameCapture _capture;
    private readonly ISensorReaderFactory _sensors;
    private readonly ISessionStore _store;
    private readonly ErrorLog _log;
    private readonly TimeProvider _time;
    private readonly RunningGame _game;
    private readonly SessionClock _clock;
    private readonly CancellationTokenSource _end = new();

    // Guards everything below, which several threads touch.
    private readonly Lock _lock = new();
    private List<Frame> _frames = [];
    private List<FocusChange> _focus = [];
    private TimeSpan _lastFrame;
    private TimeSpan _lastFocus;
    private TimeSpan _activeBefore;
    private TimeSpan? _foregroundSince;
    private TimeSpan? _endedAt;
    private bool _endedByCapture;
    private int _frameCount;
    private string? _captureFailure;

    // Only of the writing task.
    private List<Frame> _writing = [];
    private readonly List<SensorSample> _samples = [];
    private TimeSpan _lastSample;

    public Recording(
        RunningGame game, double targetFps, bool isForeground, IFrameCapture capture, ISensorReaderFactory sensors,
        ISessionStore store, ErrorLog log, TimeProvider time)
    {
        (_game, _capture, _sensors, _store, _log, _time) = (game, capture, sensors, store, log, time);
        _clock = new SessionClock(time);
        ActiveTime = ReadActiveTime;
        _focus.Add(new FocusChange(TimeSpan.Zero, isForeground));
        if (isForeground) _foregroundSince = TimeSpan.Zero;
        var info = new SessionInfo(Guid.NewGuid(), game.Game, _clock.StartedAt, targetFps, game.IsOnline);
        Completion = Task.Run(() => RunAsync(info));
    }

    /// <summary>Never faults.</summary>
    public Task<RecordingResult> Completion { get; }

    /// <summary>Time in the foreground so far. One instance, so that states compare equal.</summary>
    public Func<TimeSpan> ActiveTime { get; }

    public void Stop() => End(byCapture: false);

    /// <param name="timestamp">When it happened, on the clock of the <see cref="TimeProvider"/>.</param>
    public void SetForeground(bool isForeground, long timestamp)
    {
        var time = _clock.At(timestamp);
        lock (_lock)
        {
            if (_endedAt is not null || isForeground == (_foregroundSince is not null)) return;
            if (time < _lastFocus) time = _lastFocus;
            _lastFocus = time;
            _focus.Add(new FocusChange(time, isForeground));
            if (isForeground)
            {
                _foregroundSince = time;
            }
            else
            {
                _activeBefore += time - _foregroundSince!.Value;
                _foregroundSince = null;
            }
        }
    }

    private TimeSpan ReadActiveTime()
    {
        lock (_lock)
        {
            var now = _endedAt ?? _clock.Elapsed;
            return _foregroundSince is { } since && now > since ? _activeBefore + (now - since) : _activeBefore;
        }
    }

    private void End(bool byCapture)
    {
        lock (_lock)
        {
            if (_endedAt is not null) return;
            _endedAt = _clock.Elapsed;
            _endedByCapture = byCapture;
        }

        _end.Cancel();
    }

    private async Task<RecordingResult> RunAsync(SessionInfo info)
    {
        // Opening the sensors takes a while, and the capture must not wait for it: frames pile up
        // in the buffer until the session can be begun, with the hardware in it.
        var capture = Task.Run(ConsumeAsync);
        var opening = Task.Run(OpenSensors);
        var failure = RecordingFailure.None;
        ISensorReader? reader = null;
        var begun = false;
        try
        {
            reader = await opening.ConfigureAwait(false);
            info = info with { Hardware = Hardware(reader) };
            _store.Begin(info);
            begun = true;
            await SampleAsync(info.Id, reader).ConfigureAwait(false);
            await capture.ConfigureAwait(false);
            Flush(info.Id);
        }
        catch (Exception e)
        {
            _log.Write("Gravação da sessão", e);
            failure = RecordingFailure.Store;
            End(byCapture: false);
        }

        await capture.ConfigureAwait(false);
        var duration = Duration();
        if (begun)
        {
            try
            {
                _store.End(info.Id, duration);
            }
            catch (Exception e)
            {
                _log.Write("Fim da sessão", e);
                failure = RecordingFailure.Store;
            }
        }

        try
        {
            reader?.Dispose();
        }
        catch (Exception e)
        {
            _log.Write("Sensores", e);
        }

        lock (_lock)
        {
            if (failure == RecordingFailure.None && _captureFailure is not null) failure = RecordingFailure.Capture;
            return new RecordingResult(info, duration, _frameCount, _endedByCapture, failure, _captureFailure);
        }
    }

    // Later than every record: that is how recovery tells an ended session from an interrupted one.
    private TimeSpan Duration()
    {
        lock (_lock)
        {
            var last = _lastFrame > _lastSample ? _lastFrame : _lastSample;
            if (_lastFocus > last) last = _lastFocus;
            var ended = _endedAt!.Value;
            return ended > last ? ended : last + TimeSpan.FromTicks(1);
        }
    }

    private async Task ConsumeAsync()
    {
        try
        {
            await foreach (var frame in _capture.CaptureAsync(_game, _clock, _end.Token).ConfigureAwait(false))
            {
                if (frame.Time < TimeSpan.Zero) continue;
                lock (_lock)
                {
                    if (_frames.Count >= MaxBufferedFrames) continue;
                    _frames.Add(frame);
                    _frameCount++;
                    _lastFrame = frame.Time;
                }
            }
        }
        catch (CaptureException e)
        {
            Fail(e.Message);
        }
        catch (OperationCanceledException) when (_end.IsCancellationRequested)
        {
        }
        catch (Exception e)
        {
            _log.Write("Captura de quadros", e);
            Fail("A medição de quadros falhou.");
        }

        End(byCapture: true);
    }

    private void Fail(string reason)
    {
        // A failure while being stopped loses nothing worth telling.
        lock (_lock)
        {
            if (_endedAt is null) _captureFailure = reason;
        }
    }

    private ISensorReader? OpenSensors()
    {
        try
        {
            return _sensors.Open(_game.IsOnline);
        }
        catch (Exception e)
        {
            _log.Write("Sensores", e);
            return null;
        }
    }

    private Hardware? Hardware(ISensorReader? reader)
    {
        try
        {
            return reader?.Hardware;
        }
        catch (Exception e)
        {
            _log.Write("Sensores", e);
            return null;
        }
    }

    // Samples fall on multiples of the interval, so that delays do not add up.
    private async Task SampleAsync(Guid id, ISensorReader? reader)
    {
        var interval = SessionLimits.SensorInterval;
        long slot = 1;
        var ticks = 0;
        var failed = false;
        while (!_end.IsCancellationRequested)
        {
            var wait = slot * interval - _clock.Elapsed;
            if (wait > TimeSpan.Zero)
            {
                await Task.Delay(wait, _time, _end.Token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                if (_end.IsCancellationRequested) break;
            }

            if (reader is not null)
            {
                try
                {
                    var readings = reader.Read();
                    _lastSample = _clock.Elapsed;
                    _samples.Add(new SensorSample(_lastSample, readings));
                }
                catch (Exception e)
                {
                    // Once is enough for the log.
                    if (!failed) _log.Write("Sensores", e);
                    failed = true;
                }
            }

            if (++ticks % TicksPerFlush == 0) Flush(id);
            // A timer may fire a little early, and the computer may have slept.
            slot = Math.Max(slot + 1, _clock.Elapsed.Ticks / interval.Ticks + 1);
        }
    }

    private void Flush(Guid id)
    {
        FocusChange[] focus;
        lock (_lock)
        {
            (_frames, _writing) = (_writing, _frames);
            focus = [.. _focus];
            _focus.Clear();
        }

        if (_writing.Count > 0) _store.AppendFrames(id, CollectionsMarshal.AsSpan(_writing));
        _writing.Clear();
        if (_samples.Count > 0) _store.AppendSensors(id, CollectionsMarshal.AsSpan(_samples));
        _samples.Clear();
        foreach (var change in focus) _store.AppendFocusChange(id, change);
    }
}
