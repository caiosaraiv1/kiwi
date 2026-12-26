using System.Globalization;
using Kiwi.Core.Models;

namespace Kiwi.Core.Analysis;

/// <summary>The rules of docs/design.md, section 4.</summary>
internal static class SuggestionRules
{
    /// <summary>Most relevant first.</summary>
    /// <param name="worstCause">
    /// Cause of the worst stretch. The report opens with it, so it gets its advice even in a session so
    /// long that the stretch is a small share of it.
    /// </param>
    public static IReadOnlyList<Suggestion> Apply(
        SessionData session, Measurement measurement, SuggestionKind? worstCause)
    {
        var suggestions = new List<Suggestion>();
        var overheating = Overheating(session, measurement);
        if (overheating is not null) suggestions.Add(overheating);

        var summary = measurement.Summary;
        if (summary.FrameCount == 0) return suggestions;

        var target = session.Info.TargetFps;
        var (samples, gpu, cpu, headroom) = CompareWithFps(session, measurement);
        var enough = samples >= Thresholds.MinSamples;
        var gpuLimit = enough && (gpu.Count >= samples * Thresholds.LimitShare
            || (worstCause == SuggestionKind.GpuLimit && gpu.Count > 0));
        var cpuLimit = enough && (cpu.Count >= samples * Thresholds.LimitShare
            || (worstCause == SuggestionKind.PossibleCpuLimit && cpu.Count > 0));

        if (gpuLimit)
        {
            suggestions.Add(new Suggestion(
                SuggestionKind.GpuLimit,
                "Placa de vídeo no limite",
                $"Em {Share(gpu, samples)} do tempo o FPS ficou abaixo da meta de {Number(target)} FPS com a placa "
                + $"de vídeo acima de {Number(Thresholds.GpuLimitLoad)}% de uso. Nesses trechos, a média foi de "
                + $"{Decimal(gpu.Fps)} FPS.",
                "Reduza as sombras ou a resolução, ou use o FSR."));
        }

        if (cpuLimit)
        {
            var suggestion = new Suggestion(
                SuggestionKind.PossibleCpuLimit,
                "Possível limite no processador",
                $"Em {Share(cpu, samples)} do tempo o FPS ficou abaixo da meta de {Number(target)} FPS com a placa "
                + $"de vídeo em apenas {Number(cpu.Load)}% de uso, em média. Nesses trechos, a média foi de "
                + $"{Decimal(cpu.Fps)} FPS.",
                "Reduza a densidade de NPCs e a distância de visão.");
            // The limit that held for longer comes first.
            suggestions.Insert(gpuLimit && cpu.Count > gpu.Count ? suggestions.Count - 1 : suggestions.Count, suggestion);
        }

        var gameplay = measurement.Gameplay;
        if (gameplay.TimeMs >= Thresholds.MinTimeAfterStartupMs
            && gameplay.OnePercentLowFps < gameplay.AverageFps * Thresholds.LowToAverageRatio
            && gameplay.Stutters >= Thresholds.MinStutters)
        {
            suggestions.Add(new Suggestion(
                SuggestionKind.Stutter,
                "Travadinhas",
                $"Depois dos {Number(Thresholds.StartupSpan.TotalMinutes)} primeiros minutos, foram "
                + $"{Number(gameplay.Stutters)} travadinhas. O 1% low foi de {Decimal(gameplay.OnePercentLowFps)} FPS, "
                + $"contra a média de {Decimal(gameplay.AverageFps)} FPS.",
                "Limite o FPS e feche programas em segundo plano."));
        }

        // More quality would work against any of the problems of performance or heat.
        if (enough && !gpuLimit && !cpuLimit && overheating is null
            && headroom.Count >= samples * Thresholds.HeadroomShare)
        {
            suggestions.Add(new Suggestion(
                SuggestionKind.Headroom,
                "Sobra de desempenho",
                $"Em {Share(headroom, samples)} do tempo o FPS ficou bem acima da meta de {Number(target)} FPS com a "
                + $"placa de vídeo em {Number(headroom.Load)}% de uso, em média. Nesses trechos, a média foi de "
                + $"{Decimal(headroom.Fps)} FPS.",
                "Aumente a qualidade gráfica."));
        }

        return suggestions;
    }

    /// <summary>Samples in which one situation held.</summary>
    private struct Tally
    {
        private double _load;
        private int _frames;
        private double _timeMs;

        public int Count { get; private set; }

        public readonly double Load => _load / Count;

        public readonly double Fps => _frames * 1000 / _timeMs;

        public void Add(float load, Window window)
        {
            Count++;
            _load += load;
            _frames += window.Frames;
            _timeMs += window.TimeMs;
        }
    }

    // Sample by sample, so that an average cannot hide a session that was half one thing and half another.
    private static (int Samples, Tally Gpu, Tally Cpu, Tally Headroom) CompareWithFps(
        SessionData session, Measurement measurement)
    {
        var target = session.Info.TargetFps;
        var samples = 0;
        Tally gpu = default, cpu = default, headroom = default;

        for (var i = 0; i < measurement.Windows.Length; i++)
        {
            var window = measurement.Windows[i];
            if (!measurement.Active[i] || window.Frames == 0 || session.Sensors[i].Readings.GpuLoad is not { } load)
                continue;

            samples++;
            var fps = window.Fps;
            if (fps < target * Thresholds.BelowTargetFactor)
            {
                if (load > Thresholds.GpuLimitLoad) gpu.Add(load, window);
                else if (load < Thresholds.GpuSpareLoad && !IsCapped(session.Frames, measurement.Counted, window))
                    cpu.Add(load, window);
            }
            else if (fps >= target * Thresholds.HeadroomFactor && load < Thresholds.GpuSpareLoad)
            {
                headroom.Add(load, window);
            }
        }

        return (samples, gpu, cpu, headroom);
    }

    /// <summary>A limiter or V-Sync holds the frame times steady next to a usual cap.</summary>
    public static bool IsCapped(IReadOnlyList<Frame> frames, bool[] counted, Window window)
    {
        var fps = window.Fps;
        if (!Thresholds.FpsCaps.Any(cap => Math.Abs(fps - cap) <= cap * Thresholds.CapTolerance)) return false;

        var mean = window.TimeMs / window.Frames;
        var steady = 0;
        for (var i = window.First; i <= window.Last; i++)
        {
            if (counted[i] && Math.Abs(frames[i].FrameTimeMs - mean) <= mean * Thresholds.SteadyFrameTolerance)
                steady++;
        }

        return steady >= window.Frames * Thresholds.SteadyFramesShare;
    }

    private static Suggestion? Overheating(SessionData session, Measurement measurement)
    {
        var gpu = Throttling(
            session, measurement, "a placa de vídeo", Thresholds.HotGpuTemperature, Thresholds.LoadedGpuLoad,
            r => (r.GpuLoad, r.GpuTemperature, r.GpuClock));
        var cpu = Throttling(
            session, measurement, "o processador", Thresholds.HotCpuTemperature, Thresholds.LoadedCpuLoad,
            r => (r.CpuLoad, r.CpuTemperature, r.CpuClock));
        if (gpu is null && cpu is null) return null;

        return new Suggestion(
            SuggestionKind.Overheating,
            "Aquecimento",
            string.Join(' ', new[] { gpu, cpu }.OfType<string>()),
            "Verifique a ventilação do gabinete e limpe a poeira.");
    }

    // Only samples under load: in a menu the clock falls for lack of work, not because of heat.
    private static string? Throttling(
        SessionData session, Measurement measurement, string part, float hot, float loaded,
        Func<SensorReadings, (float? Load, float? Temperature, float? Clock)> sensor)
    {
        var (hotCount, hotClock, coolCount, coolClock) = (0, 0.0, 0, 0.0);
        for (var i = 0; i < measurement.Active.Length; i++)
        {
            var (load, temperature, clock) = sensor(session.Sensors[i].Readings);
            if (!measurement.Active[i] || load is null || load < loaded || temperature is null || clock is null)
                continue;

            if (temperature >= hot)
            {
                hotCount++;
                hotClock += clock.Value;
            }
            else if (temperature <= hot - Thresholds.CoolMargin)
            {
                coolCount++;
                coolClock += clock.Value;
            }
        }

        if (hotCount < Thresholds.MinThermalSamples || coolCount < Thresholds.MinThermalSamples) return null;
        hotClock /= hotCount;
        coolClock /= coolCount;
        if (hotClock > coolClock * (1 - Thresholds.ClockDrop)) return null;

        return $"Com {part} sob carga, o clock médio foi de {Number(coolClock)} MHz até "
            + $"{Number(hot - Thresholds.CoolMargin)} °C e caiu para {Number(hotClock)} MHz a partir de {Number(hot)} °C.";
    }

    private static string Share(Tally tally, int samples) => $"{Number(tally.Count * 100.0 / samples)}%";

    private static string Number(double value) => Portuguese(value, "#,0");

    private static string Decimal(double value) => Portuguese(value, "#,0.0");

    // With InvariantGlobalization there is no pt-BR culture: swap the invariant separators.
    private static string Portuguese(double value, string format) =>
        value.ToString(format, CultureInfo.InvariantCulture).Replace(',', ' ').Replace('.', ',').Replace(' ', '.');
}
