using System.Diagnostics;
using System.Text;

namespace FpsProbe;

/// <summary>Runs PresentMon as a hidden child and streams its CSV frames to a file.</summary>
public sealed class PresentMonCapture : IDisposable
{
    private const int MaxErrorLines = 50;
    private static readonly string[] RequiredColumns = ["Application", "ProcessID", "SwapChainAddress", "MsBetweenPresents"];

    private readonly string _presentMonPath;
    private readonly string _processName;
    private readonly string _csvPath;
    private readonly Queue<string> _errorLines = new();
    private readonly object _stopLock = new();

    private Process? _process;
    private KillOnCloseJob? _job;
    private StreamWriter? _csv;
    private Task _readers = Task.CompletedTask;
    private string _sessionName = "";
    private long _frameCount;
    private bool _stopped;

    public PresentMonCapture(string presentMonPath, string processName, string csvPath)
    {
        _presentMonPath = Path.GetFullPath(presentMonPath);
        _processName = processName;
        _csvPath = Path.GetFullPath(csvPath);
    }

    public long FrameCount => Interlocked.Read(ref _frameCount);

    /// <summary>PID of the PresentMon child, or null before <see cref="Start"/>.</summary>
    public int? ProcessId { get; private set; }

    public bool HasExited { get; private set; }

    /// <summary>PresentMon exit code, available after <see cref="Stop"/>.</summary>
    public int? ExitCode { get; private set; }

    /// <summary>Last lines of PresentMon's stderr (warnings included) and of capture failures.</summary>
    public string ErrorOutput
    {
        get { lock (_errorLines) return string.Join(Environment.NewLine, _errorLines); }
    }

    public void Start()
    {
        if (_process is not null || _stopped) throw new InvalidOperationException("A captura só pode ser iniciada uma vez.");
        if (!File.Exists(_presentMonPath))
            throw new FileNotFoundException($"PresentMon não encontrado em {_presentMonPath}. Rode scripts/get-presentmon.ps1.", _presentMonPath);

        EtwSessions.StopOrphans(_presentMonPath);
        _sessionName = EtwSessions.NewName();

        Directory.CreateDirectory(Path.GetDirectoryName(_csvPath)!);
        _csv = new StreamWriter(_csvPath, append: false, new UTF8Encoding(false), bufferSize: 64 * 1024);

        var info = EtwSessions.HiddenProcess(_presentMonPath,
            "--process_name", _processName,
            "--output_stdout",
            "--no_console_stats",
            "--session_name", _sessionName,
            "--terminate_on_proc_exit",
            // Not needed for FPS; less tracking means less overhead.
            "--no_track_gpu",
            "--no_track_input");
        info.RedirectStandardOutput = true;
        info.RedirectStandardError = true;
        // Observed: 8-bit text on a pipe, but UTF-16 with a BOM when redirected to a file.
        // The reader switches by itself if a BOM shows up.
        info.StandardOutputEncoding = Encoding.UTF8;
        info.StandardErrorEncoding = Encoding.UTF8;

        try
        {
            _process = Process.Start(info)!;
            ProcessId = _process.Id;
            _job = new KillOnCloseJob(_process);
            var output = _process.StandardOutput;
            var error = _process.StandardError;
            var process = _process;
            _readers = Task.WhenAll(
                Task.Run(() => ReadFrames(output)),
                Task.Run(() => ReadErrors(error)),
                Task.Run(() => { process.WaitForExit(); HasExited = true; }));
        }
        catch
        {
            Stop();
            throw;
        }
    }

    public void Stop()
    {
        lock (_stopLock)
        {
            if (_stopped) return;
            _stopped = true;

            if (_process is not null)
            {
                // Stopping the ETW session is what makes PresentMon flush and exit. Retry because
                // the session may not exist yet if Stop comes right after Start.
                for (var attempt = 0; attempt < 5 && !_process.HasExited; attempt++)
                {
                    EtwSessions.Stop(_presentMonPath, _sessionName);
                    _process.WaitForExit(1000);
                }
                if (!_process.HasExited)
                {
                    _process.Kill();
                    _process.WaitForExit();
                    // A killed PresentMon leaves its ETW session running.
                    EtwSessions.Stop(_presentMonPath, _sessionName);
                }
                _readers.Wait(TimeSpan.FromSeconds(5));
                ExitCode = _process.ExitCode;
                HasExited = true;
                // If PresentMon crashed by itself, its session is still there.
                if (ExitCode != 0) EtwSessions.Stop(_presentMonPath, _sessionName);
                _process.Dispose();
                _job?.Dispose();
            }
            _csv?.Dispose();
        }
    }

    public void Dispose() => Stop();

    private void ReadFrames(StreamReader output)
    {
        try
        {
            var header = output.ReadLine();
            if (header is null) return;
            var columns = header.Split(',');
            var missing = RequiredColumns.Except(columns).ToArray();
            if (missing.Length > 0)
            {
                AddError($"Colunas ausentes no CSV do PresentMon: {string.Join(", ", missing)}");
                output.ReadToEnd();
                return;
            }
            _csv!.WriteLine(header);
            while (output.ReadLine() is { } line)
            {
                // Skips a line truncated by PresentMon dying mid-write.
                if (line.AsSpan().Count(',') != columns.Length - 1) continue;
                _csv.WriteLine(line);
                Interlocked.Increment(ref _frameCount);
            }
        }
        catch (IOException e)
        {
            AddError($"Falha ao gravar {_csvPath}: {e.Message}");
            // Keep draining so PresentMon never blocks on a full pipe.
            output.ReadToEnd();
        }
    }

    private void ReadErrors(StreamReader error)
    {
        while (error.ReadLine() is { } line) AddError(line);
    }

    private void AddError(string line)
    {
        lock (_errorLines)
        {
            _errorLines.Enqueue(line);
            if (_errorLines.Count > MaxErrorLines) _errorLines.Dequeue();
        }
    }
}
