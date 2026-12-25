using System.Globalization;

namespace FpsProbe;

/// <param name="Frames">Frames of the summarized swap chain.</param>
/// <param name="OtherFrames">Frames of other processes or swap chains with the same name, left out.</param>
internal sealed record FrameSummary(
    int ProcessId, long Frames, long OtherFrames, double Seconds,
    double AverageFps, double OnePercentLowFps, double MaxFrameMs)
{
    /// <summary>
    /// Summarizes the swap chain with the most frames, since mixing independent swap chains
    /// would inflate FPS. Returns null if the file has no usable frame.
    /// </summary>
    public static FrameSummary? FromCsv(string path)
    {
        using var reader = new StreamReader(path);
        var header = reader.ReadLine()?.Split(',');
        if (header is null) return null;
        var processId = Array.IndexOf(header, "ProcessID");
        var swapChain = Array.IndexOf(header, "SwapChainAddress");
        var frameTime = Array.IndexOf(header, "MsBetweenPresents");

        var chains = new Dictionary<(int Pid, string SwapChain), List<double>>();
        while (reader.ReadLine() is { } line)
        {
            var fields = line.Split(',');
            if (!double.TryParse(fields[frameTime], NumberStyles.Float, CultureInfo.InvariantCulture, out var ms) || ms <= 0)
                continue;
            var key = (int.Parse(fields[processId], CultureInfo.InvariantCulture), fields[swapChain]);
            if (!chains.TryGetValue(key, out var times)) chains[key] = times = [];
            times.Add(ms);
        }
        if (chains.Count == 0) return null;

        var (chain, frames) = chains.MaxBy(c => c.Value.Count);
        frames.Sort();
        var totalMs = frames.Sum();
        // "1% low" here: the FPS equivalent of the mean frametime of the slowest 1% of frames
        // (at least one frame). Other tools may use the 99th percentile and report higher values.
        var slowest = Math.Max(1, frames.Count / 100);
        return new FrameSummary(
            chain.Pid,
            frames.Count,
            chains.Values.Sum(c => c.Count) - frames.Count,
            totalMs / 1000,
            frames.Count * 1000 / totalMs,
            1000 / frames.TakeLast(slowest).Average(),
            frames[^1]);
    }
}
