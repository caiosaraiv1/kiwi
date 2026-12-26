using LibreHardwareMonitor.Hardware;

namespace Kiwi.Sensors;

/// <summary>One processor or GPU, as far as the reader needs it.</summary>
internal interface ISensorPart
{
    string Name { get; }

    /// <summary>Refreshes the values. They stay as they are until the next call.</summary>
    void Update();

    /// <summary>The raw value, which may be 0 or NaN when there is nothing to report.</summary>
    float? Value(SensorType type, string name);
}

internal interface ISensorLibrary : IDisposable
{
    /// <summary>Loads the library's processor support, which may use the kernel driver.</summary>
    ISensorPart? OpenCpu();

    IReadOnlyList<ISensorPart> OpenGpus();
}

/// <summary>Processor clock that needs no driver.</summary>
internal interface ICpuClock : IDisposable
{
    /// <summary>Average MHz since the previous call, or since creation.</summary>
    float? Read();
}
