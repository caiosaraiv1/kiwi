using System.ComponentModel;
using System.Diagnostics;

namespace Kiwi.Capture;

/// <summary>Naming and cleanup of the ETW sessions created through PresentMon.</summary>
internal static class EtwSessions
{
    private const string Prefix = "KiwiFps_";

    // The owner PID is part of the name so that a later run can tell which sessions are orphans.
    public static string NewName() => $"{Prefix}{Environment.ProcessId}_{Guid.NewGuid():N}";

    public static ProcessStartInfo HiddenProcess(string path, params string[] arguments)
    {
        var info = new ProcessStartInfo(path) { UseShellExecute = false, CreateNoWindow = true };
        foreach (var argument in arguments) info.ArgumentList.Add(argument);
        return info;
    }

    /// <summary>Best effort: a session that cannot be stopped now is an orphan for the next run.</summary>
    public static void Stop(string presentMonPath, string sessionName)
    {
        try
        {
            using var process = Process.Start(HiddenProcess(presentMonPath,
                "--session_name", sessionName, "--terminate_existing_session"))!;
            if (!process.WaitForExit(5000)) process.Kill();
        }
        catch (Win32Exception)
        {
        }
    }

    /// <summary>
    /// Stops sessions left by a host that was killed before it could clean up.
    /// The kill-on-close job ends the PresentMon child in that case, but not its ETW session.
    /// </summary>
    public static void StopOrphans(string presentMonPath)
    {
        var info = HiddenProcess(Path.Combine(Environment.SystemDirectory, "logman.exe"), "query", "-ets");
        info.RedirectStandardOutput = true;
        using var logman = Process.Start(info)!;
        var listing = logman.StandardOutput.ReadToEnd();
        logman.WaitForExit();

        // The listing is localized, but each row starts with the session name.
        foreach (var line in listing.Split('\n'))
        {
            if (!line.StartsWith(Prefix, StringComparison.Ordinal)) continue;
            var name = line.Split(' ', 2)[0].Trim();
            if (int.TryParse(name.Split('_')[1], out var owner) && !IsRunning(owner))
                Stop(presentMonPath, name);
        }
    }

    private static bool IsRunning(int processId)
    {
        try
        {
            using var process = Process.GetProcessById(processId);
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }
}
