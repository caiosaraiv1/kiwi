using System.Data.Common;
using System.Runtime;
using System.Runtime.CompilerServices;
using System.Text;
using Kiwi.Core;
using Kiwi.Core.Contracts;
using Kiwi.Core.Models;

namespace Kiwi.App.Monitoring;

/// <summary>
/// Turns a recorded session into a report and a summary, or deletes it if it was too short. A session
/// that cannot be finished stays in the store, to be tried again when Kiwi next starts.
/// </summary>
internal sealed class SessionFinisher(
    ISessionStore store, ISessionAnalyzer analyzer, IReportGenerator reports, string folder, ErrorLog log)
{
    // A session whose data breaks the analysis would otherwise be loaded at every start, for good.
    private const int MaxAttempts = 3;

    private readonly string _failures = Path.Combine(
        Path.GetDirectoryName(Path.GetFullPath(folder))!, "sessoes-com-erro.txt");

    /// <summary>For a session that just ended.</summary>
    public Notice? Finish(SessionInfo info, TimeSpan duration)
    {
        try
        {
            if (duration < SessionLimits.MinimumDuration)
            {
                store.Delete(info.Id);
                return null;
            }

            return Complete(info, recovered: false);
        }
        catch (Exception e)
        {
            log.Write($"Relatório da sessão {info.Id}", e);
            return duration < SessionLimits.MinimumDuration ? null : Notices.ReportFailed(info.Game);
        }
    }

    /// <summary>For a session left pending by an earlier run.</summary>
    public Notice? Recover(SessionInfo info)
    {
        try
        {
            if (Attempts(info.Id) >= MaxAttempts) return null;
            return Complete(info, recovered: true);
        }
        catch (Exception e)
        {
            log.Write($"Recuperação da sessão {info.Id}", e);
            // A full disk or a locked file says nothing about the session.
            if (e is not (IOException or UnauthorizedAccessException or DbException)) CountAttempt(info.Id);
            return null;
        }
    }

    private Notice? Complete(SessionInfo info, bool recovered)
    {
        var report = WriteReport(info);
        if (report is not var (analysis, path, duration, interrupted))
        {
            store.Delete(info.Id);
            return null;
        }

        ReleaseMemory();
        store.SaveSummary(analysis.Summary);
        return recovered && interrupted
            ? Notices.Recovered(info, duration, path)
            : Notices.Ready(analysis, path);
    }

    // Not inlined, so that nothing keeps the raw data alive once this returns.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private (SessionAnalysis Analysis, string Path, TimeSpan Duration, bool Interrupted)? WriteReport(SessionInfo info)
    {
        var data = store.Load(info.Id);
        if (data is null || data.Duration < SessionLimits.MinimumDuration) return null;

        var analysis = analyzer.Analyze(data, store.GetPreviousSummary(info.Game, info.StartedAt));
        Directory.CreateDirectory(folder);
        var path = ReportFiles.NewPath(folder, info);
        // A half written report must never pass for one.
        var temporary = path + ".tmp";
        try
        {
            using (var writer = new StreamWriter(temporary, append: false, new UTF8Encoding(false)))
                reports.Write(data, analysis, writer);
            File.Move(temporary, path);
        }
        finally
        {
            File.Delete(temporary);
        }

        return (analysis, path, data.Duration, WasInterrupted(data));
    }

    // A session never ended lasts until its last record; an ended one lasts beyond it.
    private static bool WasInterrupted(SessionData data) =>
        (data.Frames.Count > 0 && data.Frames[^1].Time >= data.Duration)
        || (data.Sensors.Count > 0 && data.Sensors[^1].Time >= data.Duration)
        || (data.FocusChanges.Count > 0 && data.FocusChanges[^1].Time >= data.Duration);

    // A long session takes tens of MB, which the collector would otherwise keep for a long time.
    private static void ReleaseMemory()
    {
        GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
    }

    private int Attempts(Guid id)
    {
        try
        {
            return File.Exists(_failures) ? File.ReadLines(_failures).Count(line => line == id.ToString()) : 0;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }

    private void CountAttempt(Guid id)
    {
        try
        {
            File.AppendAllText(_failures, id + Environment.NewLine);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            log.Write("Contagem de falhas", e);
        }
    }
}
