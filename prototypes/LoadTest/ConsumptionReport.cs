using System.Globalization;
using System.Text;

namespace LoadTest;

/// <summary>Turns the consumption CSV into the Portuguese summary with a verdict per limit.</summary>
internal static class ConsumptionReport
{
    private const double RamLimitMb = 50;
    private const double CpuLimitPercent = 1;
    private const double WarmUpSeconds = 120;

    // A least-squares slope over a few minutes is noisy, so growth is only flagged when it is
    // both steep and large enough in absolute terms to stand out from that noise.
    private const double GrowthLimitMbPerHour = 5;
    private const double GrowthNoiseMb = 1;

    private static readonly (string Title, int Column)[] Metrics =
        [("Working set", 2), ("Working set privado", 3), ("Bytes privados", 4)];

    private sealed record Row(double Elapsed, string Process, string[] Fields)
    {
        public double Number(int column) => double.Parse(Fields[column], CultureInfo.InvariantCulture);
    }

    public static string Build(string csvPath)
    {
        var rows = File.ReadLines(csvPath).Skip(1)
            .Select(line => line.Split(','))
            .Select(f => new Row(double.Parse(f[0], CultureInfo.InvariantCulture), f[1], f))
            .ToList();
        var samples = rows.GroupBy(r => r.Elapsed).ToList();
        if (samples.Count < 2) return "Consumo: amostras insuficientes para resumir.\n";

        var processes = rows.Select(r => r.Process).Distinct().ToList();
        var text = new StringBuilder();
        var duration = samples[^1].Key - samples[0].Key;

        text.AppendLine($"Consumo ({samples.Count} amostras em {duration:F0} s; limites: {RamLimitMb} MB de RAM somada, {CpuLimitPercent}% de CPU)");
        foreach (var (title, column) in Metrics)
        {
            text.AppendLine().AppendLine($"{title} (MB)");
            foreach (var process in processes)
            {
                var values = rows.Where(r => r.Process == process).Select(r => r.Number(column) / 1048576).ToList();
                text.AppendLine($"  {process,-10} média {values.Average(),7:F2}   pico {values.Max(),7:F2}");
            }
            var totals = samples.Select(s => (Elapsed: s.Key, Mb: s.Sum(r => r.Number(column)) / 1048576)).ToList();
            var peak = totals.Max(t => t.Mb);
            text.AppendLine($"  {"total",-10} média {totals.Average(t => t.Mb),7:F2}   pico {peak,7:F2}   {Verdict(peak <= RamLimitMb)}");
            text.AppendLine($"  tendência do total: {Trend(totals)}");
        }

        text.AppendLine().AppendLine($"CPU (% da máquina, {Environment.ProcessorCount} threads)");
        var sum = 0.0;
        foreach (var process in processes)
        {
            var own = rows.Where(r => r.Process == process).ToList();
            var percent = (own[^1].Number(5) - own[0].Number(5)) / duration / Environment.ProcessorCount * 100;
            sum += percent;
            text.AppendLine($"  {process,-10} {percent:F3}%");
        }
        text.AppendLine($"  {"total",-10} {sum:F3}%   {Verdict(sum < CpuLimitPercent)}");

        var host = rows.Where(r => r.Process == "host").ToList();
        if (host.Count > 0)
            text.AppendLine().AppendLine(
                $"GC do host: {host[^1].Number(6) - host[0].Number(6):F0} coletas no período; heap gerenciado pico {host.Max(r => r.Number(7)) / 1048576:F2} MB");
        return text.ToString();
    }

    private static string Verdict(bool inside) => inside ? "DENTRO do limite" : "FORA do limite";

    private static string Trend(List<(double Elapsed, double Mb)> totals)
    {
        var points = totals.Where(t => t.Elapsed >= WarmUpSeconds).ToList();
        if (points.Count < 6) return $"não avaliada (precisa de mais de {WarmUpSeconds + 60:F0} s)";

        var meanX = points.Average(p => p.Elapsed);
        var meanY = points.Average(p => p.Mb);
        var slope = points.Sum(p => (p.Elapsed - meanX) * (p.Mb - meanY))
            / points.Sum(p => (p.Elapsed - meanX) * (p.Elapsed - meanX));
        var perHour = slope * 3600;
        var change = slope * (points[^1].Elapsed - points[0].Elapsed);
        var growing = perHour > GrowthLimitMbPerHour && change > GrowthNoiseMb;
        return $"{perHour:+0.00;-0.00} MB/h após {WarmUpSeconds:F0} s ({change:+0.00;-0.00} MB na janela)   "
            + (growing ? "FORA do limite (crescimento)" : "DENTRO do limite (sem crescimento relevante)");
    }
}
