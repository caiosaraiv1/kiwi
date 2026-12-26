using LibreHardwareMonitor.Hardware;

namespace Kiwi.Sensors.Tests;

internal sealed class FakePart(string name) : ISensorPart
{
    private readonly Dictionary<(SensorType, string), float?> _values = [];

    public string Name => name;

    public bool Throws { get; set; }

    public int Updates { get; private set; }

    public FakePart With(SensorType type, string sensor, float? value)
    {
        _values[(type, sensor)] = value;
        return this;
    }

    public void Update()
    {
        if (Throws) throw new InvalidOperationException("Broken part.");
        Updates++;
    }

    public float? Value(SensorType type, string sensor) => _values.GetValueOrDefault((type, sensor));
}

internal sealed class FakeLibrary : ISensorLibrary
{
    public FakePart? Cpu { get; init; }

    public List<FakePart> Gpus { get; init; } = [];

    public bool CpuThrows { get; init; }

    public bool GpuThrows { get; init; }

    public List<string> Calls { get; } = [];

    public ISensorPart? OpenCpu()
    {
        Calls.Add("cpu");
        return CpuThrows ? throw new InvalidOperationException("No CPU support.") : Cpu;
    }

    public IReadOnlyList<ISensorPart> OpenGpus()
    {
        Calls.Add("gpu");
        return GpuThrows ? throw new InvalidOperationException("No GPU support.") : Gpus;
    }

    public void Dispose() => Calls.Add("dispose");
}

internal sealed class FakeClock(float? mhz) : ICpuClock
{
    public int Reads { get; private set; }

    public bool Disposed { get; private set; }

    public float? Read()
    {
        Reads++;
        return mhz;
    }

    public void Dispose() => Disposed = true;
}
