using Kiwi.Core.Contracts;
using Kiwi.Core.Models;
using LibreHardwareMonitor.Hardware;
using Hardware = Kiwi.Core.Models.Hardware;

namespace Kiwi.Sensors;

internal sealed class SensorReader(
    Hardware hardware, ISensorLibrary? library, ISensorPart? cpu, ISensorPart? gpu, ICpuClock? cpuClock,
    Func<MemoryReading?> readMemory)
    : ISensorReader
{
    // Reading a closed library can crash the process, so Read and Dispose must not overlap.
    private readonly Lock _gate = new();
    private bool _disposed;

    public Hardware Hardware => hardware;

    public SensorReadings Read()
    {
        lock (_gate)
        {
            if (_disposed) return new SensorReadings();

            var processor = Update(cpu);
            var graphics = Update(gpu);
            var memory = Memory();

            return new SensorReadings(
                CpuLoad: Load(processor, "CPU Total"),
                // Tctl/Tdie is the name on Zen 2/3 parts without a Tctl offset, such as the 5700X.
                CpuTemperature: Positive(processor, SensorType.Temperature, "Core (Tctl/Tdie)"),
                // Not the "Effective" variant: that one averages in halted time and reads far
                // below the clock shown by Adrenalin.
                CpuClock: Positive(processor, SensorType.Clock, "Cores (Average)") ?? WindowsClock(),
                // "GPU Core" is the driver's own graphics activity. "D3D 3D" is only the Windows
                // 3D engine (no compute queues), so it is just the fallback.
                GpuLoad: Load(graphics, "GPU Core") ?? Load(graphics, "D3D 3D"),
                // Edge temperature, not "GPU Hot Spot": it is what Adrenalin calls GPU temperature.
                GpuTemperature: Positive(graphics, SensorType.Temperature, "GPU Core"),
                GpuClock: Positive(graphics, SensorType.Clock, "GPU Core"),
                MemoryUsed: memory?.Used,
                MemoryTotal: memory?.Total);
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            Release(cpuClock);
            Release(library);
        }
    }

    /// <summary>Returns null if the part cannot be refreshed, so that stale values are not reported.</summary>
    private static ISensorPart? Update(ISensorPart? part)
    {
        try
        {
            part?.Update();
            return part;
        }
        catch (Exception)
        {
            return null;
        }
    }

    // Idle is a real 0.
    private static float? Load(ISensorPart? part, string name) =>
        Value(part, SensorType.Load, name) is { } v && v >= 0 ? v : null;

    // Without the kernel driver, or with a sleeping GPU, the library reports 0 instead of nothing.
    private static float? Positive(ISensorPart? part, SensorType type, string name) =>
        Value(part, type, name) is { } v && v > 0 ? v : null;

    private static float? Value(ISensorPart? part, SensorType type, string name)
    {
        try
        {
            return part?.Value(type, name) is { } v && float.IsFinite(v) ? v : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private float? WindowsClock()
    {
        try
        {
            return cpuClock?.Read() is { } v && float.IsFinite(v) && v > 0 ? v : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private MemoryReading? Memory()
    {
        try
        {
            return readMemory();
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static void Release(IDisposable? resource)
    {
        try
        {
            resource?.Dispose();
        }
        catch (Exception)
        {
            // The session is over; there is nothing left to protect.
        }
    }
}
