using Kiwi.App.Monitoring;
using Kiwi.Core.Models;
using static Kiwi.App.Tests.Rig;

namespace Kiwi.App.Tests;

public class RecoveryTests
{
    private static readonly DateTimeOffset Evening = new(2026, 12, 23, 23, 0, 0, TimeSpan.Zero);

    private static FakeStore.Stored Pending(double minutes, Game? game = null, double? endedAt = null)
    {
        var session = new FakeStore.Stored(
            new SessionInfo(Guid.NewGuid(), game ?? Hades, Evening, 60, SafeMode: false));
        session.Focus.Add(new FocusChange(TimeSpan.Zero, true));
        session.Frames.Add(new Frame(TimeSpan.FromMinutes(minutes), 10));
        session.Duration = endedAt is { } end ? TimeSpan.FromMinutes(end) : null;
        return session;
    }

    private static async Task RecoverAsync(Rig rig)
    {
        rig.Start();
        await Until(() => rig.Store.Count("DeleteRawDataBefore") == 1);
    }

    [Fact]
    public async Task An_interrupted_session_is_reported_with_the_time_it_goes_to()
    {
        await using var rig = new Rig();
        rig.Store.Add(Pending(12));
        await RecoverAsync(rig);

        var notice = Assert.Single(rig.Notices);
        Assert.Equal("Sessão de Hades II recuperada", notice.Title);
        Assert.Equal("A medição foi interrompida. O relatório vai até as 23:12.", notice.Text);
        Assert.Equal(["2026-12-23 23h00 Hades II.html"], rig.ReportFilesOnDisk);
        Assert.Empty(rig.Store.GetPending());
    }

    [Fact]
    public async Task An_ended_session_that_was_not_analyzed_is_just_ready()
    {
        await using var rig = new Rig();
        rig.Store.Add(Pending(12, endedAt: 12.01));
        await RecoverAsync(rig);

        Assert.Equal("Hades II: relatório pronto", Assert.Single(rig.Notices).Title);
    }

    [Fact]
    public async Task Short_and_empty_sessions_are_deleted()
    {
        await using var rig = new Rig();
        rig.Store.Add(Pending(3));
        rig.Store.Add(new FakeStore.Stored(new SessionInfo(Guid.NewGuid(), Rdr2, Evening, 60, false)));
        await RecoverAsync(rig);

        Assert.Empty(rig.Store.Sessions);
        Assert.Empty(rig.Notices);
    }

    [Fact]
    public async Task A_broken_session_is_kept_does_not_stop_the_others_and_is_given_up_on()
    {
        await using var rig = new Rig();
        var broken = Pending(20);
        rig.Store.Add(broken);
        rig.Store.Add(Pending(12, Rdr2));
        rig.Store.Broken.Add(broken.Info.Id);
        await RecoverAsync(rig);
        Assert.Single(rig.Notices);
        Assert.Equal(broken.Info.Id, Assert.Single(rig.Store.GetPending()).Id);

        // Later starts, over the same files and history.
        for (var start = 2; start <= 5; start++)
        {
            var finisher = new SessionFinisher(rig.Store, null!, null!, rig.Reports, new ErrorLog(Path.Combine(rig.Root, "kiwi.log")));
            Assert.Null(finisher.Recover(broken.Info));
        }

        Assert.Equal(3, rig.Store.Count("Load") - 1);
        Assert.Single(rig.Store.GetPending());
    }
}
