using Kiwi.Core.Models;
using static Kiwi.Report.Format;

namespace Kiwi.Report;

/// <summary>
/// The sentences of the report, made by fixed rules from the data. When nothing true and useful can be
/// said, there is no sentence.
/// </summary>
internal static class Narrative
{
    /// <summary>Less counted frame time than this says too little about a game.</summary>
    private static readonly TimeSpan MinimumFrameTime = TimeSpan.FromMinutes(1);

    public static bool HasEnoughFrames(SessionSummary summary) => FrameTime(summary) >= MinimumFrameTime;

    /// <summary>What happened first: the headline and the text under it.</summary>
    public static (string Headline, string Lead) Verdict(
        SessionData session, SessionAnalysis analysis, ActiveTimeline timeline)
    {
        var summary = analysis.Summary;
        var target = summary.Info.TargetFps;
        if (summary.FrameCount == 0)
        {
            return ("Não há quadros para analisar.",
                "O Kiwi não registrou quadros do jogo em primeiro plano nesta sessão, então não há FPS nem diagnóstico.");
        }

        if (!HasEnoughFrames(summary))
        {
            return ("A sessão foi curta demais para um diagnóstico.",
                $"Há só {Duration(FrameTime(summary))} de quadros com o jogo em primeiro plano. Os números abaixo "
                + "podem não representar o jogo.");
        }

        if (analysis.Worst is { } worst) return Stretch(session, analysis.Summary, worst, timeline);

        var fps = Integer(summary.AverageFps);
        var meta = Integer(target);
        var below = Percent(summary.PercentBelowTarget);
        if (summary.AverageFps >= target && summary.PercentBelowTarget < 5)
        {
            var lead = $"O FPS médio foi {fps}, com meta de {meta}. ";
            lead += summary.PercentBelowTarget == 0
                ? "Nenhum quadro ficou abaixo dela."
                : $"Só {below} do tempo de jogo ficou abaixo dela.";
            return ("O jogo se manteve na meta.", lead);
        }

        var share = $"{below} do tempo de jogo ficou abaixo dela";
        if (summary.AverageFps >= target * 0.95)
        {
            return (summary.AverageFps >= target ? "Na média, o jogo ficou na meta." : "O jogo ficou perto da meta.",
                $"O FPS médio foi {fps}, com meta de {meta}. {Capitalize(share)}, sem uma queda longa que se destaque.");
        }

        return ("O FPS ficou abaixo da meta.", $"O FPS médio foi {fps}, com meta de {meta}. {Capitalize(share)}.");
    }

    private static (string, string) Stretch(
        SessionData session, SessionSummary summary, WorstStretch worst, ActiveTimeline timeline)
    {
        var target = summary.Info.TargetFps;
        var nearlyAll = worst.ActiveTime >= 0.9 * FrameTime(summary);
        var length = nearlyAll ? "quase a sessão inteira" : $"por {Minutes(worst.ActiveTime)}";
        var headline = worst.Cause switch
        {
            SuggestionKind.GpuLimit => $"A placa de vídeo segurou o jogo {length}.",
            // The analysis only suspects the processor.
            SuggestionKind.PossibleCpuLimit => $"O processador pode ter segurado o jogo {length}.",
            _ => $"O FPS ficou abaixo da meta {length}.",
        };

        var (restFrames, restMs, restSlowMs) = (0, 0.0, 0.0);
        var targetMs = 1000 / target;
        foreach (var frame in session.Frames)
        {
            if (!Downsampling.Counts(frame, timeline) || (frame.Time >= worst.Start && frame.Time <= worst.End))
                continue;
            restFrames++;
            restMs += frame.FrameTimeMs;
            if (frame.FrameTimeMs > targetMs) restSlowMs += frame.FrameTimeMs;
        }

        var hasRest = restMs >= MinimumFrameTime.TotalMilliseconds;
        var fell = hasRest && restFrames * 1000 / restMs > worst.AverageFps * 1.05;
        var from = Math.Round(timeline.ActiveAt(worst.Start).TotalMinutes, MidpointRounding.AwayFromZero);
        var to = Math.Round(timeline.ActiveAt(worst.End).TotalMinutes, MidpointRounding.AwayFromZero);
        var lead = $"Do minuto {Integer(from)} ao {Integer(to)}, o FPS médio {(fell ? "caiu para" : "ficou em")} "
            + $"{Integer(worst.AverageFps)}, abaixo da meta de {Integer(target)}.";
        if (hasRest)
        {
            var slow = restSlowMs * 100 / restMs;
            lead += slow < 5
                ? " No resto da sessão, o jogo ficou quase sempre acima dela."
                : $" No resto da sessão, ficou abaixo dela em {Percent(slow)} do tempo.";
        }

        return (headline, lead);
    }

    public static string? FpsComment(SessionAnalysis analysis)
    {
        var summary = analysis.Summary;
        if (summary.FrameCount == 0) return null;
        if (analysis.Worst is { } worst)
            return $"{Percent(worst.PercentOfSlowTime)} do tempo abaixo da meta ficou no pior trecho.";

        return summary.PercentBelowTarget == 0
            ? "Nenhum quadro ficou abaixo da meta."
            : $"O FPS ficou abaixo da meta em {Percent(summary.PercentBelowTarget)} do tempo de jogo ativo.";
    }

    public static string? LoadComment(IReadOnlyList<(TimeSpan Active, SensorReadings Readings)> samples)
    {
        var (count, near, spare, cpuCount, cpu) = (0, 0, 0, 0, 0.0);
        foreach (var (_, readings) in samples)
        {
            if (readings.CpuLoad is { } load)
            {
                cpuCount++;
                cpu += load;
            }

            if (readings.GpuLoad is not { } gpu) continue;
            count++;
            if (gpu >= 90) near++;
            if (gpu < 80) spare++;
        }

        if (count == 0) return null;
        if (near >= 0.7 * count)
        {
            // Total CPU load hides a single busy core, so slack is only claimed when the GPU is the limit.
            if (cpuCount > 0 && cpu / cpuCount < 60)
                return "A placa de vídeo ficou perto do limite. O processador teve folga.";
            return near >= 0.9 * count
                ? "A placa de vídeo ficou perto do limite quase o tempo todo."
                : "A placa de vídeo ficou perto do limite na maior parte do tempo.";
        }

        return spare >= 0.7 * count ? "A placa de vídeo teve folga na maior parte do tempo." : null;
    }

    public static string? TemperatureComment(SessionSummary summary)
    {
        var gpu = summary.GpuTemperature is { } g ? Math.Round(g.Maximum) : (double?)null;
        var cpu = summary.CpuTemperature is { } c ? Math.Round(c.Maximum) : (double?)null;
        if (gpu is null && cpu is null) return null;

        // The limits of the overheating rule of the analysis.
        var hot = new List<string>();
        if (gpu >= 80) hot.Add($"a placa de vídeo chegou a {Integer(gpu.Value)} °C");
        if (cpu >= 85) hot.Add($"o processador chegou a {Integer(cpu.Value)} °C");
        if (hot.Count > 0) return Capitalize(string.Join(" e ", hot)) + ".";
        if (cpu >= 80) return null;

        const string below = "abaixo de 80 °C durante toda a sessão.";
        return gpu is not null && cpu is not null ? $"As duas ficaram {below}"
            : summary.Info.SafeMode ? $"Ficou {below}"
            : gpu is not null ? $"A placa de vídeo ficou {below}"
            : $"O processador ficou {below}";
    }

    public static string? ClockComment(IReadOnlyList<(TimeSpan Active, SensorReadings Readings)> samples, bool safeMode)
    {
        var gpu = IsSteady(samples, r => r.GpuClock);
        var cpu = IsSteady(samples, r => r.CpuClock);
        const string steady = "estável do começo ao fim.";
        return (gpu, cpu) switch
        {
            (true, true) => "Os dois ficaram estáveis do começo ao fim.",
            (true, null) when safeMode => $"Ficou {steady}",
            (true, _) => $"O clock da placa de vídeo ficou {steady}",
            (_, true) => $"O clock do processador ficou {steady}",
            _ => null,
        };
    }

    /// <param name="total">In MB, like the summary.</param>
    public static string? MemoryComment(SessionSummary summary, double? total)
    {
        if (summary.MemoryUsed is not { } used || total is not > 0) return null;

        var share = used.Maximum * 100 / total.Value;
        var peak = $"{Percent(share)} da memória estava em uso, somando o jogo, o Windows e os outros programas.";
        return share >= 90 ? $"Ficou perto do limite: no pico, {peak}" : $"No pico, {peak}";
    }

    /// <summary>All but 2% of the readings within 7% of the median. Null without readings.</summary>
    private static bool? IsSteady(
        IReadOnlyList<(TimeSpan Active, SensorReadings Readings)> samples, Func<SensorReadings, float?> clock)
    {
        var values = samples.Select(s => clock(s.Readings)).OfType<float>().Order().ToArray();
        if (values.Length == 0) return null;

        var median = values[values.Length / 2];
        return values[(int)(0.02 * (values.Length - 1))] >= median * 0.93
            && values[(int)Math.Ceiling(0.98 * (values.Length - 1))] <= median * 1.07;
    }

    private static TimeSpan FrameTime(SessionSummary summary) =>
        summary.FrameCount == 0 ? TimeSpan.Zero : TimeSpan.FromSeconds(summary.FrameCount / summary.AverageFps);

    private static string Capitalize(string text) =>
        text.Length > 0 && char.IsLower(text[0]) ? char.ToUpperInvariant(text[0]) + text[1..] : text;
}
