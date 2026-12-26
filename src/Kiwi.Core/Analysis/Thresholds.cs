namespace Kiwi.Core.Analysis;

/// <summary>
/// Every number the analysis decides with. They are starting points (docs/design.md, section 4), to be
/// calibrated with real sessions.
/// </summary>
internal static class Thresholds
{
    // A stutter is a frame much slower than the game's own recent pace.

    /// <summary>Recent frames whose median is the pace. Odd, so that the median is one of them.</summary>
    public const int PaceFrames = 121;

    /// <summary>Frames needed to know the pace; earlier ones are not judged.</summary>
    public const int MinPaceFrames = 30;

    /// <summary>A slow frame takes at least this many times the median.</summary>
    public const double StutterFactor = 2;

    /// <summary>And this much longer than it, so that jitter at very high FPS does not count.</summary>
    public const double StutterMinExtraMs = 8;

    /// <summary>Slow frames this close to the one before are the same stutter.</summary>
    public const double StutterSpanMs = 500;

    // Rules that compare each sensor sample with the FPS of the frames since the sample before it.

    /// <summary>A minute of samples.</summary>
    public const int MinSamples = 30;

    /// <summary>Share of the samples in which a limit must hold to be reported.</summary>
    public const double LimitShare = 0.2;

    /// <summary>Slack so that 59.9 FPS does not miss a target of 60.</summary>
    public const double BelowTargetFactor = 0.95;

    public const float GpuLimitLoad = 95;
    public const float GpuSpareLoad = 80;

    public const double HeadroomFactor = 1.3;
    public const double HeadroomShare = 0.8;

    // Worst stretch.

    /// <summary>The session is judged in steps of this much counted frame time.</summary>
    public const double StretchStepMs = 30_000;

    public const double MinStretchMs = 120_000;

    /// <summary>Share of the samples of the stretch in which a limit must hold to be its cause.</summary>
    public const double CauseShare = 0.5;

    // FPS limiter or V-Sync: a steady pace next to a usual cap.

    public static readonly double[] FpsCaps = [30, 40, 48, 50, 60, 72, 75, 90, 100, 120, 144, 165, 180, 240];

    public const double CapTolerance = 0.03;

    /// <summary>A frame is steady if it is within this fraction of the mean.</summary>
    public const double SteadyFrameTolerance = 0.1;

    public const double SteadyFramesShare = 0.9;

    // Stutter rule.

    public const double LowToAverageRatio = 0.5;
    public const int MinStutters = 3;

    /// <summary>The rule ignores the start of the session, where loading screens would drive it.</summary>
    public static readonly TimeSpan StartupSpan = TimeSpan.FromMinutes(3);

    /// <summary>Counted frame time needed after the start for the rule to judge.</summary>
    public const double MinTimeAfterStartupMs = 60_000;

    // Overheating: under load, the clock is lower when hot than when cooler.

    public const float LoadedGpuLoad = 90;
    public const float LoadedCpuLoad = 30;
    public const float HotGpuTemperature = 80;
    public const float HotCpuTemperature = 85;

    /// <summary>Cooler samples are at least this many °C below hot.</summary>
    public const float CoolMargin = 5;

    public const double ClockDrop = 0.05;

    /// <summary>Samples needed on each side, hot and cooler.</summary>
    public const int MinThermalSamples = 10;
}
