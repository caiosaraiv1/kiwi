using Kiwi.Core;
using Kiwi.Core.Models;
using Kiwi.TestData;

namespace Kiwi.Storage.Tests;

/// <summary>A database in its own temporary folder, removed afterwards.</summary>
public abstract class TempDatabase : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("kiwi-storage-").FullName;
    private readonly List<KiwiDatabase> _opened = [];

    protected TempDatabase() => DatabasePath = Path.Combine(_folder, "kiwi.db");

    protected string DatabasePath { get; }

    protected KiwiDatabase Open(string? path = null)
    {
        var database = new KiwiDatabase(path ?? DatabasePath);
        _opened.Add(database);
        return database;
    }

    /// <summary>
    /// The files as they are on disk while the database is still open, which is what a killed process
    /// leaves behind.
    /// </summary>
    protected string CopyAsIfKilled()
    {
        var copy = Path.Combine(_folder, "killed.db");
        foreach (var suffix in (string[])["", "-wal"])
        {
            using var source = new FileStream(DatabasePath + suffix, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var target = File.Create(copy + suffix);
            source.CopyTo(target);
        }

        return copy;
    }

    public void Dispose()
    {
        foreach (var database in _opened) database.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    protected static SessionInfo Info(
        DateTimeOffset? startedAt = null, string path = @"C:\Games\A\a.exe", Hardware? hardware = null) =>
        new(Guid.NewGuid(), new Game(path, "A"), startedAt ?? new DateTimeOffset(2026, 12, 1, 20, 0, 0, TimeSpan.Zero),
            SessionLimits.DefaultTargetFps, SafeMode: false, hardware);

    protected static SessionSummary Summary(SessionInfo info, double averageFps = 100) => new(
        info, TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(9), 54_000, averageFps, 70.125, 45.5, 3, 1.25,
        null, null, null, new SensorStats(97.5, 100), new SensorStats(65.1, 80), null);

    protected static void Append(KiwiDatabase database, SessionData session, int framesPerAppend)
    {
        var id = session.Info.Id;
        database.Begin(session.Info);
        foreach (var change in session.FocusChanges) database.AppendFocusChange(id, change);
        var frames = session.Frames.ToArray();
        for (var i = 0; i < frames.Length; i += framesPerAppend)
        {
            database.AppendFrames(id, frames.AsSpan(i, Math.Min(framesPerAppend, frames.Length - i)));
        }

        foreach (var samples in session.Sensors.Chunk(2)) database.AppendSensors(id, samples);
    }

    protected static void AssertSame(SessionData expected, SessionData? actual)
    {
        Assert.NotNull(actual);
        Assert.Equal(expected.Info, actual.Info);
        Assert.Equal(expected.Duration, actual.Duration);
        Assert.Equal(expected.Frames, actual.Frames);
        Assert.Equal(expected.Sensors, actual.Sensors);
        Assert.Equal(expected.FocusChanges, actual.FocusChanges);
    }

    protected static SessionData[] Samples() => [SampleSessions.Rdr2(), SampleSessions.Stutters()];
}
