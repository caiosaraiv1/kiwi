namespace Kiwi.Core;

/// <summary>
/// The single time base of a session. Frames, sensors and focus come from different sources, and only
/// line up if all of them are converted here.
/// </summary>
public sealed class SessionClock
{
    private readonly TimeProvider _time;
    private readonly long _startTimestamp;

    public SessionClock(TimeProvider? time = null)
    {
        _time = time ?? TimeProvider.System;
        StartedAt = _time.GetLocalNow();
        _startTimestamp = _time.GetTimestamp();
    }

    public DateTimeOffset StartedAt { get; }

    public TimeSpan Elapsed => _time.GetElapsedTime(_startTimestamp);

    /// <summary>
    /// Converts a QueryPerformanceCounter value, which is what <see cref="TimeProvider.System"/> uses on
    /// Windows and what PresentMon can write. Negative if it came before the session.
    /// </summary>
    public TimeSpan At(long timestamp) => _time.GetElapsedTime(_startTimestamp, timestamp);
}
