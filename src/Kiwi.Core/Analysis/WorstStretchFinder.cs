using Kiwi.Core.Models;

namespace Kiwi.Core.Analysis;

internal static class WorstStretchFinder
{
    /// <summary>Frames of the session from First to Last.</summary>
    private readonly record struct Step(int First, int Last, int Frames, double TimeMs);

    public static WorstStretch? Find(SessionData session, Measurement measurement)
    {
        var frames = session.Frames;
        var target = session.Info.TargetFps * Thresholds.BelowTargetFactor;
        var steps = Split(frames, measurement.Counted);

        // The run of steps with the largest total of FPS missing times duration. A step above the target
        // counts against it, so a brief recovery does not break the run, but a lasting one does.
        var (best, from, to) = (0.0, 0, -1);
        var (sum, start) = (0.0, 0);
        for (var i = 0; i < steps.Count; i++)
        {
            if (sum <= 0) (sum, start) = (0, i);
            sum += (target - (steps[i].Frames * 1000 / steps[i].TimeMs)) * steps[i].TimeMs;
            if (sum > best) (best, from, to) = (sum, start, i);
        }

        if (to < 0) return null;

        var (first, last) = (steps[from].First, steps[to].Last);
        var targetMs = 1000 / session.Info.TargetFps;
        var (count, totalMs, slowMs, allSlowMs) = (0, 0.0, 0.0, 0.0);
        for (var i = 0; i < frames.Count; i++)
        {
            if (!measurement.Counted[i]) continue;
            var ms = frames[i].FrameTimeMs;
            if (ms > targetMs) allSlowMs += ms;
            if (i < first || i > last) continue;
            count++;
            totalMs += ms;
            if (ms > targetMs) slowMs += ms;
        }

        if (totalMs < Thresholds.MinStretchMs) return null;

        var begin = frames[first].Time - TimeSpan.FromMilliseconds(frames[first].FrameTimeMs);
        return new WorstStretch(
            begin,
            frames[last].Time,
            TimeSpan.FromMilliseconds(totalMs),
            count * 1000 / totalMs,
            slowMs * 100 / allSlowMs,
            FindCause(session, measurement, begin, frames[last].Time, target));
    }

    private static List<Step> Split(IReadOnlyList<Frame> frames, bool[] counted)
    {
        var steps = new List<Step>();
        Step step = default;
        for (var i = 0; i < frames.Count; i++)
        {
            if (!counted[i] || frames[i].Time <= Thresholds.StartupSpan) continue;
            if (step.Frames == 0) step = new Step(i, i, 0, 0);
            step = new Step(step.First, i, step.Frames + 1, step.TimeMs + frames[i].FrameTimeMs);
            if (step.TimeMs < Thresholds.StretchStepMs) continue;
            steps.Add(step);
            step = default;
        }

        if (step.Frames > 0) steps.Add(step);
        return steps;
    }

    private static SuggestionKind? FindCause(
        SessionData session, Measurement measurement, TimeSpan begin, TimeSpan end, double target)
    {
        var (samples, gpu, cpu) = (0, 0, 0);
        for (var i = 0; i < session.Sensors.Count; i++)
        {
            var window = measurement.Windows[i];
            if (session.Sensors[i].Time < begin || session.Sensors[i].Time > end || !measurement.Active[i]
                || window.Frames == 0 || session.Sensors[i].Readings.GpuLoad is not { } load)
                continue;

            samples++;
            if (window.Fps >= target) continue;
            if (load > Thresholds.GpuLimitLoad) gpu++;
            else if (load < Thresholds.GpuSpareLoad
                && !SuggestionRules.IsCapped(session.Frames, measurement.Counted, window)) cpu++;
        }

        var needed = samples * Thresholds.CauseShare;
        return samples == 0 ? null
            : gpu > needed ? SuggestionKind.GpuLimit
            : cpu > needed ? SuggestionKind.PossibleCpuLimit
            : null;
    }
}
