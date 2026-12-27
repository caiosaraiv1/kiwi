using Kiwi.Core.Models;

namespace Kiwi.Core.Analysis;

/// <summary>The active frames between one sensor sample and the one before it.</summary>
/// <param name="First">Index of the first of them in the session's frames; others in between may be left out.</param>
internal record struct Window(int First, int Last, int Frames, double TimeMs)
{
    public readonly double Fps => Frames * 1000 / TimeMs;
}

/// <summary>The figures of the frames after <see cref="Thresholds.StartupSpan"/>.</summary>
internal readonly record struct Gameplay(double TimeMs, double AverageFps, double OnePercentLowFps, int Stutters);

/// <summary>What one pass over a session gives to the summary and to the rules.</summary>
/// <param name="Counted">Per frame, whether it enters the statistics.</param>
/// <param name="Active">Per sensor sample, whether it was taken in the foreground.</param>
/// <param name="Windows">Per sensor sample.</param>
internal sealed record Measurement(
    SessionSummary Summary, Gameplay Gameplay, IReadOnlyList<TimeSpan> Stutters,
    bool[] Counted, bool[] Active, Window[] Windows)
{
    public static Measurement Of(SessionData session)
    {
        var frames = session.Frames;
        var sensors = session.Sensors;
        var counted = new bool[frames.Count];
        var windows = new Window[sensors.Count];
        var stutters = new StutterCounter();
        var focus = new Focus(session.FocusChanges);
        var targetMs = 1000 / session.Info.TargetFps;
        var (count, totalMs, maxMs, belowMs) = (0, 0.0, 0.0, 0.0);
        var sample = 0;
        var (firstLate, lateCount, lateMs, lateStutters) = (frames.Count, 0, 0.0, 0);

        for (var i = 0; i < frames.Count; i++)
        {
            var frame = frames[i];
            // A capture gap says nothing about the game, neither as a frame nor as a change of focus.
            if (frame.AfterGap) continue;

            var ms = frame.FrameTimeMs;
            if (!focus.Covers(frame.Time - TimeSpan.FromMilliseconds(ms), frame.Time))
            {
                stutters.Forget();
                continue;
            }

            counted[i] = true;
            count++;
            totalMs += ms;
            maxMs = Math.Max(maxMs, ms);
            if (ms > targetMs) belowMs += ms;
            var before = stutters.Count;
            stutters.Add(frame.Time, ms);
            if (frame.Time > Thresholds.StartupSpan)
            {
                firstLate = Math.Min(firstLate, i);
                lateCount++;
                lateMs += ms;
                lateStutters += stutters.Count - before;
            }

            while (sample < sensors.Count && sensors[sample].Time < frame.Time) sample++;
            // A sample that came late does not speak for frames long before it.
            if (sample < sensors.Count && sensors[sample].Time - frame.Time < 2 * SessionLimits.SensorInterval)
            {
                ref var window = ref windows[sample];
                if (window.Frames == 0) window.First = i;
                window.Last = i;
                window.Frames++;
                window.TimeMs += ms;
            }
        }

        var active = new bool[sensors.Count];
        var samples = new Focus(session.FocusChanges);
        for (var i = 0; i < sensors.Count; i++) active[i] = samples.At(sensors[i].Time);

        var summary = new SessionSummary(
            session.Info,
            session.Duration,
            Focus.Total(session.FocusChanges, session.Duration),
            count,
            count == 0 ? 0 : count * 1000 / totalMs,
            count == 0 ? 0 : OnePercentLow(frames, counted, 0, count),
            maxMs,
            stutters.Count,
            count == 0 ? 0 : belowMs * 100 / totalMs,
            Stats(sensors, active, r => r.CpuLoad),
            Stats(sensors, active, r => r.CpuTemperature),
            Stats(sensors, active, r => r.CpuClock),
            Stats(sensors, active, r => r.GpuLoad),
            Stats(sensors, active, r => r.GpuTemperature),
            Stats(sensors, active, r => r.GpuClock),
            Stats(sensors, active, r => r.MemoryUsed));

        var gameplay = lateCount == 0
            ? default
            : new Gameplay(
                lateMs, lateCount * 1000 / lateMs, OnePercentLow(frames, counted, firstLate, lateCount), lateStutters);

        return new Measurement(summary, gameplay, stutters.Starts, counted, active, windows);
    }

    // A heap of only the slowest frames, instead of sorting a copy of millions.
    private static double OnePercentLow(IReadOnlyList<Frame> frames, bool[] counted, int from, int count)
    {
        var size = Math.Max(1, count / 100);
        var slowest = new PriorityQueue<double, double>(size);
        for (var i = from; i < counted.Length; i++)
        {
            if (!counted[i]) continue;
            var ms = frames[i].FrameTimeMs;
            if (slowest.Count < size) slowest.Enqueue(ms, ms);
            else slowest.EnqueueDequeue(ms, ms);
        }

        var sum = 0.0;
        foreach (var (ms, _) in slowest.UnorderedItems) sum += ms;
        return size * 1000 / sum;
    }

    private static SensorStats? Stats(
        IReadOnlyList<SensorSample> sensors, bool[] active, Func<SensorReadings, float?> sensor)
    {
        var (count, sum, max) = (0, 0.0, double.MinValue);
        for (var i = 0; i < active.Length; i++)
        {
            if (!active[i] || sensor(sensors[i].Readings) is not { } value) continue;
            count++;
            sum += value;
            max = Math.Max(max, value);
        }

        return count == 0 ? null : new SensorStats(sum / count, max);
    }
}
