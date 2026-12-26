using Kiwi.Core.Analysis;
using Kiwi.Core.Models;

namespace Kiwi.Report.Tests;

/// <summary>Small made-up sessions.</summary>
internal static class Sessions
{
    public static SessionSummary Summary(
        double fps = 65, double low = 39, double below = 21, int stutters = 14, double target = 60, int frames = 100_000) =>
        new(Info(target: target), TimeSpan.FromMinutes(30), TimeSpan.FromMinutes(30), frames, fps, low, 50, stutters,
            below, null, null, null, null, null, null);

    public static SessionInfo Info(string game = "Jogo", bool safeMode = false, double target = 60, Hardware? hardware = null) =>
        new(Guid.Empty, new Game(@"C:\g\game.exe", game),
            new DateTimeOffset(2026, 12, 24, 20, 14, 0, TimeSpan.FromHours(-3)), target, safeMode, hardware);

    /// <summary>Frames at a steady pace given per minute of the session, with a sensor sample every 2 s.</summary>
    public static SessionData At(
        int minutes, Func<double, double> fps, SensorReadings? readings = null, SessionInfo? info = null)
    {
        var frames = new List<Frame>();
        var end = TimeSpan.FromMinutes(minutes);
        for (var time = TimeSpan.Zero; time < end;)
        {
            var ms = 1000 / fps(time.TotalMinutes);
            time += TimeSpan.FromMilliseconds(ms);
            frames.Add(new Frame(time, ms));
        }

        var sensors = new List<SensorSample>();
        for (var at = TimeSpan.FromSeconds(2); readings is not null && at < end; at += TimeSpan.FromSeconds(2))
            sensors.Add(new SensorSample(at, readings));

        return new SessionData(info ?? Info(), end, frames, sensors, [new FocusChange(TimeSpan.Zero, true)]);
    }

    public static SessionAnalysis Analyze(SessionData session, SessionSummary? previous = null) =>
        new SessionAnalyzer().Analyze(session, previous);

    public static string Html(SessionData session, SessionAnalysis? analysis = null)
    {
        var output = new StringWriter();
        new HtmlReportGenerator().Write(session, analysis ?? Analyze(session), output);
        return output.ToString();
    }

    /// <summary>The report without the styles and scripts: what a reader sees.</summary>
    public static string Body(string report)
    {
        var start = report.IndexOf("<body>", StringComparison.Ordinal);
        return report[start..report.IndexOf("<script", start, StringComparison.Ordinal)];
    }
}
