using LibreHardwareMonitor.Hardware;

namespace Kiwi.Sensors;

internal sealed class LibreHardwareLibrary : ISensorLibrary
{
    // Everything starts disabled, so that each part is enabled, and can fail, on its own.
    private readonly Computer _computer = new();

    public LibreHardwareLibrary() => _computer.Open();

    public ISensorPart? OpenCpu()
    {
        _computer.IsCpuEnabled = true;
        var cpu = _computer.Hardware.FirstOrDefault(h => h.HardwareType == HardwareType.Cpu);
        return cpu is null ? null : new Part(cpu);
    }

    public IReadOnlyList<ISensorPart> OpenGpus()
    {
        try
        {
            _computer.IsGpuEnabled = true;
        }
        catch (Exception)
        {
            // One vendor's support failing leaves the GPUs already found in the list.
        }

        return _computer.Hardware
            .Where(h => h.HardwareType is HardwareType.GpuAmd or HardwareType.GpuNvidia or HardwareType.GpuIntel)
            .Select(h => new Part(h))
            .ToList();
    }

    public void Dispose() => _computer.Close();

    private sealed class Part(IHardware hardware) : ISensorPart
    {
        public string Name => hardware.Name;

        public void Update()
        {
            hardware.Update();

            // The library keeps a day of history per sensor by default, which only costs memory
            // here. Done after every update because sensors can appear late.
            foreach (var sensor in hardware.Sensors) sensor.ValuesTimeWindow = TimeSpan.Zero;
        }

        public float? Value(SensorType type, string name)
        {
            foreach (var sensor in hardware.Sensors)
            {
                if (sensor.SensorType == type && sensor.Name == name) return sensor.Value;
            }

            return null;
        }
    }
}
