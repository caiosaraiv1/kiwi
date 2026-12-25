namespace SensorProbe;

/// <summary>One reading: loads in %, temperatures in °C, clocks in MHz. Null means unavailable.</summary>
public sealed record SensorSample(
    DateTimeOffset Timestamp,
    float? CpuLoad,
    float? CpuTemperature,
    float? CpuClock,
    float? GpuLoad,
    float? GpuTemperature,
    float? GpuClock);
