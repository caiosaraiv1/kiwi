using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using FpsProbe;

const string Usage = "Uso: FpsProbe <processo.exe> [--seconds N] [--out arquivo.csv]";

Console.OutputEncoding = Encoding.UTF8;

string? processName = null, csvPath = null;
double? seconds = null;
for (var i = 0; i < args.Length; i++)
{
    if (args[i] == "--seconds" && i + 1 < args.Length
        && double.TryParse(args[++i], NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && value > 0)
        seconds = value;
    else if (args[i] == "--out" && i + 1 < args.Length) csvPath = args[++i];
    else if (processName is null && !args[i].StartsWith('-')) processName = args[i];
    else return Fail(Usage);
}
if (processName is null) return Fail(Usage);

var root = FindRepositoryRoot();
csvPath = Path.GetFullPath(csvPath
    ?? Path.Combine(root, "artifacts", $"fps-{Path.GetFileNameWithoutExtension(processName)}-{DateTime.Now:yyyyMMdd-HHmmss}.csv"));

using var interrupted = new ManualResetEventSlim();
// Ctrl+C, Ctrl+Break and closing the console must still stop PresentMon and print the summary.
void Interrupt(PosixSignalContext context) { context.Cancel = true; interrupted.Set(); }
using var sigint = PosixSignalRegistration.Create(PosixSignal.SIGINT, Interrupt);
using var sigquit = PosixSignalRegistration.Create(PosixSignal.SIGQUIT, Interrupt);
using var sighup = PosixSignalRegistration.Create(PosixSignal.SIGHUP, Interrupt);

using var capture = new PresentMonCapture(Path.Combine(root, "tools", "PresentMon.exe"), processName, csvPath);
try
{
    capture.Start();
    Console.WriteLine($"Capturando {processName} (Ctrl+C para parar)...");
    var elapsed = Stopwatch.StartNew();
    while (!capture.HasExited && (seconds is null || elapsed.Elapsed.TotalSeconds < seconds))
    {
        if (interrupted.Wait(100)) break;
    }
    capture.Stop();
}
catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
{
    return Fail($"Erro: {e.Message}");
}

if (capture.ErrorOutput.Length > 0) Console.Error.WriteLine($"PresentMon:{Environment.NewLine}{capture.ErrorOutput}");
if (capture.ExitCode != 0) return Fail($"Erro: o PresentMon terminou com código {capture.ExitCode}.");

var summary = FrameSummary.FromCsv(csvPath);
if (summary is null)
    return Fail($"Erro: nenhum quadro capturado. Confira se {processName} está aberto e desenhando na tela. "
        + "Sem administrador, processos elevados ou de outra conta não são encontrados.");

Console.WriteLine($"""
    Quadros:          {summary.Frames}
    Duração:          {summary.Seconds:F2} s
    FPS médio:        {summary.AverageFps:F2}
    1% low:           {summary.OnePercentLowFps:F2} FPS
    Maior frametime:  {summary.MaxFrameMs:F2} ms
    CSV:              {csvPath}
    """);
if (summary.OtherFrames > 0)
    Console.WriteLine($"Aviso: resumo só da swap chain principal (PID {summary.ProcessId}); {summary.OtherFrames} quadros de outras ficaram de fora.");
return 0;

static int Fail(string message)
{
    Console.Error.WriteLine(message);
    return 1;
}

static string FindRepositoryRoot()
{
    for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        if (File.Exists(Path.Combine(dir.FullName, "scripts", "get-presentmon.ps1")))
            return dir.FullName;
    return Environment.CurrentDirectory;
}
