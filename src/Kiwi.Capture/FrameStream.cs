using Kiwi.Core;
using Kiwi.Core.Models;

namespace Kiwi.Capture;

/// <summary>
/// Turns PresentMon rows into the frames of the contract: in time order, from one swap chain at a time.
/// </summary>
/// <remarks>
/// <para>
/// PresentMon writes some rows late (up to 167 ms observed), and then their MsBetweenPresents, and that of
/// the rows around them, is wrong: 0, or a long frame that never happened. The timestamps are right, so
/// rows are held for a moment, sorted, and each frame time is measured between consecutive timestamps.
/// </para>
/// <para>
/// Which swap chain: the current one is kept while it presents. Another takes over when the current one
/// has nothing later and it has a few frames waiting or the current one has been silent for a second (the
/// game replaced its swap chain), or when both
/// present and it has more than twice as many waiting (the current one was a secondary one).
/// </para>
/// </remarks>
internal sealed class FrameStream(SessionClock clock)
{
    private static readonly TimeSpan Hold = TimeSpan.FromSeconds(1);

    // Only matters if timestamps were nonsense: at 4000 FPS a second of frames still fits.
    private const int MaxWaiting = 4096;
    private const int MaxChains = 8;
    private const int FramesToTakeOver = 8;

    private readonly PriorityQueue<(PresentMonRow Row, Chain Chain), long> _waiting = new();
    private readonly List<Chain> _chains = [];
    private Chain? _current;
    private long _newest = long.MinValue;
    private long _released = long.MinValue;
    private TimeSpan? _lastFrame;
    private bool _gap;

    public void Add(in PresentMonRow row)
    {
        // Too late to be put in order. Also drops repeated timestamps.
        if (row.Timestamp <= _released) return;

        var chain = FindChain(row.SwapChain);
        chain.Waiting++;
        chain.Newest = Math.Max(chain.Newest, row.Timestamp);
        _newest = Math.Max(_newest, row.Timestamp);
        _waiting.Enqueue((row, chain), row.Timestamp);
    }

    /// <summary>Next frame that can no longer be preceded by a late row, or any left if flushing.</summary>
    public bool TryTake(out Frame frame, bool flush = false)
    {
        while (_waiting.TryPeek(out _, out var oldest)
            && (flush || _waiting.Count > MaxWaiting || clock.At(_newest) - clock.At(oldest) > Hold))
        {
            var (row, chain) = _waiting.Dequeue();
            if (TryMakeFrame(row, chain, out frame)) return true;
        }

        frame = default;
        return false;
    }

    /// <summary>
    /// Frames were lost between the ones already added and the next ones. Call after flushing.
    /// </summary>
    public void MarkGap()
    {
        _gap = true;
        _chains.Clear();
        _current = null;
    }

    private bool TryMakeFrame(in PresentMonRow row, Chain chain, out Frame frame)
    {
        frame = default;
        var previous = chain.Previous;
        var waiting = chain.Waiting--;
        if (row.Timestamp <= _released) return false;
        _released = row.Timestamp;
        chain.Previous = row.Timestamp;

        var time = clock.At(row.Timestamp);
        var switched = chain != _current;
        if (switched)
        {
            var takesOver = _current is null
                || (_current.Newest <= row.Timestamp
                    ? waiting >= FramesToTakeOver || time - clock.At(_current.Newest) > Hold
                    : waiting > 2 * _current.Waiting);
            if (!takesOver) return false;
            _current = chain;
        }

        if (time < TimeSpan.Zero) return false;

        // PresentMon's own value serves only where there is no previous timestamp to measure from.
        var ms = previous is { } before ? (time - clock.At(before)).TotalMilliseconds : row.MsBetweenPresents;
        // A chain that comes back was idle meanwhile, which is not a slow frame.
        if (switched && previous is not null && row.MsBetweenPresents > 0) ms = Math.Min(ms, row.MsBetweenPresents);

        var afterGap = _gap && _lastFrame is not null;
        if (afterGap) ms = (time - _lastFrame!.Value).TotalMilliseconds;
        if (ms <= 0) return false;

        _gap = false;
        _lastFrame = time;
        frame = new Frame(time, ms, afterGap);
        return true;
    }

    private Chain FindChain(ulong address)
    {
        foreach (var known in _chains)
            if (known.Address == address) return known;

        if (_chains.Count >= MaxChains)
        {
            Chain? idlest = null;
            foreach (var known in _chains)
                if (known != _current && known.Waiting == 0 && (idlest is null || known.Newest < idlest.Newest))
                    idlest = known;
            if (idlest is not null) _chains.Remove(idlest);
        }

        var chain = new Chain(address);
        _chains.Add(chain);
        return chain;
    }

    private sealed class Chain(ulong address)
    {
        public ulong Address => address;
        public int Waiting;
        public long Newest = long.MinValue;
        public long? Previous;
    }
}
