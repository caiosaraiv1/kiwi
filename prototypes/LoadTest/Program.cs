using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using FpsProbe;
using LoadTest;
using SensorProbe;

const string Usage = "Uso: LoadTest <processo.exe> [--minutes N] [--out-dir pasta]";
const int TickSeconds = 2;       // sensor sampling and check that the game is still there
const int ConsumptionTicks = 5;  // every 10 s
const int ProgressTicks = 30;    // every minute

Console.OutputEncoding = Encoding.UTF8;

string? processName = null, outDir = null;
double? minutes = null;
for (var i = 0; i < args.Length; i++)
{
    if (args[i] == "--minutes" && i + 1 < args.Length
        && double.TryParse(args[++i], NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && value > 0)
        minutes = value;
    else if (args[i] == "--out-dir" && i + 1 < args.Length) outDir = args[++i];
    else if (processName is null && !args[i].StartsWith('-')) processName = args[i];
    else
    {
        Console.Error.WriteLine(Usage);
        return 1;
    }
}
if (processName is null)
{
    Console.Error.WriteLine(Usage);
    return 1;
}
if (!processName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) processName += ".exe";

var root = FindRepositoryRoot();
outDir = Path.GetFullPath(outDir
    ?? Path.Combine(root, "artifacts", $"load-{Path.GetFileNameWithoutExtension(processName)}-{DateTime.Now:yyyyMMdd-HHmmss}"));
var presentMonPath = Path.Combine(root, "tools", "PresentMon.exe");
// Checked before waiting: failing only once the game is up would lose the session.
if (!File.Exists(presentMonPath))
{
    Console.Error.WriteLine($"Erro: PresentMon não encontrado em {presentMonPath}. Rode scripts/get-presentmon.ps1.");
    return 1;
}
var framesPath = Path.Combine(outDir, "frames.csv");
var consumptionPath = Path.Combine(outDir, "consumption.csv");

using var interrupted = new ManualResetEventSlim();
void Interrupt(PosixSignalContext context) { context.Cancel = true; interrupted.Set(); }
using var sigint = PosixSignalRegistration.Create(PosixSignal.SIGINT, Interrupt);
using var sigquit = PosixSignalRegistration.Create(PosixSignal.SIGQUIT, Interrupt);
using var sighup = PosixSignalRegistration.Create(PosixSignal.SIGHUP, Interrupt);

if (Native.FindProcess(processName) is null)
{
    Console.WriteLine($"Aguardando {processName} abrir (Ctrl+C para cancelar)...");
    while (Native.FindProcess(processName) is null)
        if (interrupted.Wait(TimeSpan.FromSeconds(TickSeconds))) return 0;
}

Directory.CreateDirectory(outDir);
using var capture = new PresentMonCapture(presentMonPath, processName, framesPath);
string stopReason;
try
{
    using var sensors = new SensorReader();
    using var sensorCsv = new StreamWriter(Path.Combine(outDir, "sensors.csv")) { AutoFlush = true };
    sensorCsv.WriteLine("timestamp,cpu_load,cpu_temperature,cpu_clock,gpu_load,gpu_temperature,gpu_clock");
    using var consumption = new ConsumptionLog(consumptionPath);

    capture.Start();
    consumption.Track("host", Environment.ProcessId);
    consumption.Track("presentmon", capture.ProcessId!.Value);
    Console.WriteLine($"Medindo {processName} (Ctrl+C para parar). Saída em {outDir}");

    var clock = Stopwatch.StartNew();
    consumption.Sample(0);
    for (var tick = 1; ; tick++)
    {
        var wait = TimeSpan.FromSeconds(tick * TickSeconds) - clock.Elapsed;
        if (interrupted.Wait(wait > TimeSpan.Zero ? wait : TimeSpan.Zero)) { stopReason = "interrompido pelo usuário"; break; }
        if (capture.HasExited) { stopReason = "o PresentMon terminou sozinho"; break; }
        // PresentMon does not notice the game exiting when not elevated.
        if (Native.FindProcess(processName) is null) { stopReason = "o jogo fechou"; break; }
        if (clock.Elapsed.TotalMinutes >= minutes) { stopReason = "tempo pedido atingido"; break; }

        var sample = sensors.Read();
        sensorCsv.WriteLine(string.Join(',',
            sample.Timestamp.ToString("O", CultureInfo.InvariantCulture),
            Field(sample.CpuLoad), Field(sample.CpuTemperature), Field(sample.CpuClock),
            Field(sample.GpuLoad), Field(sample.GpuTemperature), Field(sample.GpuClock)));

        if (tick % ConsumptionTicks != 0) continue;

        // PresentMon gets a console host of its own, which also counts against the limit.
        if (!consumption.Tracks("conhost") && Native.FindProcess("conhost.exe", capture.ProcessId) is { } conhost)
            consumption.Track("conhost", conhost);
        var total = consumption.Sample(clock.Elapsed.TotalSeconds);

        if (tick % ProgressTicks == 0)
            Console.WriteLine($"{clock.Elapsed:hh\\:mm\\:ss}  quadros {capture.FrameCount}  working set privado total {total / 1048576.0:F1} MB");
    }

    consumption.Sample(clock.Elapsed.TotalSeconds);
    capture.Stop();
}
catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
{
    Console.Error.WriteLine($"Erro: {e.Message}");
    return 1;
}

if (capture.ErrorOutput.Length > 0) Console.Error.WriteLine($"PresentMon:{Environment.NewLine}{capture.ErrorOutput}");

// Only now, with the measurement over: the frame summary loads every frame into memory.
var frames = FrameSummary.FromCsv(framesPath);
var summary = new StringBuilder()
    .AppendLine($"Processo: {processName}   fim: {stopReason}")
    .AppendLine(frames is null
        ? "Nenhum quadro capturado. Sem administrador, processos elevados ou de outra conta não são encontrados."
        : $"Quadros: {frames.Frames} em {frames.Seconds:F0} s   FPS médio {frames.AverageFps:F2}   1% low {frames.OnePercentLowFps:F2}")
    .AppendLine()
    .Append(ConsumptionReport.Build(consumptionPath))
    .ToString();
File.WriteAllText(Path.Combine(outDir, "resumo.txt"), summary);
Console.WriteLine();
Console.WriteLine(summary);
return frames is null || capture.ExitCode != 0 ? 1 : 0;

static string Field(float? value) => value?.ToString("0.##", CultureInfo.InvariantCulture) ?? "";

static string FindRepositoryRoot()
{
    for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        if (File.Exists(Path.Combine(dir.FullName, "scripts", "get-presentmon.ps1")))
            return dir.FullName;
    return Environment.CurrentDirectory;
}
