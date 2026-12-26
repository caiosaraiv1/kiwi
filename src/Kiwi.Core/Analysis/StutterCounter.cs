namespace Kiwi.Core.Analysis;

/// <summary>
/// Counts stutters: a frame is slow if it takes <see cref="Thresholds.StutterFactor"/> times the median
/// of the frames before it and <see cref="Thresholds.StutterMinExtraMs"/> more than it. A slow frame that
/// starts within <see cref="Thresholds.StutterSpanMs"/> of the one before belongs to the same stutter.
/// A lasting slowdown stops counting once it becomes the median.
/// </summary>
internal sealed class StutterCounter
{
    // The same frame times twice: in arrival order, to know which one leaves, and sorted, for the median.
    private readonly double[] _recent = new double[Thresholds.PaceFrames];
    private readonly double[] _sorted = new double[Thresholds.PaceFrames];
    private int _length;
    private int _oldest;
    private TimeSpan _spanEnd;

    private readonly List<TimeSpan> _starts = [];

    public int Count => _starts.Count;

    public IReadOnlyList<TimeSpan> Starts => _starts;

    public void Add(TimeSpan time, double frameTimeMs)
    {
        if (_length >= Thresholds.MinPaceFrames)
        {
            var median = _sorted[_length / 2];
            if (frameTimeMs >= median * Thresholds.StutterFactor
                && frameTimeMs >= median + Thresholds.StutterMinExtraMs)
            {
                var start = time - TimeSpan.FromMilliseconds(frameTimeMs);
                if (start >= _spanEnd) _starts.Add(start);
                _spanEnd = time + TimeSpan.FromMilliseconds(Thresholds.StutterSpanMs);
            }
        }

        Remember(frameTimeMs);
    }

    /// <summary>The frames to come do not follow the ones seen: the pace must be learned again.</summary>
    public void Forget() => (_length, _oldest) = (0, 0);

    private void Remember(double frameTimeMs)
    {
        if (_length == Thresholds.PaceFrames)
        {
            var leaving = Array.BinarySearch(_sorted, 0, _length, _recent[_oldest]);
            Array.Copy(_sorted, leaving + 1, _sorted, leaving, _length - leaving - 1);
            _length--;
        }

        var at = Array.BinarySearch(_sorted, 0, _length, frameTimeMs);
        if (at < 0) at = ~at;
        Array.Copy(_sorted, at, _sorted, at + 1, _length - at);
        _sorted[at] = frameTimeMs;
        _length++;

        _recent[_oldest] = frameTimeMs;
        _oldest = (_oldest + 1) % Thresholds.PaceFrames;
    }
}
