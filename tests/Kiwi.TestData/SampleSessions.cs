using System.Globalization;
using System.IO.Compression;
using Kiwi.Core;
using Kiwi.Core.Models;

namespace Kiwi.TestData;

/// <summary>Sessions shared by the tests of every project.</summary>
public static partial class SampleSessions
{
    private static readonly Game Rdr2Game = new(@"C:\Games\Red Dead Redemption 2\RDR2.exe", "Red Dead Redemption 2");

    /// <summary>
    /// The stage 0 session with RDR2 (docs/etapa-0.md), converted by scripts/make-testdata.ps1. The game
    /// replaced its swap chain at 185 s; both are here as one stream. PresentMon rows with a frame time
    /// of 0 were dropped. The CPU temperature and clock are always null (no PawnIO).
    /// </summary>
    /// <remarks>
    /// Frame times are PresentMon's TimeInMs, counted from the start of the capture. Sensor rows have
    /// wall-clock times, and the first was taken 2 s after the capture started, so the session starts
    /// 2 s before it. The creation time of frames.csv agrees within 0.05 s. PresentMon takes a moment
    /// to start tracing, so frames and sensors may be off by a few hundred ms: good enough for samples
    /// 2 s apart, not to match a single frame to a reading.
    /// </remarks>
    public static SessionData Rdr2()
    {
        var frames = ReadRows("rdr2-frames.csv.gz")
            .Select(f => new Frame(Milliseconds(f[0]), Number(f[1])))
            .ToArray();
        var sensors = ReadRows("rdr2-sensors.csv.gz")
            .Select(f => new SensorSample(Milliseconds(f[0]), new SensorReadings(
                Reading(f[1]), Reading(f[2]), Reading(f[3]), Reading(f[4]), Reading(f[5]), Reading(f[6]))))
            .ToArray();
        var info = new SessionInfo(
            new Guid("5e5510a0-0000-4000-8000-000000000001"), Rdr2Game,
            DateTimeOffset.Parse("2026-12-25T21:16:45.1580436-03:00", CultureInfo.InvariantCulture),
            SessionLimits.DefaultTargetFps, SafeMode: false);

        // Focus was not recorded, so the whole session counts as in the foreground.
        // The duration is when the prototype noticed that the game had closed.
        return new SessionData(info, TimeSpan.FromSeconds(758), frames, sensors,
            [new FocusChange(TimeSpan.Zero, IsForeground: true)]);
    }

    /// <summary>
    /// Raw PresentMon CSV, header included: the 20 rows before the swap chain change of
    /// <see cref="Rdr2"/> and the 20 after it.
    /// </summary>
    public static TextReader Rdr2RawExcerpt() => new StreamReader(Open("rdr2-swapchain-excerpt.csv"));

    private static Stream Open(string name) =>
        typeof(SampleSessions).Assembly.GetManifestResourceStream(name)
        ?? throw new InvalidOperationException($"Missing resource {name}.");

    private static IEnumerable<string[]> ReadRows(string name)
    {
        using var reader = new StreamReader(new GZipStream(Open(name), CompressionMode.Decompress));
        while (reader.ReadLine() is { } line) yield return line.Split(',');
    }

    private static double Number(string text) => double.Parse(text, CultureInfo.InvariantCulture);

    // Through ticks, because TimeSpan.FromMilliseconds may truncate the last decimal.
    private static TimeSpan Milliseconds(string text) =>
        TimeSpan.FromTicks((long)Math.Round(Number(text) * TimeSpan.TicksPerMillisecond));

    private static float? Reading(string text) =>
        text.Length == 0 ? null : float.Parse(text, CultureInfo.InvariantCulture);
}
