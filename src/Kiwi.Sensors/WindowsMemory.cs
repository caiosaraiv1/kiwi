using System.Runtime.InteropServices;

namespace Kiwi.Sensors;

/// <summary>RAM of the whole computer, in MB.</summary>
internal readonly record struct MemoryReading(float Used, float Total);

/// <summary>
/// What Task Manager shows as memory in use. It is a question to Windows about the computer: no process,
/// the game included, is opened, so it is also used in safe mode.
/// </summary>
internal static partial class WindowsMemory
{
    private const float BytesPerMegabyte = 1024 * 1024;

    public static MemoryReading? Read()
    {
        var status = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
        return GlobalMemoryStatusEx(ref status)
            ? new MemoryReading(
                (status.TotalPhysical - status.AvailablePhysical) / BytesPerMegabyte,
                status.TotalPhysical / BytesPerMegabyte)
            : null;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatus
    {
        public uint Length, Load;
        public ulong TotalPhysical, AvailablePhysical, TotalPageFile, AvailablePageFile;
        public ulong TotalVirtual, AvailableVirtual, AvailableExtendedVirtual;
    }

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GlobalMemoryStatusEx(ref MemoryStatus status);
}
