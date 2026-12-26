namespace Kiwi.Core.Models;

/// <summary>Average and maximum of one sensor over the active time.</summary>
public sealed record SensorStats(double Average, double Maximum);

/// <summary>
/// Numbers kept forever, even after the raw frames are deleted. Statistics cover only the active
/// time (game in the foreground) and leave out frames marked <see cref="Frame.AfterGap"/>.
/// A frame is active only if its whole interval, from Time - FrameTimeMs to Time, is in the foreground:
/// the first frame after an alt-tab can span minutes in which the game was minimized.
/// A sensor without readings is null.
/// </summary>
/// <param name="FrameCount">Frames used in the statistics. When 0, the FPS figures are 0 too.</param>
/// <param name="AverageFps">Frames divided by the sum of their frame times.</param>
/// <param name="OnePercentLowFps">FPS equivalent of the mean frame time of the slowest 1% of frames, rounded down but at least one.</param>
/// <param name="PercentBelowTarget">Frames slower than the target, as a share (0 to 100) of the sum of the frame times.</param>
public sealed record SessionSummary(
    SessionInfo Info,
    TimeSpan TotalTime,
    TimeSpan ActiveTime,
    int FrameCount,
    double AverageFps,
    double OnePercentLowFps,
    double MaxFrameTimeMs,
    int StutterCount,
    double PercentBelowTarget,
    SensorStats? CpuLoad,
    SensorStats? CpuTemperature,
    SensorStats? CpuClock,
    SensorStats? GpuLoad,
    SensorStats? GpuTemperature,
    SensorStats? GpuClock);

/// <summary>
/// Change since the previous session of the same game. Positive means the value went up. There is no
/// comparison if either summary has no frames.
/// </summary>
public sealed record SummaryComparison(
    SessionSummary Previous,
    double AverageFpsChange,
    double OnePercentLowFpsChange,
    double PercentBelowTargetChange);

/// <summary>The situations of section 4 of docs/design.md.</summary>
public enum SuggestionKind
{
    GpuLimit,
    PossibleCpuLimit,
    Overheating,
    Stutter,
    Headroom,
}

/// <summary>Texts are in Portuguese, ready for the report.</summary>
/// <param name="Evidence">The measured data that triggered the rule. Never empty.</param>
public sealed record Suggestion(SuggestionKind Kind, string Title, string Evidence, string Advice);

public sealed record SessionAnalysis(
    SessionSummary Summary,
    SummaryComparison? Comparison,
    IReadOnlyList<Suggestion> Suggestions);
