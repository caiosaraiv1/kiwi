namespace Kiwi.Core.Models;

// Every Time below is the offset from the start of the session, as given by SessionClock.

/// <summary>One frame presented by the game.</summary>
/// <param name="Time">When the frame was presented.</param>
/// <param name="FrameTimeMs">
/// Time since the previous frame of the same swap chain, always positive. The pause while a game replaces
/// its swap chain is therefore not a slow frame.
/// </param>
/// <param name="AfterGap">
/// The capture lost the frames right before this one, so <paramref name="FrameTimeMs"/> spans the hole
/// and says nothing about the game. Statistics must leave it out; a real stutter is never marked.
/// </param>
public readonly record struct Frame(TimeSpan Time, double FrameTimeMs, bool AfterGap = false);

/// <summary>
/// One reading: loads in %, temperatures in °C, clocks in MHz, memory in MB. Null means unavailable, never 0.
/// </summary>
/// <param name="MemoryUsed">RAM in use by the whole computer, not only by the game.</param>
/// <param name="MemoryTotal">RAM available to Windows, slightly less than what is installed.</param>
public sealed record SensorReadings(
    float? CpuLoad = null,
    float? CpuTemperature = null,
    float? CpuClock = null,
    float? GpuLoad = null,
    float? GpuTemperature = null,
    float? GpuClock = null,
    float? MemoryUsed = null,
    float? MemoryTotal = null);

public readonly record struct SensorSample(TimeSpan Time, SensorReadings Readings);

/// <summary>The game went to the foreground or left it.</summary>
public readonly record struct FocusChange(TimeSpan Time, bool IsForeground);

/// <summary>What is known when a session starts.</summary>
/// <param name="TargetFps">Target in force at the time, so that old sessions keep their own.</param>
/// <param name="SafeMode">Online game: the CPU driver was not consulted.</param>
public sealed record SessionInfo(
    Guid Id, Game Game, DateTimeOffset StartedAt, double TargetFps, bool SafeMode, Hardware? Hardware = null);

/// <summary>Short product names, such as "Ryzen 7 5700X" and "Radeon RX 9060 XT". Null means unknown.</summary>
public sealed record Hardware(string? Cpu, string? Gpu);

/// <summary>Everything recorded in a session. Lists are ordered by time.</summary>
/// <param name="Duration">Total time, foreground or not.</param>
/// <param name="FocusChanges">The game counts as in the background until the first change.</param>
public sealed record SessionData(
    SessionInfo Info,
    TimeSpan Duration,
    IReadOnlyList<Frame> Frames,
    IReadOnlyList<SensorSample> Sensors,
    IReadOnlyList<FocusChange> FocusChanges);
