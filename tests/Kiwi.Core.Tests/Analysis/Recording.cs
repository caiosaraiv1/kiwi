using Kiwi.Core.Models;

namespace Kiwi.Core.Tests.Analysis;

/// <summary>Writes a made-up session: frames one after the other, with a sensor sample every 2 s.</summary>
internal sealed class Recording
{
    private readonly List<Frame> _frames = [];
    private readonly List<SensorSample> _sensors = [];
    private readonly List<FocusChange> _focus = [new(TimeSpan.Zero, IsForeground: true)];
    private TimeSpan _time;
    private TimeSpan _nextSample = SessionLimits.SensorInterval;
    private SensorReadings _readings = new();

    public double TargetFps { get; init; } = 60;

    public Recording Frame(double ms, bool afterGap = false, SensorReadings? readings = null)
    {
        _readings = readings ?? _readings;
        _time += TimeSpan.FromMilliseconds(ms);
        _frames.Add(new Frame(_time, ms, afterGap));
        for (; _nextSample <= _time; _nextSample += SessionLimits.SensorInterval)
            _sensors.Add(new SensorSample(_nextSample, _readings));
        return this;
    }

    public Recording Frames(int count, double ms, SensorReadings? readings = null)
    {
        for (var i = 0; i < count; i++) Frame(ms, readings: readings);
        return this;
    }

    /// <summary>A stretch at a steady pace.</summary>
    public Recording Play(double seconds, double fps, SensorReadings? readings = null) =>
        Frames((int)Math.Round(seconds * fps), 1000 / fps, readings);

    public Recording Focus(bool isForeground)
    {
        _focus.Add(new FocusChange(_time, isForeground));
        return this;
    }

    public SessionData Build() => new(
        new SessionInfo(Guid.Empty, new Game(@"C:\Games\Game.exe", "Game"), DateTimeOffset.UnixEpoch, TargetFps, SafeMode: false),
        _time, _frames, _sensors, _focus);
}
