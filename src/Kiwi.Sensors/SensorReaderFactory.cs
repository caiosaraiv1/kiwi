using Kiwi.Core.Contracts;
using Kiwi.Core.Models;
using LibreHardwareMonitor.Hardware;
using Microsoft.Win32;
using Hardware = Kiwi.Core.Models.Hardware;

namespace Kiwi.Sensors;

/// <summary>
/// Sensors through LibreHardwareMonitor. Keep one reader open at a time: the library has global state
/// that closing any reader releases.
/// </summary>
public sealed class SensorReaderFactory : ISensorReaderFactory
{
    private readonly Func<ISensorLibrary> _openLibrary;
    private readonly Func<ICpuClock> _openCpuClock;
    private readonly Func<string?> _processorName;
    private readonly Func<MemoryReading?> _readMemory;

    public SensorReaderFactory()
        : this(() => new LibreHardwareLibrary(), () => new PerformanceCounterClock(), ReadProcessorName,
            WindowsMemory.Read)
    {
    }

    internal SensorReaderFactory(
        Func<ISensorLibrary> openLibrary, Func<ICpuClock> openCpuClock, Func<string?> processorName,
        Func<MemoryReading?> readMemory)
    {
        _openLibrary = openLibrary;
        _openCpuClock = openCpuClock;
        _processorName = processorName;
        _readMemory = readMemory;
    }

    public ISensorReader Open(bool safeMode)
    {
        var library = Try(_openLibrary);

        // The processor goes first: the library only lists Intel GPUs when it is already open.
        var cpu = safeMode || library is null ? null : Try(library.OpenCpu);
        var gpu = library is null ? null : Try(() => MainGpu(library.OpenGpus()));
        var cpuClock = safeMode ? null : Try(_openCpuClock);

        var hardware = new Hardware(
            HardwareNames.Cpu(Try(_processorName)),
            HardwareNames.Gpu(gpu is null ? null : Try(() => gpu.Name)));
        return new SensorReader(hardware, library, cpu, gpu, cpuClock, _readMemory);
    }

    // An integrated GPU is listed alongside the discrete one, in no guaranteed order.
    // The one with the most dedicated memory is the one games run on.
    private static ISensorPart? MainGpu(IReadOnlyList<ISensorPart> gpus) => gpus.MaxBy(DedicatedMemory);

    private static float DedicatedMemory(ISensorPart gpu)
    {
        try
        {
            gpu.Update();
            return gpu.Value(SensorType.SmallData, "GPU Memory Total")
                ?? gpu.Value(SensorType.SmallData, "D3D Dedicated Memory Total")
                ?? 0;
        }
        catch (Exception)
        {
            return 0;
        }
    }

    private static string? ReadProcessorName()
    {
        using var key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
        return key?.GetValue("ProcessorNameString") as string;
    }

    // Whatever cannot be opened is left out: a session without a sensor is still worth recording.
    private static T? Try<T>(Func<T> open)
    {
        try
        {
            return open();
        }
        catch (Exception)
        {
            return default;
        }
    }
}
