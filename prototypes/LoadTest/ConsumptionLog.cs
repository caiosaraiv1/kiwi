using System.Globalization;
using Microsoft.Win32.SafeHandles;

namespace LoadTest;

/// <summary>Appends one CSV row per measured process at each sample.</summary>
internal sealed class ConsumptionLog : IDisposable
{
    private readonly StreamWriter _csv;
    private readonly List<(string Name, SafeProcessHandle Handle)> _processes = [];

    public ConsumptionLog(string path)
    {
        _csv = new StreamWriter(path) { AutoFlush = true };
        _csv.WriteLine("elapsed_s,process,working_set,private_working_set,private_bytes,cpu_seconds,gc_count,managed_heap");
    }

    public bool Tracks(string name) => _processes.Exists(p => p.Name == name);

    public void Track(string name, int processId)
    {
        if (Native.Open(processId) is { } handle) _processes.Add((name, handle));
    }

    /// <summary>Writes the sample and returns the private working set of all processes together.</summary>
    public long Sample(double elapsedSeconds)
    {
        long total = 0;
        foreach (var (name, handle) in _processes)
        {
            if (Native.Query(handle) is not { } usage) continue;
            total += usage.PrivateWorkingSet;
            // GC figures exist only for this process; they explain sawtooth patterns in its memory.
            var host = name == "host";
            _csv.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"{elapsedSeconds:F1},{name},{usage.WorkingSet},{usage.PrivateWorkingSet},{usage.PrivateBytes},{usage.CpuSeconds:F4},{(host ? GC.CollectionCount(0) : "")},{(host ? GC.GetTotalMemory(false) : "")}"));
        }
        return total;
    }

    public void Dispose()
    {
        _csv.Dispose();
        foreach (var (_, handle) in _processes) handle.Dispose();
    }
}
