using Kiwi.App.Monitoring;
using Kiwi.Core.Contracts;
using Kiwi.Core.Models;
using static Kiwi.App.Tests.Rig;

namespace Kiwi.App.Tests;

public class SessionTests
{
    private static readonly TimeSpan SixMinutes = TimeSpan.FromMinutes(6);

    [Fact]
    public async Task A_session_is_recorded_reported_and_announced()
    {
        await using var rig = new Rig();
        rig.Start();
        var game = await rig.OpenAsync(Hades);
        var stream = await rig.RecordingAsync();
        await rig.FramesAsync(stream, -0.5, 0.01, 0.02);
        await rig.TicksAsync(3);
        rig.Time.Advance(SixMinutes);
        await rig.SendAsync(new GameExited(game));
        await Until(() => rig.Notices.Length == 1);

        var session = Assert.Single(rig.Store.Sessions);
        Assert.Equal(2, session.Frames.Count);
        Assert.Equal(new Hardware("Ryzen", "Radeon"), session.Info.Hardware);
        Assert.False(session.Info.SafeMode);
        Assert.Equal(60, session.Info.TargetFps);
        Assert.Equal(366, session.Duration!.Value.TotalSeconds, 0.001);
        Assert.Equal(new FocusChange(TimeSpan.Zero, true), session.Focus[0]);
        Assert.Equal([2.0, 4.0, 6.0], session.Sensors.Take(3).Select(s => s.Time.TotalSeconds));
        var calls = rig.Store.Calls.Where(c => c is not "AppendFrames" and not "DeleteRawDataBefore").ToArray();
        Assert.Equal(["Begin", "End", "Load", "Report", "SaveSummary"], calls);
        Assert.Equal(["2026-12-24 20h14 Hades II.html"], rig.ReportFilesOnDisk);
        Assert.Equal("Hades II: relatório pronto", rig.Notices[0].Title);
        Assert.Equal(rig.Monitor.LastReportPath, rig.Notices[0].ReportPath);
        Assert.Equal(1, rig.Sensors.Disposed);
        Assert.Equal(DetectionRule.Automatic, Assert.Single(rig.Settings.GetAll()).Settings.Rule);
        Assert.IsType<MonitorState.Waiting>(rig.Monitor.State);
    }

    [Fact]
    public async Task Frames_from_before_the_hardware_is_known_are_kept()
    {
        await using var rig = new Rig();
        rig.Sensors.Gate.Reset();
        rig.Start();
        await rig.OpenAsync(Hades);
        await Until(() => rig.Capture.Streams.Length == 1);
        await rig.FramesAsync(rig.Capture.Streams[0], 0.01, 0.02);
        Assert.Equal(0, rig.Store.Count("Begin"));
        rig.Sensors.Gate.Set();
        await rig.RecordingAsync();
        await rig.TicksAsync(2);
        await Until(() => rig.Store.Count("AppendFrames") == 1);

        Assert.Equal(2, rig.Store.Sessions[0].Frames.Count);
    }

    [Fact]
    public async Task Focus_is_followed_on_the_clock_of_the_session()
    {
        await using var rig = new Rig();
        rig.Start();
        var game = await rig.OpenAsync(Hades);
        await rig.RecordingAsync();
        var measuring = Assert.IsType<MonitorState.Measuring>(rig.Monitor.State);
        rig.Time.Advance(TimeSpan.FromMinutes(2));
        await rig.SendAsync(new GameFocusChanged(game, false));
        rig.Time.Advance(TimeSpan.FromMinutes(3));
        await Until(() => measuring.ActiveTime() == TimeSpan.FromMinutes(2));
        await rig.SendAsync(new GameFocusChanged(game, true));
        rig.Time.Advance(TimeSpan.FromMinutes(1));
        await Until(() => measuring.ActiveTime() == TimeSpan.FromMinutes(3));
        await rig.SendAsync(new GameExited(game));
        await Until(() => rig.Notices.Length == 1);

        Assert.Equal([(0, true), (2, false), (5, true)],
            rig.Store.Sessions[0].Focus.Select(f => ((int)f.Time.TotalMinutes, f.IsForeground)));
    }

    [Fact]
    public async Task A_short_session_is_deleted_silently()
    {
        await using var rig = new Rig();
        rig.Start();
        var game = await rig.OpenAsync(Hades);
        await rig.RecordingAsync();
        rig.Time.Advance(TimeSpan.FromMinutes(4));
        await rig.SendAsync(new GameExited(game));
        await Until(() => rig.Store.Count("Delete") == 1);
        await rig.StopAsync();

        Assert.Empty(rig.Store.Sessions);
        Assert.Empty(rig.Notices);
        Assert.Empty(rig.ReportFilesOnDisk);
    }

    [Fact]
    public async Task The_end_of_the_capture_ends_the_session_once()
    {
        await using var rig = new Rig();
        rig.Start();
        await rig.OpenAsync(Hades);
        var stream = await rig.RecordingAsync();
        rig.Time.Advance(SixMinutes);
        stream.End();
        await Until(() => rig.Notices.Length == 1);
        await rig.StopAsync();

        Assert.Single(rig.Capture.Streams);
    }

    [Fact]
    public async Task Leaving_Kiwi_reports_the_current_session()
    {
        await using var rig = new Rig();
        rig.Start();
        await rig.OpenAsync(Hades);
        var stream = await rig.RecordingAsync();
        rig.Time.Advance(SixMinutes);
        await rig.StopAsync();

        Assert.True(stream.Closed);
        Assert.Single(rig.ReportFilesOnDisk);
        Assert.Single(rig.Notices);
        Assert.NotNull(rig.Store.Sessions[0].Summary);
    }

    [Fact]
    public async Task An_online_game_is_measured_only_when_enabled_and_in_safe_mode()
    {
        await using var rig = new Rig();
        rig.Start();
        await rig.OpenAsync(Hades, online: true);
        await Until(() => rig.Monitor.State == new MonitorState.OnlineDisabled(Hades));
        Assert.Empty(rig.Capture.Streams);
        Assert.Single(rig.Settings.GetAll());

        rig.Monitor.Apply(Hades, rig.Settings.Get(Hades) with { OnlineEnabled = true });
        await rig.RecordingAsync();
        Assert.Equal([true], rig.Sensors.Opened);
        Assert.True(rig.Store.Sessions[0].Info.SafeMode);

        rig.Time.Advance(SixMinutes);
        rig.Monitor.Apply(Hades, rig.Settings.Get(Hades) with { OnlineEnabled = false });
        await Until(() => rig.Notices.Length == 1);
        await Until(() => rig.Monitor.State == new MonitorState.OnlineDisabled(Hades));
    }

    [Fact]
    public async Task Ignoring_ends_the_session_and_including_again_starts_another()
    {
        await using var rig = new Rig();
        rig.Start();
        await rig.OpenAsync(Hades);
        await rig.RecordingAsync();
        rig.Time.Advance(SixMinutes);
        rig.Monitor.Apply(Hades, rig.Settings.Get(Hades) with { Rule = DetectionRule.Ignore });
        await Until(() => rig.Notices.Length == 1);
        await Until(() => rig.Monitor.State is MonitorState.Waiting);

        rig.Detector.Foreground = Hades;
        rig.Monitor.MonitorForegroundApp();
        await rig.RecordingAsync(2);
        Assert.True(Assert.IsType<MonitorState.Measuring>(rig.Monitor.State).ChosenByUser);
    }

    [Fact]
    public async Task A_second_game_waits_for_the_first_to_close()
    {
        await using var rig = new Rig();
        rig.Settings.DefaultTargetFps = 90;
        rig.Start();
        var first = await rig.OpenAsync(Hades);
        await rig.RecordingAsync();
        await rig.OpenAsync(Rdr2, processId: 2);
        Assert.Single(rig.Capture.Streams);
        rig.Time.Advance(SixMinutes);
        await rig.SendAsync(new GameExited(first));
        var second = await rig.RecordingAsync(2);

        Assert.Equal(Rdr2, second.Game.Game);
        Assert.Equal(Rdr2, Assert.IsType<MonitorState.Measuring>(rig.Monitor.State).Game);
        Assert.Equal(2, rig.Settings.GetAll().Count);
        Assert.All(rig.Settings.GetAll(), saved => Assert.Equal(90, saved.Settings.TargetFps));
        await Until(() => rig.Notices.Length == 1);
    }

    [Fact]
    public async Task A_capture_that_cannot_start_is_told_once_and_not_retried()
    {
        await using var rig = new Rig();
        rig.Start();
        var game = await rig.OpenAsync(Hades);
        var stream = await rig.RecordingAsync();
        stream.Fail("Sem permissão.");
        await Until(() => rig.Notices.Length == 1 && rig.Store.Count("Delete") == 1);
        await rig.SendAsync(new GameFocusChanged(game, false));
        await rig.StopAsync();

        Assert.Equal(new Notice("A medição de Hades II não começou", "Sem permissão."), rig.Notices[0]);
        Assert.Single(rig.Capture.Streams);
    }

    [Fact]
    public async Task A_capture_that_stops_midway_is_reported_when_the_game_closes()
    {
        await using var rig = new Rig();
        rig.Start();
        var game = await rig.OpenAsync(Hades);
        var stream = await rig.RecordingAsync();
        await rig.FramesAsync(stream, 1, 2);
        rig.Time.Advance(SixMinutes);
        stream.Fail("Parou.");
        await Until(() => rig.Notices.Length == 1);
        await Until(() => rig.Monitor.State is MonitorState.Waiting);

        Assert.Equal(new Notice("A medição de Hades II parou",
            "O que foi medido até as 20:20 está salvo e vai entrar no relatório."), rig.Notices[0]);
        Assert.Equal(1, rig.Store.Count("End"));
        Assert.Equal(0, rig.Store.Count("Load"));
        rig.Time.Advance(SixMinutes);
        await rig.SendAsync(new GameExited(game));
        await Until(() => rig.Notices.Length == 2);
        Assert.Equal("Hades II: relatório pronto", rig.Notices[1].Title);
        Assert.Equal(SixMinutes.TotalSeconds, rig.Store.Sessions[0].Duration!.Value.TotalSeconds, 2.0);
    }

    [Fact]
    public async Task A_failing_sensor_does_not_end_the_session()
    {
        await using var rig = new Rig();
        rig.Sensors.Fails = true;
        rig.Start();
        await rig.OpenAsync(Hades);
        await rig.RecordingAsync();
        await rig.TicksAsync(3);

        Assert.IsType<MonitorState.Measuring>(rig.Monitor.State);
        Assert.Empty(rig.Notices);
        Assert.Single(File.ReadAllLines(Path.Combine(rig.Root, "kiwi.log")), line => line.Contains("Sensores"));
    }

    [Fact]
    public async Task A_full_disk_ends_the_session_with_a_notice()
    {
        await using var rig = new Rig();
        rig.Start();
        await rig.OpenAsync(Hades);
        var stream = await rig.RecordingAsync();
        rig.Store.FailAppends = true;
        await rig.FramesAsync(stream, 1);
        rig.Time.Advance(TimeSpan.FromSeconds(2));
        await Until(() => rig.Sensors.Reads == 1 && rig.Time.HasTimer);
        rig.Time.Advance(TimeSpan.FromSeconds(2));
        await Until(() => rig.Notices.Length == 1);

        Assert.Equal("A medição de Hades II parou", rig.Notices[0].Title);
        Assert.Contains("disco", rig.Notices[0].Text);
        Assert.True(stream.Closed);
    }

    [Fact]
    public async Task A_report_that_fails_leaves_the_session_pending_and_no_file()
    {
        await using var rig = new Rig();
        rig.Generator.Fails = true;
        rig.Start();
        var game = await rig.OpenAsync(Hades);
        await rig.RecordingAsync();
        rig.Time.Advance(SixMinutes);
        await rig.SendAsync(new GameExited(game));
        await Until(() => rig.Notices.Length == 1);

        Assert.StartsWith("Não foi possível criar o relatório", rig.Notices[0].Title);
        Assert.Empty(rig.ReportFilesOnDisk);
        Assert.Single(rig.Store.GetPending());
        Assert.Null(rig.Monitor.LastReportPath);
    }
}
