using System.ComponentModel;
using System.Diagnostics;

namespace Kiwi.Capture;

internal static class GameProcess
{
    /// <summary>
    /// Completes when the process is gone. PresentMon does not notice it without elevation.
    /// </summary>
    public static async Task WaitForExitAsync(int processId, CancellationToken cancellationToken)
    {
        try
        {
            using var process = Process.GetProcessById(processId);
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (ArgumentException)
        {
            // Already gone.
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException)
        {
            // Not allowed to wait on it (another account, protected process): look now and then.
            while (IsRunning(processId))
                await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken).ConfigureAwait(false);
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
