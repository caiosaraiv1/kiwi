using Kiwi.Core.Analysis;
using Kiwi.Core.Models;
using Kiwi.TestData;

namespace Kiwi.Storage.Tests;

public sealed class SessionStoreTests : TempDatabase
{
    [Fact]
    public void Sample_sessions_round_trip_exactly_after_reopening()
    {
        using (var database = Open())
        {
            foreach (var session in Samples())
            {
                Append(database, session, framesPerAppend: 432);
                database.End(session.Info.Id, session.Duration);
            }
        }

        var reopened = Open();

        foreach (var session in Samples()) AssertSame(session, reopened.Load(session.Info.Id));
    }

    [Fact]
    public void Odd_values_round_trip_exactly()
    {
        var info = Info(new DateTimeOffset(2026, 3, 1, 23, 30, 15, TimeSpan.FromMinutes(345)).AddTicks(1),
            @"D:\Jogos\Ação\jogo.exe", new Hardware("Ryzen 7 5700X", null))
            with { TargetFps = 143.999999, SafeMode = true };
        Frame[] frames =
        [
            new(TimeSpan.FromTicks(-70_000), 1.0 / 3),
            new(TimeSpan.FromTicks(1), 6.9444, AfterGap: true),
            new(TimeSpan.FromTicks(2), double.Epsilon),
            new(TimeSpan.FromHours(3), 1e300, AfterGap: true),
            new(TimeSpan.FromHours(3), 0.0001),
        ];
        SensorSample[] sensors =
        [
            new(TimeSpan.FromSeconds(2), new SensorReadings()),
            new(TimeSpan.FromSeconds(4), new SensorReadings(0, -1.5f, 4650.25f, 100, float.NaN, float.MaxValue)),
            new(TimeSpan.FromSeconds(6), new SensorReadings(GpuClock: 3200)),
            new(TimeSpan.FromSeconds(8), new SensorReadings(1, 2, 3, 4, 5, 6, 14_321.5f, 32_681)),
            new(TimeSpan.FromSeconds(10), new SensorReadings(MemoryUsed: 14_000)),
        ];
        FocusChange[] focus = [new(TimeSpan.Zero, true), new(TimeSpan.FromTicks(12_345), false)];
        var database = Open();

        database.Begin(info);
        database.AppendFrames(info.Id, frames);
        database.AppendFrames(info.Id, []);
        database.AppendSensors(info.Id, sensors);
        foreach (var change in focus) database.AppendFocusChange(info.Id, change);
        database.End(info.Id, TimeSpan.FromHours(4));

        var loaded = database.Load(info.Id);
        AssertSame(new SessionData(info, TimeSpan.FromHours(4), frames, sensors, focus), loaded);
        // DateTimeOffset equality only compares the instant.
        Assert.Equal(info.StartedAt.Offset, loaded!.Info.StartedAt.Offset);
        Assert.Equal(info.Game.Name, loaded.Info.Game.Name);
        Assert.Equal(info.Game.ExecutablePath, loaded.Info.Game.ExecutablePath);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Hardware_without_names_is_not_the_same_as_no_hardware(bool hasHardware)
    {
        var info = Info(hardware: hasHardware ? new Hardware(null, null) : null);
        var database = Open();

        database.Begin(info);

        Assert.Equal(info, Assert.Single(database.GetPending()));
    }

    [Fact]
    public void Records_come_back_in_time_order()
    {
        var info = Info();
        var database = Open();
        database.Begin(info);

        database.AppendFrames(info.Id, [new Frame(TimeSpan.FromSeconds(3), 10)]);
        database.AppendFocusChange(info.Id, new FocusChange(TimeSpan.FromSeconds(2), false));
        database.AppendFrames(info.Id, [new Frame(TimeSpan.FromSeconds(1), 20)]);
        database.AppendSensors(info.Id, [new SensorSample(TimeSpan.FromSeconds(4), new SensorReadings())]);
        database.AppendFocusChange(info.Id, new FocusChange(TimeSpan.Zero, true));

        var loaded = database.Load(info.Id)!;
        Assert.Equal([20, 10], loaded.Frames.Select(f => f.FrameTimeMs));
        Assert.Equal([true, false], loaded.FocusChanges.Select(c => c.IsForeground));
        // Never ended: the time of the last record.
        Assert.Equal(TimeSpan.FromSeconds(4), loaded.Duration);
    }

    [Fact]
    public void Nothing_appended_is_lost_when_the_process_dies()
    {
        var session = SampleSessions.Stutters();
        var database = Open();
        Append(database, session, framesPerAppend: 500);

        var recovered = Open(CopyAsIfKilled());

        var pending = Assert.Single(recovered.GetPending());
        var loaded = recovered.Load(pending.Id);
        var last = session.Frames[^1].Time;
        AssertSame(session with { Duration = last }, loaded);
    }

    [Fact]
    public void Pending_sessions_are_those_without_summary_oldest_first()
    {
        var noon = new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
        // Later on the clock, earlier in fact.
        var first = Info(new DateTimeOffset(2026, 12, 1, 13, 0, 0, TimeSpan.FromHours(3)));
        var interrupted = Info(noon);
        var summarized = Info(noon.AddHours(1));
        var database = Open();
        foreach (var info in (SessionInfo[])[summarized, interrupted, first]) database.Begin(info);

        database.End(first.Id, TimeSpan.FromMinutes(10));
        database.End(summarized.Id, TimeSpan.FromMinutes(10));
        database.SaveSummary(Summary(summarized));

        Assert.Equal([first.Id, interrupted.Id], database.GetPending().Select(i => i.Id));
    }

    [Fact]
    public void Writing_to_an_unknown_session_fails()
    {
        var database = Open();
        var id = Guid.NewGuid();

        Assert.Throws<InvalidOperationException>(() => database.AppendFrames(id, [new Frame(TimeSpan.Zero, 1)]));
        Assert.Throws<InvalidOperationException>(() => database.End(id, TimeSpan.Zero));
        Assert.Throws<InvalidOperationException>(() => database.SaveSummary(Summary(Info())));
        Assert.Null(database.Load(id));
    }

    [Fact]
    public void Previous_summary_is_the_latest_by_instant_of_the_same_game_ignoring_case()
    {
        var path = @"C:\Jogos\Ação Épica\jogo.exe";
        var noon = new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
        var older = Info(new DateTimeOffset(2026, 12, 1, 14, 0, 0, TimeSpan.FromHours(3)), path);
        var newer = Info(noon, path.ToUpperInvariant());
        var other = Info(noon.AddMinutes(30), @"C:\Jogos\outro.exe");
        var unfinished = Info(noon.AddMinutes(40), path);
        var database = Open();
        foreach (var info in (SessionInfo[])[older, newer, other, unfinished]) database.Begin(info);
        foreach (var info in (SessionInfo[])[older, newer, other]) database.SaveSummary(Summary(info));
        var game = new Game(@"c:\jogos\AÇÃO ÉPICA\JOGO.EXE", "x");

        var previous = database.GetPreviousSummary(game, noon.AddHours(1));

        Assert.Equal(Summary(newer), previous);
        Assert.Equal(older.Id, database.GetPreviousSummary(game, newer.StartedAt)!.Info.Id);
        Assert.Null(database.GetPreviousSummary(game, older.StartedAt));
    }

    [Fact]
    public void Summaries_round_trip()
    {
        var session = SampleSessions.Stutters();
        var summary = new SessionAnalyzer().Analyze(session, previous: null).Summary;
        var database = Open();
        database.Begin(session.Info);

        database.SaveSummary(summary);

        Assert.Equal(summary, database.GetPreviousSummary(session.Info.Game, DateTimeOffset.MaxValue));
    }

    [Fact]
    public void Data_from_before_memory_was_measured_is_still_read()
    {
        // Without memory, version 1 is the same but for its number and the last byte of the summary.
        SensorSample[] samples = [new(TimeSpan.FromSeconds(2), new SensorReadings(1, 2, 3, 4, 5, 6))];
        var sensors = Blobs.EncodeSensors(samples);
        var summary = Blobs.EncodeSummary(Summary(Info()))[..^1];
        sensors[0] = summary[0] = 1;
        var decoded = new List<SensorSample>();

        Blobs.DecodeSensors(sensors, decoded);
        var info = Info();

        Assert.Equal(samples, decoded);
        Assert.Equal(Summary(info), Blobs.DecodeSummary(summary, info));
    }

    [Fact]
    public void Retention_deletes_only_the_raw_data_of_old_summarized_sessions()
    {
        var cutoff = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);
        var old = Info(cutoff.AddDays(-1));
        var oldPending = Info(cutoff.AddDays(-2), @"C:\b.exe");
        var recent = Info(cutoff, @"C:\c.exe");
        var database = Open();
        foreach (var info in (SessionInfo[])[old, oldPending, recent])
        {
            database.Begin(info);
            database.AppendFrames(info.Id, [new Frame(TimeSpan.FromSeconds(1), 10)]);
        }

        database.SaveSummary(Summary(old));
        database.SaveSummary(Summary(recent));

        database.DeleteRawDataBefore(cutoff);

        Assert.Null(database.Load(old.Id));
        Assert.Equal(Summary(old), database.GetPreviousSummary(old.Game, cutoff));
        Assert.NotNull(database.Load(oldPending.Id));
        Assert.NotNull(database.Load(recent.Id));
    }

    [Fact]
    public void Delete_removes_everything()
    {
        var info = Info();
        var database = Open();
        database.Begin(info);
        database.AppendFrames(info.Id, [new Frame(TimeSpan.FromSeconds(1), 10)]);
        database.SaveSummary(Summary(info));

        database.Delete(info.Id);
        database.Delete(info.Id);

        Assert.Null(database.Load(info.Id));
        Assert.Null(database.GetPreviousSummary(info.Game, DateTimeOffset.MaxValue));
        // The same id is free again, with no records left over.
        database.Begin(info);
        Assert.Null(database.Load(info.Id));
    }

    [Fact]
    public void Deleting_gives_the_space_back()
    {
        var info = Info();
        var frames = Enumerable.Range(1, 100_000)
            .Select(i => new Frame(TimeSpan.FromTicks(i * 69_444L), 6.9444 + i % 100 / 1000.0))
            .ToArray();
        var database = Open();
        database.Begin(info);
        for (var i = 0; i < frames.Length; i += 500) database.AppendFrames(info.Id, frames.AsSpan(i, 500));
        database.SaveSummary(Summary(info));

        database.DeleteRawDataBefore(DateTimeOffset.MaxValue);

        Assert.InRange(new FileInfo(DatabasePath).Length, 1, 100_000);
    }

    [Fact]
    public async Task Threads_can_write_and_read_at_the_same_time()
    {
        var database = Open();
        var game = new Game(@"C:\Games\A\a.exe", "A");

        var writers = Enumerable.Range(0, 4).Select(_ => Task.Run(() =>
        {
            var info = Info();
            database.Begin(info);
            for (var i = 0; i < 100; i++)
            {
                database.AppendFrames(info.Id, [new Frame(TimeSpan.FromMilliseconds(i), 1)]);
                database.Save(game, GameSettings.Default with { TargetFps = i });
                database.Get(game);
                if (i % 20 == 0)
                {
                    database.Load(info.Id);
                    database.GetPending();
                    database.DeleteRawDataBefore(DateTimeOffset.MaxValue);
                }
            }

            return info.Id;
        }, TestContext.Current.CancellationToken)).ToArray();
        var ids = await Task.WhenAll(writers);

        Assert.All(ids, id => Assert.Equal(100, database.Load(id)!.Frames.Count));
        Assert.Equal(99, database.Get(game).TargetFps);
    }

    [Fact]
    public void After_disposing_the_file_is_free()
    {
        var database = Open();
        database.Begin(Info());

        database.Dispose();
        database.Dispose();

        File.Delete(DatabasePath);
        Assert.False(File.Exists(DatabasePath + "-wal"));
        Assert.Throws<ObjectDisposedException>(() => database.GetPending());
    }
}
