using Kiwi.Core.Models;

namespace Kiwi.Report;

/// <summary>
/// The stretches of the session in the foreground, joined end to end: the time axis of the report.
/// Membership follows <see cref="SessionSummary"/>, so that charts and figures speak of the same frames.
/// </summary>
internal sealed class ActiveTimeline
{
    private readonly List<(TimeSpan Start, TimeSpan End, TimeSpan Before)> _spans = [];

    public ActiveTimeline(IReadOnlyList<FocusChange> changes, TimeSpan duration)
    {
        TimeSpan? since = null;
        foreach (var change in changes)
        {
            if (change.IsForeground) since ??= change.Time;
            else if (since is { } start)
            {
                Add(start, change.Time, duration);
                since = null;
            }
        }

        if (since is { } last) Add(last, TimeSpan.MaxValue, duration);
    }

    public TimeSpan Total { get; private set; }

    /// <summary>Whether the game was in the foreground at an instant.</summary>
    public bool Contains(TimeSpan time)
    {
        var i = LastStartingAtOrBefore(time);
        return i >= 0 && time < _spans[i].End;
    }

    /// <summary>Whether the game was in the foreground for the whole of the interval.</summary>
    public bool Contains(TimeSpan start, TimeSpan end)
    {
        var i = LastStartingAtOrBefore(start);
        return i >= 0 && end <= _spans[i].End;
    }

    /// <summary>Active time up to an instant of the session.</summary>
    public TimeSpan ActiveAt(TimeSpan time)
    {
        var i = LastStartingAtOrBefore(time);
        if (i < 0) return TimeSpan.Zero;

        var (start, end, before) = _spans[i];
        var active = before + ((time < end ? time : end) - start);
        return active < Total ? active : Total;
    }

    private void Add(TimeSpan start, TimeSpan end, TimeSpan duration)
    {
        _spans.Add((start, end, Total));
        var length = (end < duration ? end : duration) - start;
        if (length > TimeSpan.Zero) Total += length;
    }

    private int LastStartingAtOrBefore(TimeSpan time)
    {
        var (low, high) = (0, _spans.Count - 1);
        while (low <= high)
        {
            var middle = (low + high) / 2;
            if (_spans[middle].Start <= time) low = middle + 1;
            else high = middle - 1;
        }

        return high;
    }
}
