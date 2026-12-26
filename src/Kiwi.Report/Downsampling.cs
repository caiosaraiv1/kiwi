using Kiwi.Core.Models;

namespace Kiwi.Report;

/// <summary>A stretch of active time with the FPS of its frames. Empty if there were none.</summary>
internal record struct FpsBucket(int Frames, double TimeMs, double Lowest, double Highest)
{
    public readonly double Mean => Frames * 1000 / TimeMs;
}

/// <summary>Reduces a session to what a chart can show, keeping the extremes.</summary>
internal static class Downsampling
{
    /// <summary>Mean, lowest and highest of each make about 2,000 points.</summary>
    public const int FpsBuckets = 660;

    public const int SensorPoints = 1000;

    // The highest FPS is that of the fastest second: single frames come in bursts of over 1,000 FPS.
    private const double SliceMs = 1000;

    /// <summary>
    /// Splits the active time in equal parts, at least a second each. The lowest FPS of a part is that of
    /// its slowest frame, so that no stutter disappears.
    /// </summary>
    public static FpsBucket[] Fps(IReadOnlyList<Frame> frames, ActiveTimeline timeline, int maxBuckets)
    {
        if (timeline.Total <= TimeSpan.Zero) return [];

        var buckets = new FpsBucket[(int)Math.Clamp(Math.Ceiling(timeline.Total.TotalSeconds), 1, maxBuckets)];
        var current = -1;
        var (slowestMs, sliceFrames, sliceMs, fastest) = (0.0, 0, 0.0, 0.0);

        void Close()
        {
            if (current < 0) return;
            if (sliceMs >= SliceMs / 2) fastest = Math.Max(fastest, sliceFrames * 1000 / sliceMs);
            ref var bucket = ref buckets[current];
            bucket.Lowest = 1000 / slowestMs;
            bucket.Highest = Math.Max(fastest, bucket.Mean);
            (slowestMs, sliceFrames, sliceMs, fastest) = (0, 0, 0, 0);
        }

        foreach (var frame in frames)
        {
            if (!Counts(frame, timeline)) continue;

            var share = timeline.ActiveAt(frame.Time) / timeline.Total;
            var index = Math.Min((int)(share * buckets.Length), buckets.Length - 1);
            if (index != current)
            {
                Close();
                current = index;
            }

            var ms = frame.FrameTimeMs;
            buckets[index].Frames++;
            buckets[index].TimeMs += ms;
            slowestMs = Math.Max(slowestMs, ms);
            sliceFrames++;
            sliceMs += ms;
            if (sliceMs >= SliceMs)
            {
                fastest = Math.Max(fastest, sliceFrames * 1000 / sliceMs);
                (sliceFrames, sliceMs) = (0, 0);
            }
        }

        Close();
        return buckets;
    }

    /// <summary>The frames of <see cref="SessionSummary"/>: entirely in the foreground and not after a gap.</summary>
    public static bool Counts(Frame frame, ActiveTimeline timeline) =>
        !frame.AfterGap
        && timeline.Contains(frame.Time - TimeSpan.FromMilliseconds(frame.FrameTimeMs), frame.Time);

    /// <summary>The samples taken in the foreground, with their active time.</summary>
    public static List<(TimeSpan Active, SensorReadings Readings)> Sensors(
        IReadOnlyList<SensorSample> sensors, ActiveTimeline timeline)
    {
        var active = new List<(TimeSpan, SensorReadings)>(sensors.Count);
        foreach (var sample in sensors)
        {
            if (timeline.Contains(sample.Time)) active.Add((timeline.ActiveAt(sample.Time), sample.Readings));
        }

        return active;
    }

    /// <summary>
    /// One value for every <paramref name="size"/> samples: their mean, or their maximum where the peaks
    /// matter. Null where the sensor gave nothing.
    /// </summary>
    public static double?[] Reduce(
        List<(TimeSpan Active, SensorReadings Readings)> samples, int size,
        Func<SensorReadings, float?> sensor, bool maximum)
    {
        var values = new double?[(samples.Count + size - 1) / size];
        for (var i = 0; i < values.Length; i++)
        {
            var (count, sum, max) = (0, 0.0, double.MinValue);
            for (var j = i * size; j < Math.Min(samples.Count, (i + 1) * size); j++)
            {
                if (sensor(samples[j].Readings) is not { } value) continue;
                count++;
                sum += value;
                max = Math.Max(max, value);
            }

            values[i] = count == 0 ? null : maximum ? max : sum / count;
        }

        return values;
    }
}
