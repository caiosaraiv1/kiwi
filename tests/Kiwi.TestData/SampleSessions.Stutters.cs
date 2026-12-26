using Kiwi.Core;
using Kiwi.Core.Models;

namespace Kiwi.TestData;

public static partial class SampleSessions
{
    /// <summary>
    /// What the statistics of <see cref="Stutters"/> must give, following <see cref="SessionSummary"/>.
    /// Left out: the frames not entirely in the foreground and the frame after the capture gap.
    /// </summary>
    public static class StutterFigures
    {
        /// <summary>10 × 999 + 10 000 + 10 000 frames of 10 ms, plus the stutters.</summary>
        public const int FrameCount = 29_990 + StutterCount;

        public const int StutterCount = 10;
        public const double FrameTimeMs = 10;
        public const double StutterFrameTimeMs = 100;

        /// <summary>29 990 × 10 ms + 10 × 100 ms.</summary>
        public const double CountedTimeMs = 300_900;

        /// <summary>30 000 frames in 300.9 s = 99.70.</summary>
        public const double AverageFps = FrameCount * 1000 / CountedTimeMs;

        /// <summary>
        /// The slowest 1% is 300 frames: 10 × 100 ms + 290 × 10 ms = 3900 ms, a mean of 13 ms = 76.92 FPS.
        /// </summary>
        public const double OnePercentLowFps = 1000 / 13.0;

        public const double MaxFrameTimeMs = StutterFrameTimeMs;

        /// <summary>
        /// At 60 FPS only the stutters are too slow: 1000 ms of 300 900 ms = 0.33%. The time is that of
        /// the counted frames, not <see cref="ActiveSeconds"/>, which includes the capture gap.
        /// </summary>
        public const double PercentBelowTarget = StutterCount * StutterFrameTimeMs * 100 / CountedTimeMs;

        /// <summary>Counted frames 300.9 s + background 30 s + the frame back from it 0.4 s + after the gap 2 s.</summary>
        public const double TotalSeconds = 333.3;

        /// <summary>Total time minus the 30.2 s in the background.</summary>
        public const double ActiveSeconds = 303.1;

        // Samples every 2 s from 2 s to 332 s are 166; the 15 from 102 s to 130 s are in the background.
        public const int ActiveSensorSamples = 151;

        public const double CpuLoad = 40;
        public const double GpuLoad = 98;
        public const double GpuClock = 3200;

        /// <summary>Of the 151 active samples one is null and one is 80: (149 × 65 + 80) / 150.</summary>
        public const double GpuTemperatureAverage = 65.1;

        public const double GpuTemperatureMaximum = 80;
    }

    /// <summary>
    /// A made-up session with figures that can be checked by hand, in this order:
    /// <list type="number">
    /// <item>10 blocks of 999 frames of 10 ms and one stutter of 100 ms, up to 100.9 s.</item>
    /// <item>600 frames of 50 ms, up to 130.9 s. Focus is lost 5 ms into the first.</item>
    /// <item>One 400 ms frame, up to 131.3 s. Focus returns in the middle of it, at 131.105 s.</item>
    /// <item>10 000 frames of 10 ms, one 2000 ms frame after a capture gap, and 10 000 more of 10 ms.</item>
    /// </list>
    /// No frame starts or ends on a focus change, except the first one, which starts at zero with the
    /// foreground. Background sensor readings differ, and the CPU temperature and clock are null.
    /// </summary>
    public static SessionData Stutters()
    {
        var frames = new List<Frame>();
        var time = TimeSpan.Zero;

        void Add(int count, double frameTimeMs, bool afterGap = false)
        {
            for (var i = 0; i < count; i++)
            {
                time += TimeSpan.FromMilliseconds(frameTimeMs);
                frames.Add(new Frame(time, frameTimeMs, afterGap));
            }
        }

        for (var block = 0; block < StutterFigures.StutterCount; block++)
        {
            Add(999, StutterFigures.FrameTimeMs);
            Add(1, StutterFigures.StutterFrameTimeMs);
        }

        var lost = time + TimeSpan.FromMilliseconds(5);
        Add(600, 50);
        var regained = time + TimeSpan.FromMilliseconds(205);
        Add(1, 400);

        Add(10_000, StutterFigures.FrameTimeMs);
        Add(1, 2000, afterGap: true);
        Add(10_000, StutterFigures.FrameTimeMs);

        var active = new SensorReadings(CpuLoad: 40, GpuLoad: 98, GpuTemperature: 65, GpuClock: 3200);
        var background = new SensorReadings(CpuLoad: 10, GpuLoad: 5, GpuTemperature: 50, GpuClock: 500);
        var sensors = new List<SensorSample>();
        for (var at = SessionLimits.SensorInterval; at < time; at += SessionLimits.SensorInterval)
        {
            var readings = at > lost && at < regained ? background : active;
            if (at == TimeSpan.FromSeconds(200)) readings = readings with { GpuTemperature = 80 };
            if (at == TimeSpan.FromSeconds(300)) readings = readings with { GpuTemperature = null };
            sensors.Add(new SensorSample(at, readings));
        }

        var info = new SessionInfo(
            new Guid("5e5510a0-0000-4000-8000-000000000002"), Rdr2Game,
            new DateTimeOffset(2026, 12, 20, 20, 0, 0, TimeSpan.FromHours(-3)),
            SessionLimits.DefaultTargetFps, SafeMode: false);

        return new SessionData(info, time, frames, sensors,
        [
            new FocusChange(TimeSpan.Zero, IsForeground: true),
            new FocusChange(lost, IsForeground: false),
            new FocusChange(regained, IsForeground: true),
        ]);
    }
}
