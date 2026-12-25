using LibreHardwareMonitor.Hardware;

namespace SensorProbe;

public sealed class SensorReader : IDisposable
{
    private readonly Computer _computer = new() { IsCpuEnabled = true, IsGpuEnabled = true };
    private readonly IHardware? _cpu;
    private readonly IHardware? _gpu;

    public SensorReader()
    {
        _computer.Open();
        _cpu = _computer.Hardware.FirstOrDefault(h => h.HardwareType == HardwareType.Cpu);

        // An integrated GPU is listed alongside the discrete one, in no guaranteed order.
        // The one with the most dedicated memory is the one games run on.
        _gpu = _computer.Hardware
            .Where(h => h.HardwareType is HardwareType.GpuAmd or HardwareType.GpuNvidia or HardwareType.GpuIntel)
            .MaxBy(DedicatedMemory);
    }

    public SensorSample Read()
    {
        Update(_cpu);
        Update(_gpu);

        return new SensorSample(
            DateTimeOffset.Now,
            CpuLoad: Load(_cpu, "CPU Total"),
            // Tctl/Tdie is the name on Zen 2/3 parts without a Tctl offset, such as the 5700X.
            CpuTemperature: Positive(_cpu, SensorType.Temperature, "Core (Tctl/Tdie)"),
            // Not the "Effective" variant: that one averages in halted time and reads far
            // below the clock shown by Adrenalin.
            CpuClock: Positive(_cpu, SensorType.Clock, "Cores (Average)"),
            // "GPU Core" is the driver's own graphics activity. "D3D 3D" is only the Windows
            // 3D engine (no compute queues), so it is just the fallback.
            GpuLoad: Load(_gpu, "GPU Core") ?? Load(_gpu, "D3D 3D"),
            // Edge temperature, not "GPU Hot Spot": it is what Adrenalin calls GPU temperature.
            GpuTemperature: Positive(_gpu, SensorType.Temperature, "GPU Core"),
            GpuClock: Positive(_gpu, SensorType.Clock, "GPU Core"));
    }

    /// <summary>Raw dump of everything the library exposes, unfiltered.</summary>
    public IEnumerable<string> ListSensors()
    {
        foreach (var hardware in _computer.Hardware)
        {
            Update(hardware);
            yield return $"{hardware.HardwareType} | {hardware.Name} | {hardware.Identifier}" +
                (hardware == _cpu || hardware == _gpu ? " [usado]" : "");

            foreach (var sensor in hardware.Sensors.OrderBy(s => s.SensorType).ThenBy(s => s.Index))
            {
                yield return $"  {sensor.SensorType,-12} {sensor.Name,-32} {sensor.Value?.ToString() ?? "null"}";
            }
        }
    }

    public void Dispose() => _computer.Close();

    private static void Update(IHardware? hardware)
    {
        if (hardware is null) return;
        hardware.Update();

        // The library keeps a day of history per sensor by default, which only costs memory
        // here. Done after every update because sensors can appear late.
        foreach (var sensor in hardware.Sensors) sensor.ValuesTimeWindow = TimeSpan.Zero;
    }

    private static float? Value(IHardware? hardware, SensorType type, string name) =>
        hardware?.Sensors.FirstOrDefault(s => s.SensorType == type && s.Name == name)?.Value;

    // Idle is a real 0.
    private static float? Load(IHardware? hardware, string name) =>
        Value(hardware, SensorType.Load, name) is { } v && float.IsFinite(v) && v >= 0 ? v : null;

    // Without the kernel driver the library reports 0 or NaN instead of nothing.
    private static float? Positive(IHardware? hardware, SensorType type, string name) =>
        Value(hardware, type, name) is { } v && float.IsFinite(v) && v > 0 ? v : null;

    private static float DedicatedMemory(IHardware hardware)
    {
        Update(hardware);
        return Value(hardware, SensorType.SmallData, "GPU Memory Total")
            ?? Value(hardware, SensorType.SmallData, "D3D Dedicated Memory Total")
            ?? 0;
    }
}
