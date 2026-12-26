namespace Kiwi.Detection;

/// <param name="Name">File name of the executable, without the folder.</param>
internal readonly record struct ProcessEntry(int Id, int ParentId, string Name);

/// <summary>What detection needs from the running system.</summary>
internal interface ISystem
{
    int CurrentProcessId { get; }

    void GetProcesses(List<ProcessEntry> processes);

    /// <summary>Full path of the executable, or null if it cannot be read.</summary>
    string? GetProcessPath(int processId);

    /// <summary>Processes that own a visible top-level window.</summary>
    void GetWindowProcesses(HashSet<int> processIds);

    /// <summary>Zero if there is no foreground window.</summary>
    int GetForegroundProcess();

    /// <summary>Product name or description from the version information of the file.</summary>
    string? GetProductName(string path);
}
