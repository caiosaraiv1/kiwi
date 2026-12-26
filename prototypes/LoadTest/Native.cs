using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace LoadTest;

/// <summary>Memory in bytes and accumulated CPU time of one process.</summary>
internal readonly record struct Usage(long WorkingSet, long PrivateWorkingSet, long PrivateBytes, double CpuSeconds);

internal static unsafe class Native
{
    private const uint QueryLimitedInformation = 0x1000;
    private const uint SnapshotProcesses = 0x2;

    /// <summary>
    /// Finds a process by executable name, optionally restricted to children of a parent.
    /// A snapshot needs no handle to the target, so it also sees elevated and protected processes.
    /// </summary>
    public static int? FindProcess(string exeName, int? parentId = null)
    {
        using var snapshot = CreateToolhelp32Snapshot(SnapshotProcesses, 0);
        if (snapshot.IsInvalid) return null;
        var entry = new ProcessEntry { Size = (uint)sizeof(ProcessEntry) };
        for (var more = Process32FirstW(snapshot, &entry); more; more = Process32NextW(snapshot, &entry))
        {
            var name = MemoryMarshal.CreateReadOnlySpanFromNullTerminated(entry.ExeFile);
            if (name.Equals(exeName, StringComparison.OrdinalIgnoreCase)
                && (parentId is null || entry.ParentProcessId == (uint)parentId))
                return (int)entry.ProcessId;
        }
        return null;
    }

    public static SafeProcessHandle? Open(int processId)
    {
        var handle = OpenProcess(QueryLimitedInformation, false, processId);
        if (!handle.IsInvalid) return handle;
        handle.Dispose();
        return null;
    }

    /// <summary>Returns null if the process has exited or cannot be queried.</summary>
    public static Usage? Query(SafeProcessHandle process)
    {
        // The EX2 layout is what carries the private working set. Windows versions without it
        // reject the size, so a failure here is never silently read as zero.
        var counters = new MemoryCounters { Size = (uint)sizeof(MemoryCounters) };
        long created, exited, kernel, user;
        if (!K32GetProcessMemoryInfo(process, &counters, counters.Size)
            || !GetProcessTimes(process, &created, &exited, &kernel, &user)
            || counters.WorkingSetSize == 0)
            return null;
        return new Usage(
            (long)counters.WorkingSetSize,
            (long)counters.PrivateWorkingSetSize,
            (long)counters.PrivateUsage,
            (kernel + user) / (double)TimeSpan.TicksPerSecond);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryCounters
    {
        public uint Size, PageFaultCount;
        public nuint PeakWorkingSetSize, WorkingSetSize;
        public nuint QuotaPeakPagedPoolUsage, QuotaPagedPoolUsage, QuotaPeakNonPagedPoolUsage, QuotaNonPagedPoolUsage;
        public nuint PagefileUsage, PeakPagefileUsage, PrivateUsage, PrivateWorkingSetSize;
        public ulong SharedCommitUsage;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessEntry
    {
        public uint Size, Usage, ProcessId;
        public nuint DefaultHeapId;
        public uint ModuleId, Threads, ParentProcessId;
        public int BasePriority;
        public uint Flags;
        public fixed char ExeFile[260];
    }

    [DllImport("kernel32.dll")]
    private static extern SafeFileHandle CreateToolhelp32Snapshot(uint flags, uint processId);

    [DllImport("kernel32.dll")]
    private static extern bool Process32FirstW(SafeFileHandle snapshot, ProcessEntry* entry);

    [DllImport("kernel32.dll")]
    private static extern bool Process32NextW(SafeFileHandle snapshot, ProcessEntry* entry);

    [DllImport("kernel32.dll")]
    private static extern SafeProcessHandle OpenProcess(uint access, bool inherit, int processId);

    [DllImport("kernel32.dll")]
    private static extern bool K32GetProcessMemoryInfo(SafeProcessHandle process, MemoryCounters* counters, uint size);

    [DllImport("kernel32.dll")]
    private static extern bool GetProcessTimes(
        SafeProcessHandle process, long* creation, long* exit, long* kernel, long* user);
}
