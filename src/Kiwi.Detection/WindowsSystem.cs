using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Kiwi.Detection;

/// <summary>
/// No elevation needed. The only handle opened to another process asks for limited information, once,
/// to read its path.
/// </summary>
internal sealed unsafe partial class WindowsSystem : ISystem
{
    private const uint SnapshotProcesses = 0x2;
    private const uint QueryLimitedInformation = 0x1000;
    private const int ExtendedStyle = -20;
    private const long ToolWindow = 0x80;

    // One string per distinct executable name, so that a poll does not allocate.
    private readonly Dictionary<string, string>.AlternateLookup<ReadOnlySpan<char>> _names =
        new Dictionary<string, string>(StringComparer.Ordinal).GetAlternateLookup<ReadOnlySpan<char>>();

    public int CurrentProcessId => Environment.ProcessId;

    public void GetProcesses(List<ProcessEntry> processes)
    {
        processes.Clear();
        var snapshot = CreateToolhelp32Snapshot(SnapshotProcesses, 0);
        if (snapshot == -1)
        {
            throw new System.ComponentModel.Win32Exception();
        }

        try
        {
            var entry = new NativeProcessEntry { Size = (uint)sizeof(NativeProcessEntry) };
            for (var more = Process32First(snapshot, &entry); more; more = Process32Next(snapshot, &entry))
            {
                var name = MemoryMarshal.CreateReadOnlySpanFromNullTerminated(entry.ExeFile);
                if (!_names.TryGetValue(name, out var cached))
                {
                    cached = name.ToString();
                    _names[name] = cached;
                }

                processes.Add(new ProcessEntry((int)entry.ProcessId, (int)entry.ParentProcessId, cached));
            }
        }
        finally
        {
            CloseHandle(snapshot);
        }
    }

    public string? GetProcessPath(int processId)
    {
        var process = OpenProcess(QueryLimitedInformation, false, (uint)processId);
        if (process == 0)
        {
            return null;
        }

        try
        {
            const int Capacity = 1024;
            var buffer = stackalloc char[Capacity];
            var length = (uint)Capacity;
            return QueryFullProcessImageName(process, 0, buffer, &length) ? new string(buffer, 0, (int)length) : null;
        }
        finally
        {
            CloseHandle(process);
        }
    }

    public void GetWindowProcesses(HashSet<int> processIds)
    {
        processIds.Clear();
        for (nint window = 0; (window = FindWindowEx(0, window, null, null)) != 0;)
        {
            if (IsWindowVisible(window) && (GetWindowLongPtr(window, ExtendedStyle) & ToolWindow) == 0)
            {
                processIds.Add(GetOwner(window));
            }
        }
    }

    public int GetForegroundProcess()
    {
        var window = GetForegroundWindow();
        return window == 0 ? 0 : GetOwner(window);
    }

    public string? GetProductName(string path)
    {
        try
        {
            var info = FileVersionInfo.GetVersionInfo(path);
            return string.IsNullOrWhiteSpace(info.ProductName) ? info.FileDescription : info.ProductName;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static int GetOwner(nint window)
    {
        // A Store app's window belongs to ApplicationFrameHost; the app itself owns a child of it.
        var child = FindWindowEx(window, 0, "Windows.UI.Core.CoreWindow", null);
        uint processId;
        GetWindowThreadProcessId(child != 0 ? child : window, &processId);
        return (int)processId;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeProcessEntry
    {
        public uint Size;
        public uint Usage;
        public uint ProcessId;
        public nuint DefaultHeapId;
        public uint ModuleId;
        public uint Threads;
        public uint ParentProcessId;
        public int BasePriority;
        public uint Flags;
        public fixed char ExeFile[260];
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial nint CreateToolhelp32Snapshot(uint flags, uint processId);

    [LibraryImport("kernel32.dll", EntryPoint = "Process32FirstW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool Process32First(nint snapshot, NativeProcessEntry* entry);

    [LibraryImport("kernel32.dll", EntryPoint = "Process32NextW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool Process32Next(nint snapshot, NativeProcessEntry* entry);

    [LibraryImport("kernel32.dll")]
    private static partial nint OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inheritHandle, uint processId);

    [LibraryImport("kernel32.dll", EntryPoint = "QueryFullProcessImageNameW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool QueryFullProcessImageName(nint process, uint flags, char* path, uint* length);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(nint handle);

    [LibraryImport("user32.dll", EntryPoint = "FindWindowExW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint FindWindowEx(nint parent, nint after, string? className, string? title);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsWindowVisible(nint window);

    [LibraryImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static partial nint GetWindowLongPtr(nint window, int index);

    [LibraryImport("user32.dll")]
    private static partial nint GetForegroundWindow();

    [LibraryImport("user32.dll")]
    private static partial uint GetWindowThreadProcessId(nint window, uint* processId);
}
