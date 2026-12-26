namespace Kiwi.Core;

/// <summary>Fixed values from docs/design.md shared by more than one project.</summary>
public static class SessionLimits
{
    public const double DefaultTargetFps = 60;

    public static readonly TimeSpan SensorInterval = TimeSpan.FromSeconds(2);

    /// <summary>Sessions with a shorter total time are discarded.</summary>
    public static readonly TimeSpan MinimumDuration = TimeSpan.FromMinutes(5);

    public static readonly TimeSpan RawDataRetention = TimeSpan.FromDays(30);
}
