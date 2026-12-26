using System.Threading.Channels;
using Kiwi.Core;
using Kiwi.Core.Contracts;
using Kiwi.Core.Models;

namespace Kiwi.App.Monitoring;

/// <summary>
/// The session cycle: watches the games, records one at a time, and reports each session when it ends.
/// </summary>
/// <remarks>
/// Everything happens in one loop fed by a queue, so the games and the current recording need no locks.
/// Sessions are finished one after another on the side, so that a new game is not kept waiting.
/// </remarks>
internal sealed class GameMonitor : IMonitor
{
    private static readonly TimeSpan DetectorRetry = TimeSpan.FromSeconds(10);

    private readonly IGameDetector _detector;
    private readonly IFrameCapture _capture;
    private readonly ISensorReaderFactory _sensors;
    private readonly ISessionStore _store;
    private readonly IGameSettingsStore _settings;
    private readonly string _folder;
    private readonly TimeProvider _time;
    private readonly ErrorLog _log;
    private readonly SessionFinisher _finisher;

    private readonly Channel<Action> _inbox = Channel.CreateUnbounded<Action>(new() { SingleReader = true });
    // In the order they opened.
    private readonly List<OpenGame> _open = [];
    private OpenGame? _measured;
    private Recording? _recording;
    private Task _finishing = Task.CompletedTask;
    private volatile MonitorState _state = new MonitorState.Waiting();

    /// <param name="reportsFolder">The error log goes in the folder above it.</param>
    public GameMonitor(
        IGameDetector detector, IFrameCapture capture, ISensorReaderFactory sensors, ISessionStore store,
        IGameSettingsStore settings, ISessionAnalyzer analyzer, IReportGenerator reports, string reportsFolder,
        TimeProvider time)
    {
        (_detector, _capture, _sensors, _store, _settings, _time) =
            (detector, capture, sensors, store, settings, time);
        _folder = Path.GetFullPath(reportsFolder);
        _log = new ErrorLog(Path.Combine(Path.GetDirectoryName(_folder)!, "kiwi.log"));
        _finisher = new SessionFinisher(store, analyzer, reports, _folder, _log);
    }

    public MonitorState State => _state;

    public event Action? StateChanged;

    public event Action<Notice>? Notified;

    public string? LastReportPath => ReportFiles.Newest(_folder);

    public void MonitorForegroundApp() => Task.Run(() =>
    {
        try
        {
            // Asked now: later another app may be in the foreground.
            if (_detector.GetForegroundApp() is { } game)
                Apply(game, _settings.Get(game) with { Rule = DetectionRule.Include });
        }
        catch (Exception e)
        {
            _log.Write("App atual", e);
        }
    });

    // Saved before returning, because the settings window reads the store again right after.
    public void Apply(Game game, GameSettings settings)
    {
        try
        {
            _settings.Save(game, settings);
        }
        catch (Exception e)
        {
            _log.Write("Configurações", e);
        }

        // Wakes the loop, to act on it.
        Post(() => { });
    }

    /// <summary>
    /// Runs until cancelled, and then ends the current session, report included, before returning.
    /// Call it once.
    /// </summary>
    public Task RunAsync(CancellationToken cancellationToken) => Task.Run(() => LoopAsync(cancellationToken));

    private void Post(Action message) => _inbox.Writer.TryWrite(message);

    private async Task LoopAsync(CancellationToken cancellationToken)
    {
        // Before watching: loading a long session takes memory that must not add to that of a game
        // being measured. There is rarely more than one, so an open game waits a few seconds at most.
        Recover(cancellationToken);

        var watching = Task.Run(() => WatchAsync(cancellationToken), CancellationToken.None);
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                await _inbox.Reader.WaitToReadAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }

            HandleMessages();
            try
            {
                await ReconcileAsync().ConfigureAwait(false);
            }
            catch (Exception e)
            {
                _log.Write("Ciclo da sessão", e);
            }
        }

        await watching.ConfigureAwait(false);
        // Choices made just before leaving are still saved.
        HandleMessages();
        if (_recording is not null) await StopRecordingAsync().ConfigureAwait(false);
        foreach (var game in _open) FinishHeld(game);
        _open.Clear();
        Publish(new MonitorState.Waiting());
        await _finishing.ConfigureAwait(false);
    }

    private void HandleMessages()
    {
        while (_inbox.Reader.TryRead(out var message))
        {
            try
            {
                message();
            }
            catch (Exception e)
            {
                _log.Write("Ciclo da sessão", e);
            }
        }
    }

    private void Recover(CancellationToken cancellationToken)
    {
        try
        {
            foreach (var session in _store.GetPending())
            {
                if (cancellationToken.IsCancellationRequested) return;
                Notify(_finisher.Recover(session));
            }

            _store.DeleteRawDataBefore(_time.GetUtcNow() - SessionLimits.RawDataRetention);
        }
        catch (Exception e)
        {
            _log.Write("Recuperação", e);
        }
    }

    private async Task WatchAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                await foreach (var change in _detector.WatchAsync(cancellationToken).ConfigureAwait(false))
                {
                    // Taken here: the loop may be busy stopping a session.
                    var at = _time.GetTimestamp();
                    Post(() => Handle(change, at));
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
            }
            catch (Exception e)
            {
                _log.Write("Detecção", e);
            }

            if (cancellationToken.IsCancellationRequested) return;
            await Task.Delay(DetectorRetry, _time, cancellationToken)
                .ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            // A new watch reports the open games again, and says nothing of those that closed meanwhile.
            Post(() =>
            {
                foreach (var game in _open.Where(game => game != _measured).ToList()) Remove(game);
            });
        }
    }

    private void Handle(GameEvent change, long timestamp)
    {
        var (game, processId) = (change.Game.Game, change.Game.ProcessId);
        var known = _open.Find(open => open.Game.Game.Equals(game));
        switch (change)
        {
            case GameStarted:
                if (known is not null)
                {
                    if (known.Game.ProcessId == processId) return;
                    Remove(known);
                }

                _open.Add(new OpenGame(change.Game));
                Remember(game);
                break;

            case GameFocusChanged focus when known?.Game.ProcessId == processId:
                known.IsForeground = focus.IsForeground;
                if (known == _measured) _recording!.SetForeground(focus.IsForeground, timestamp);
                break;

            case GameExited when known?.Game.ProcessId == processId:
                Remove(known);
                break;
        }
    }

    private void Remove(OpenGame game)
    {
        _open.Remove(game);
        FinishHeld(game);
    }

    // So that it shows up in the settings window, and keeps the default target of the day it was found.
    private void Remember(Game game)
    {
        var settings = _settings.Get(game);
        if (settings.Rule != DetectionRule.Ignore && !_settings.GetAll().Any(saved => saved.Game.Equals(game)))
            _settings.Save(game, settings);
    }

    private bool MayMeasure(OpenGame open)
    {
        var settings = _settings.Get(open.Game.Game);
        // The initial focus follows the start at once, and the session should begin with it.
        return open is { Done: false, IsForeground: not null } && settings.Rule != DetectionRule.Ignore && (!open.Game.IsOnline || settings.OnlineEnabled);
    }

    /// <summary>Makes the recording match the open games and the choices.</summary>
    private async Task ReconcileAsync()
    {
        if (_recording is not null
            && (_recording.Completion.IsCompleted || !_open.Contains(_measured!) || !MayMeasure(_measured!)))
        {
            await StopRecordingAsync().ConfigureAwait(false);
        }

        if (_recording is null && _open.Find(MayMeasure) is { } next)
        {
            _measured = next;
            _recording = new Recording(
                next.Game, _settings.Get(next.Game.Game).TargetFps, next.IsForeground!.Value,
                _capture, _sensors, _store, _log, _time);
            // Wakes the loop if the recording ends by itself.
            _ = _recording.Completion.ContinueWith(_ => Post(() => { }), TaskScheduler.Default);
        }

        Publish(CurrentState());
    }

    private MonitorState CurrentState()
    {
        if (_recording is not null)
        {
            var game = _measured!.Game.Game;
            return new MonitorState.Measuring(
                game, _recording.ActiveTime, _settings.Get(game).Rule == DetectionRule.Include);
        }

        var disabled = _open.Find(open => open.Game.IsOnline
            && _settings.Get(open.Game.Game) is { OnlineEnabled: false, Rule: not DetectionRule.Ignore });
        return disabled is null ? new MonitorState.Waiting() : new MonitorState.OnlineDisabled(disabled.Game.Game);
    }

    private async Task StopRecordingAsync()
    {
        var (recording, game) = (_recording!, _measured!);
        recording.Stop();
        var result = await recording.Completion.ConfigureAwait(false);
        (_recording, _measured) = (null, null);

        // The capture only runs out when the game closes or it fails: not to be tried again on this process.
        if (result.EndedByCapture || result.Failure != RecordingFailure.None) game.Done = true;
        if (result.Failure == RecordingFailure.None)
        {
            Finish(result);
            return;
        }

        var keep = result.FrameCount > 0 && result.Duration >= SessionLimits.MinimumDuration;
        Notify(result.Failure == RecordingFailure.Store ? Notices.DiskFailed(game.Game.Game)
            : keep ? Notices.StoppedAndKept(result.Info, result.Duration)
            : Notices.Failed(game.Game.Game, result.FrameCount > 0, result.Reason!));
        if (!keep)
        {
            Finish(result with { Duration = TimeSpan.Zero });
        }
        else if (_open.Contains(game))
        {
            // The report waits for the game to close: making it takes memory and processor.
            game.Held = result;
        }
        else
        {
            Finish(result);
        }
    }

    private void FinishHeld(OpenGame game)
    {
        if (game.Held is { } held) Finish(held);
        game.Held = null;
    }

    // One at a time: two long sessions loaded together would take twice the memory.
    private void Finish(RecordingResult result) => _finishing = _finishing.ContinueWith(
        _ => Notify(_finisher.Finish(result.Info, result.Duration)), TaskScheduler.Default);

    private void Publish(MonitorState state)
    {
        if (state == _state) return;
        _state = state;
        try
        {
            StateChanged?.Invoke();
        }
        catch (Exception e)
        {
            _log.Write("Aviso de estado", e);
        }
    }

    private void Notify(Notice? notice)
    {
        if (notice is null) return;
        try
        {
            Notified?.Invoke(notice);
        }
        catch (Exception e)
        {
            _log.Write("Notificação", e);
        }
    }

    private sealed class OpenGame(RunningGame game)
    {
        public RunningGame Game => game;

        /// <summary>Null until the detector says.</summary>
        public bool? IsForeground { get; set; }

        /// <summary>Not to be measured again while this process lives.</summary>
        public bool Done { get; set; }

        /// <summary>A session that failed, waiting for the game to close to be reported.</summary>
        public RecordingResult? Held { get; set; }
    }
}
