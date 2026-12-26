using System.ComponentModel;
using System.Diagnostics;

namespace Kiwi.Capture;

/// <summary>PresentMon as a hidden child, writing the CSV of one game to its standard output.</summary>
internal sealed class PresentMonProcess : ICaptureProcess
{
    private readonly string _path;
    private readonly string _session = EtwSessions.NewName();
    private readonly Process _process;
    private readonly KillOnCloseJob _job;
    private readonly Task<bool> _denied;
    private Task? _stopping;

    private PresentMonProcess(string path, int gameProcessId)
    {
        _path = path;
        var info = EtwSessions.HiddenProcess(path,
            // By id, PresentMon also sees elevated games and other accounts; by name it would not.
            "--process_id", gameProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "--output_stdout",
            "--no_console_stats",
            "--session_name", _session,
            "--qpc_time",
            // Not needed for frame times; less tracking means less overhead.
            "--no_track_gpu",
            "--no_track_input");
        info.RedirectStandardOutput = true;
        info.RedirectStandardError = true;

        _process = Process.Start(info)!;
        try
        {
            _job = new KillOnCloseJob(_process);
        }
        catch
        {
            _process.Kill();
            _process.Dispose();
            throw;
        }
        _denied = ReadErrorsAsync(_process.StandardError);
        // The stream Process gives has its own buffer, on top of the reader's, and allocates per read.
        var pipe = (FileStream)_process.StandardOutput.BaseStream;
        Output = new FileStream(pipe.SafeFileHandle, FileAccess.Read, bufferSize: 0);
    }

    /// <exception cref="Win32Exception">The process could not be started.</exception>
    public static PresentMonProcess Start(string path, int gameProcessId) => new(path, gameProcessId);

    public Stream Output { get; }

    public Task StopAsync()
    {
        lock (_session) return _stopping ??= Task.Run(Stop);
    }

    public Task<bool> WasDeniedAsync() => _denied;

    public async ValueTask DisposeAsync()
    {
        // Nobody will read the rest, and PresentMon must not block on a full pipe while stopping.
        var drain = Output.CopyToAsync(Stream.Null);
        await StopAsync().ConfigureAwait(false);
        await Task.WhenAny(Task.WhenAll(drain, _denied), Task.Delay(TimeSpan.FromSeconds(5))).ConfigureAwait(false);
        _job.Dispose();
        _process.Dispose();
    }

    private void Stop()
    {
        // Stopping the ETW session is what makes PresentMon flush and exit. Retried because the session
        // may not exist yet right after the start.
        for (var attempt = 0; attempt < 5 && !_process.HasExited; attempt++)
        {
            EtwSessions.Stop(_path, _session);
            _process.WaitForExit(1000);
        }

        if (!_process.HasExited)
        {
            _process.Kill();
            _process.WaitForExit();
        }

        // A PresentMon that was killed or crashed leaves its session running.
        if (_process.ExitCode != 0) EtwSessions.Stop(_path, _session);
    }

    private static async Task<bool> ReadErrorsAsync(StreamReader error)
    {
        var denied = false;
        while (await error.ReadLineAsync().ConfigureAwait(false) is { } line)
            denied |= line.Contains("access denied", StringComparison.OrdinalIgnoreCase);
        return denied;
    }
}
