using Kiwi.Core.Models;

namespace Kiwi.Core.Analysis;

/// <summary>Reads the focus changes of a session. Questions must come in order of time.</summary>
internal struct Focus(IReadOnlyList<FocusChange> changes)
{
    private int _passed;

    /// <summary>Whether the game was in the foreground for the whole of the interval.</summary>
    /// <param name="end">Never earlier than in the call before.</param>
    public bool Covers(TimeSpan start, TimeSpan end)
    {
        while (_passed < changes.Count && changes[_passed].Time < end) _passed++;

        var i = _passed - 1;
        for (; i >= 0 && changes[i].Time > start; i--)
        {
            if (!changes[i].IsForeground) return false;
        }

        return i >= 0 && changes[i].IsForeground;
    }

    /// <summary>Whether the game was in the foreground at an instant.</summary>
    public bool At(TimeSpan time)
    {
        while (_passed < changes.Count && changes[_passed].Time <= time) _passed++;
        return _passed > 0 && changes[_passed - 1].IsForeground;
    }

    public static TimeSpan Total(IReadOnlyList<FocusChange> changes, TimeSpan duration)
    {
        var total = TimeSpan.Zero;
        TimeSpan? since = null;
        foreach (var change in changes)
        {
            var time = change.Time < duration ? change.Time : duration;
            if (change.IsForeground) since ??= time;
            else if (since is { } start)
            {
                total += time - start;
                since = null;
            }
        }

        return since is { } last ? total + (duration - last) : total;
    }
}
