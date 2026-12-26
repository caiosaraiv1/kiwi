using System.Diagnostics;
using System.Globalization;
using System.Security.Principal;
using System.Text;
using LibreHardwareMonitor.PawnIo;
using SensorProbe;

const string Usage = "Uso: SensorProbe [--list] [--seconds N] [--interval S] [--out arquivo.csv]";

var list = false;
double? seconds = null;
var interval = 2.0;
string? output = null;

for (var i = 0; i < args.Length; i++)
{
    var next = i + 1 < args.Length ? args[i + 1] : null;
    if (args[i] == "--list") list = true;
    else if (args[i] == "--seconds" && Number(next) is { } s) { seconds = s; i++; }
    else if (args[i] == "--interval" && Number(next) is { } v) { interval = v; i++; }
    else if (args[i] == "--out" && next is not null) { output = next; i++; }
    else
    {
        Console.Error.WriteLine(Usage);
        return 1;
    }
}

Console.OutputEncoding = Encoding.UTF8;

using var identity = WindowsIdentity.GetCurrent();
var elevated = new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
Console.WriteLine($"Elevado (administrador): {(elevated ? "sim" : "não")}");
Console.WriteLine($"Driver PawnIO: {(PawnIo.IsInstalled ? $"instalado ({PawnIo.Version})" : "não instalado")}");
if (!elevated || !PawnIo.IsInstalled)
{
    Console.WriteLine("Temperatura e clock da CPU exigem os dois; sem eles ficam vazios.");
}

using var reader = new SensorReader();

if (list)
{
    // Load sensors need two updates some time apart.
    reader.Read();
    Thread.Sleep(1000);
    foreach (var line in reader.ListSensors()) Console.WriteLine(line);
    return 0;
}

output ??= Path.Combine("artifacts", $"sensors-{DateTime.Now:yyyyMMdd-HHmmss}.csv");
Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output))!);
using var csv = new StreamWriter(output) { AutoFlush = true };
csv.WriteLine("timestamp,cpu_load,cpu_temperature,cpu_clock,gpu_load,gpu_temperature,gpu_clock");
Console.WriteLine($"Gravando em {Path.GetFullPath(output)} (Ctrl+C para parar)");

using var stop = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    stop.Cancel();
};

using var process = Process.GetCurrentProcess();
var cpuAtStart = process.TotalProcessorTime;
var clock = Stopwatch.StartNew();
var readTimes = new List<double>();

// The first sample comes one interval in, so that the loads cover a known window.
for (var n = 1; seconds is null || n * interval <= seconds; n++)
{
    var wait = TimeSpan.FromSeconds(n * interval) - clock.Elapsed;
    if (stop.Token.WaitHandle.WaitOne(wait > TimeSpan.Zero ? wait : TimeSpan.Zero)) break;

    var started = Stopwatch.GetTimestamp();
    var sample = reader.Read();
    readTimes.Add(Stopwatch.GetElapsedTime(started).TotalMilliseconds);

    csv.WriteLine(string.Join(',',
        sample.Timestamp.ToString("O", CultureInfo.InvariantCulture),
        Field(sample.CpuLoad), Field(sample.CpuTemperature), Field(sample.CpuClock),
        Field(sample.GpuLoad), Field(sample.GpuTemperature), Field(sample.GpuClock)));

    Console.WriteLine($"{sample.Timestamp:HH:mm:ss}  " +
        $"CPU {Show(sample.CpuLoad, "%")} {Show(sample.CpuTemperature, "°C")} {Show(sample.CpuClock, "MHz")}  |  " +
        $"GPU {Show(sample.GpuLoad, "%")} {Show(sample.GpuTemperature, "°C")} {Show(sample.GpuClock, "MHz")}");
}

if (readTimes.Count > 0)
{
    process.Refresh();
    var cpuPercent = (process.TotalProcessorTime - cpuAtStart) / clock.Elapsed / Environment.ProcessorCount * 100;
    Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
        $"Custo do processo: CPU {cpuPercent:F3}% da máquina; working set {process.WorkingSet64 / 1048576.0:F1} MB; " +
        $"bytes privados {process.PrivateMemorySize64 / 1048576.0:F1} MB; " +
        $"Read() média {readTimes.Average():F2} ms, máxima {readTimes.Max():F2} ms ({readTimes.Count} amostras)"));
}

return 0;

static double? Number(string? text) =>
    double.TryParse(text, CultureInfo.InvariantCulture, out var value) && value > 0 && double.IsFinite(value) ? value : null;

static string Field(float? value) => value?.ToString("0.##", CultureInfo.InvariantCulture) ?? "";

static string Show(float? value, string unit) =>
    $"{value?.ToString("0", CultureInfo.InvariantCulture) ?? "--",4} {unit}";
