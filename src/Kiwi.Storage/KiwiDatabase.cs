using System.Collections.Concurrent;
using System.Globalization;
using Kiwi.Core.Contracts;
using Kiwi.Core.Models;
using Microsoft.Data.Sqlite;

namespace Kiwi.Storage;

/// <summary>
/// The sessions and the game settings in one SQLite file. Create one and share it: a single connection
/// serves all threads, one at a time, and the settings are answered from memory.
/// </summary>
/// <remarks>
/// WAL with synchronous=NORMAL: whatever was written survives the death of the process; a power cut may
/// lose the last moments, but does not corrupt the file.
/// </remarks>
public sealed class KiwiDatabase : ISessionStore, IGameSettingsStore
{
    // Version 2 has the tables of version 1, with the blobs of version 2 in them.
    private const int SchemaVersion = 2;
    private const int VacuumStepPages = 1024;

    private const string InfoColumns =
        "id, game_path, game_name, started_at, offset_minutes, target_fps, safe_mode, has_hardware, cpu, gpu";

    private readonly Lock _lock = new();
    private readonly ConcurrentDictionary<string, SavedGame> _settings = new(StringComparer.OrdinalIgnoreCase);
    // Replaced as a whole, so that Get allocates nothing.
    private volatile GameSettings _default = GameSettings.Default;
    private readonly SqliteConnection _connection;
    private bool _disposed;

    /// <summary>Opens the database, creating the file and its folder if needed.</summary>
    /// <remarks>
    /// A file that is not a readable database is renamed, never deleted, and an empty one takes its
    /// place: see <see cref="SetAsidePath"/>.
    /// </remarks>
    /// <exception cref="InvalidOperationException">The file was written by a newer version of Kiwi.</exception>
    public KiwiDatabase(string path)
    {
        path = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        try
        {
            _connection = Open(path);
        }
        catch (SqliteException e) when (e.SqliteErrorCode is 11 or 26) // SQLITE_CORRUPT, SQLITE_NOTADB
        {
            SetAsidePath = SetAside(path);
            _connection = Open(path);
        }
    }

    /// <summary>
    /// Where the unreadable database found on opening went, or null if there was none. The user should be
    /// told: their history is in that file.
    /// </summary>
    public string? SetAsidePath { get; }

    public void Begin(SessionInfo info)
    {
        lock (_lock)
        {
            using var command = Command(
                $"""
                INSERT INTO sessions ({InfoColumns}, game_key, started_utc)
                VALUES ($id, $path, $name, $started, $offset, $target, $safe, $hasHardware, $cpu, $gpu, $key, $utc)
                """,
                ("$id", info.Id.ToByteArray()),
                ("$path", info.Game.ExecutablePath),
                ("$name", info.Game.Name),
                ("$started", info.StartedAt.Ticks),
                ("$offset", (int)info.StartedAt.Offset.TotalMinutes),
                ("$target", info.TargetFps),
                ("$safe", info.SafeMode),
                ("$hasHardware", info.Hardware is not null),
                ("$cpu", info.Hardware?.Cpu),
                ("$gpu", info.Hardware?.Gpu),
                ("$key", Key(info.Game)),
                ("$utc", info.StartedAt.UtcTicks));
            command.ExecuteNonQuery();
        }
    }

    public void AppendFrames(Guid sessionId, ReadOnlySpan<Frame> frames)
    {
        if (!frames.IsEmpty) Append(sessionId, Kind.Frames, Blobs.EncodeFrames(frames));
    }

    public void AppendSensors(Guid sessionId, ReadOnlySpan<SensorSample> samples)
    {
        if (!samples.IsEmpty) Append(sessionId, Kind.Sensors, Blobs.EncodeSensors(samples));
    }

    public void AppendFocusChange(Guid sessionId, FocusChange change) =>
        Append(sessionId, Kind.Focus, Blobs.EncodeFocus(change));

    public void End(Guid sessionId, TimeSpan duration)
    {
        lock (_lock)
        {
            using var command = Command("UPDATE sessions SET duration = $duration WHERE id = $id",
                ("$duration", duration.Ticks), ("$id", sessionId.ToByteArray()));
            RequireSession(command.ExecuteNonQuery(), sessionId);
        }
    }

    public IReadOnlyList<SessionInfo> GetPending()
    {
        lock (_lock)
        {
            using var command = Command(
                $"SELECT {InfoColumns} FROM sessions WHERE summary IS NULL ORDER BY started_utc");
            using var reader = command.ExecuteReader();
            var pending = new List<SessionInfo>();
            while (reader.Read()) pending.Add(ReadInfo(reader));
            return pending;
        }
    }

    public SessionData? Load(Guid sessionId)
    {
        SessionInfo info;
        TimeSpan? ended;
        var chunks = new List<(Kind Kind, byte[] Data)>();
        lock (_lock)
        {
            using var session = Command($"SELECT {InfoColumns}, duration FROM sessions WHERE id = $id",
                ("$id", sessionId.ToByteArray()));
            using var sessionReader = session.ExecuteReader();
            if (!sessionReader.Read()) return null;
            info = ReadInfo(sessionReader);
            ended = sessionReader.IsDBNull(10) ? null : new TimeSpan(sessionReader.GetInt64(10));

            using var command = Command("SELECT kind, data FROM chunks WHERE session_id = $id ORDER BY id",
                ("$id", sessionId.ToByteArray()));
            using var reader = command.ExecuteReader();
            while (reader.Read()) chunks.Add(((Kind)reader.GetInt32(0), reader.GetFieldValue<byte[]>(1)));
        }

        if (chunks.Count == 0) return null;

        // Decoded outside the lock: a long session takes a while, and another one may be running.
        // Sized up front: a list of over a million frames that grows by doubling takes twice the memory.
        var frames = new List<Frame>(chunks.Sum(c => c.Kind == Kind.Frames ? Blobs.Count(c.Data) : 0));
        var sensors = new List<SensorSample>();
        var focus = new List<FocusChange>();
        foreach (var (kind, data) in chunks)
        {
            switch (kind)
            {
                case Kind.Frames: Blobs.DecodeFrames(data, frames); break;
                case Kind.Sensors: Blobs.DecodeSensors(data, sensors); break;
                case Kind.Focus: Blobs.DecodeFocus(data, focus); break;
            }
        }

        frames = InTimeOrder(frames, f => f.Time);
        sensors = InTimeOrder(sensors, s => s.Time);
        focus = InTimeOrder(focus, c => c.Time);
        var duration = ended ?? new[]
        {
            frames.Count > 0 ? frames[^1].Time : TimeSpan.Zero,
            sensors.Count > 0 ? sensors[^1].Time : TimeSpan.Zero,
            focus.Count > 0 ? focus[^1].Time : TimeSpan.Zero,
        }.Max();
        return new SessionData(info, duration, frames, sensors, focus);
    }

    /// <summary>Keeps the summary of a session that was begun. The session's own <see cref="SessionInfo"/> stays.</summary>
    public void SaveSummary(SessionSummary summary)
    {
        var blob = Blobs.EncodeSummary(summary);
        lock (_lock)
        {
            using var command = Command("UPDATE sessions SET summary = $summary WHERE id = $id",
                ("$summary", blob), ("$id", summary.Info.Id.ToByteArray()));
            RequireSession(command.ExecuteNonQuery(), summary.Info.Id);
        }
    }

    public SessionSummary? GetPreviousSummary(Game game, DateTimeOffset before)
    {
        lock (_lock)
        {
            using var command = Command(
                $"""
                SELECT {InfoColumns}, summary FROM sessions
                WHERE game_key = $key AND started_utc < $before AND summary IS NOT NULL
                ORDER BY started_utc DESC LIMIT 1
                """,
                ("$key", Key(game)), ("$before", before.UtcTicks));
            using var reader = command.ExecuteReader();
            return reader.Read()
                ? Blobs.DecodeSummary(reader.GetFieldValue<byte[]>(10), ReadInfo(reader))
                : null;
        }
    }

    public void Delete(Guid sessionId)
    {
        lock (_lock)
        {
            ThrowIfDisposed();
            using var transaction = _connection.BeginTransaction();
            using var command = Command(
                "DELETE FROM chunks WHERE session_id = $id; DELETE FROM sessions WHERE id = $id",
                ("$id", sessionId.ToByteArray()));
            command.Transaction = transaction;
            command.ExecuteNonQuery();
            transaction.Commit();
        }

        ReleaseFreeSpace();
    }

    public void DeleteRawDataBefore(DateTimeOffset cutoff)
    {
        lock (_lock)
        {
            using var command = Command(
                """
                DELETE FROM chunks WHERE session_id IN
                    (SELECT id FROM sessions WHERE summary IS NOT NULL AND started_utc < $cutoff)
                """,
                ("$cutoff", cutoff.UtcTicks));
            command.ExecuteNonQuery();
        }

        ReleaseFreeSpace();
    }

    public GameSettings Get(Game game) =>
        _settings.TryGetValue(game.ExecutablePath, out var saved) ? saved.Settings : _default;

    public IReadOnlyList<SavedGame> GetAll() =>
        [.. _settings.Values.OrderBy(saved => saved.Game.Name, StringComparer.OrdinalIgnoreCase)];

    public double DefaultTargetFps
    {
        get => _default.TargetFps;
        set
        {
            lock (_lock)
            {
                using var command = Command(
                    "INSERT OR REPLACE INTO preferences (name, value) VALUES ('default_target_fps', $value)",
                    ("$value", value));
                command.ExecuteNonQuery();
                _default = GameSettings.Default with { TargetFps = value };
            }
        }
    }

    public void Save(Game game, GameSettings settings)
    {
        lock (_lock)
        {
            using var command = Command(
                """
                INSERT OR REPLACE INTO settings (game_key, game_path, game_name, rule, target_fps, online_enabled)
                VALUES ($key, $path, $name, $rule, $target, $online)
                """,
                ("$key", Key(game)),
                ("$path", game.ExecutablePath),
                ("$name", game.Name),
                ("$rule", (int)settings.Rule),
                ("$target", settings.TargetFps),
                ("$online", settings.OnlineEnabled));
            command.ExecuteNonQuery();
            _settings[game.ExecutablePath] = new SavedGame(game, settings);
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            _disposed = true;
            _connection.Dispose();
        }
    }

    // SQLite's NOCASE only knows ASCII, so paths are compared through an upper-case copy.
    private static string Key(Game game) => game.ExecutablePath.ToUpperInvariant();

    private SqliteConnection Open(string path)
    {
        // Without pooling, disposing closes the file.
        var connection = new SqliteConnection(
            new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
        try
        {
            connection.Open();

            var version = Scalar(connection, "PRAGMA user_version");
            if (version > SchemaVersion)
            {
                throw new InvalidOperationException(
                    "O histórico foi gravado por uma versão mais nova do Kiwi. Atualize o Kiwi.");
            }

            // page_size and auto_vacuum only take effect if set before the file has anything in it, WAL included.
            // Pages of 8 KiB because an append of a few seconds is about 3 KiB: with 4 KiB pages only one
            // fits in each, and the file is half as big again.
            // cache_size is in KiB when negative.
            Execute(connection,
                """
                PRAGMA page_size = 8192;
                PRAGMA auto_vacuum = INCREMENTAL;
                PRAGMA journal_mode = WAL;
                PRAGMA synchronous = NORMAL;
                PRAGMA cache_size = -512;
                PRAGMA journal_size_limit = 4194304;
                """);
            if (version == 0) CreateSchema(connection);
            // From here on an older Kiwi would not understand the file, and must say so.
            else if (version < SchemaVersion) Execute(connection, $"PRAGMA user_version = {SchemaVersion}");
            LoadSettings(connection);
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    private static void CreateSchema(SqliteConnection connection)
    {
        using var transaction = connection.BeginTransaction();
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText =
            $"""
            CREATE TABLE sessions (
                id BLOB PRIMARY KEY,
                game_key TEXT NOT NULL,
                game_path TEXT NOT NULL,
                game_name TEXT NOT NULL,
                started_at INTEGER NOT NULL,
                offset_minutes INTEGER NOT NULL,
                started_utc INTEGER NOT NULL,
                target_fps REAL NOT NULL,
                safe_mode INTEGER NOT NULL,
                has_hardware INTEGER NOT NULL,
                cpu TEXT,
                gpu TEXT,
                duration INTEGER,
                summary BLOB);
            CREATE INDEX sessions_by_game ON sessions (game_key, started_utc);
            CREATE TABLE chunks (
                id INTEGER PRIMARY KEY,
                session_id BLOB NOT NULL,
                kind INTEGER NOT NULL,
                data BLOB NOT NULL);
            CREATE INDEX chunks_by_session ON chunks (session_id);
            CREATE TABLE settings (
                game_key TEXT PRIMARY KEY,
                game_path TEXT NOT NULL,
                game_name TEXT NOT NULL,
                rule INTEGER NOT NULL,
                target_fps REAL NOT NULL,
                online_enabled INTEGER NOT NULL);
            CREATE TABLE preferences (name TEXT PRIMARY KEY, value REAL NOT NULL);
            PRAGMA user_version = {SchemaVersion};
            """;
        command.ExecuteNonQuery();
        transaction.Commit();
    }

    private void LoadSettings(SqliteConnection connection)
    {
        _settings.Clear();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT game_path, game_name, rule, target_fps, online_enabled FROM settings";
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            var game = new Game(reader.GetString(0), reader.GetString(1));
            _settings[game.ExecutablePath] = new SavedGame(game, new GameSettings(
                (DetectionRule)reader.GetInt32(2), reader.GetDouble(3), reader.GetBoolean(4)));
        }

        using var preferences = connection.CreateCommand();
        preferences.CommandText = "SELECT value FROM preferences WHERE name = 'default_target_fps'";
        if (preferences.ExecuteScalar() is double target) _default = GameSettings.Default with { TargetFps = target };
    }

    private static string SetAside(string path)
    {
        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmssfff", CultureInfo.InvariantCulture);
        var aside = Path.Combine(Path.GetDirectoryName(path)!,
            $"{Path.GetFileNameWithoutExtension(path)}.corrompido-{stamp}{Path.GetExtension(path)}");

        // The side files go along: they belong to that database and would spoil the new one.
        foreach (var suffix in (ReadOnlySpan<string>)["-wal", "-shm", ""])
        {
            if (File.Exists(path + suffix)) File.Move(path + suffix, aside + suffix);
        }

        return aside;
    }

    private void Append(Guid sessionId, Kind kind, byte[] data)
    {
        lock (_lock)
        {
            // A single statement is its own transaction, so the append is all or nothing.
            using var command = Command(
                """
                INSERT INTO chunks (session_id, kind, data)
                SELECT $id, $kind, $data WHERE EXISTS (SELECT 1 FROM sessions WHERE id = $id)
                """,
                ("$id", sessionId.ToByteArray()), ("$kind", (int)kind), ("$data", data));
            RequireSession(command.ExecuteNonQuery(), sessionId);
        }
    }

    /// <summary>Shrinks the file in small steps, letting appends in between them.</summary>
    private void ReleaseFreeSpace()
    {
        long free, before = long.MaxValue;
        do
        {
            lock (_lock)
            {
                if (_disposed) return;
                // The pragma frees one page for each row read.
                using (var command = Command($"PRAGMA incremental_vacuum({VacuumStepPages})"))
                using (var reader = command.ExecuteReader())
                {
                    while (reader.Read()) { }
                }

                free = Scalar(_connection, "PRAGMA freelist_count");
                if (free == 0 || free >= before)
                {
                    // The file itself only gets shorter when the log is copied back into it.
                    Execute(_connection, "PRAGMA wal_checkpoint(TRUNCATE)");
                    return;
                }

                before = free;
            }
        }
        while (true);
    }

    private SqliteCommand Command(string sql, params ReadOnlySpan<(string Name, object? Value)> parameters)
    {
        ThrowIfDisposed();
        var command = _connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        return command;
    }

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(_disposed, this);

    private static void Execute(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private static long Scalar(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return (long)command.ExecuteScalar()!;
    }

    private static void RequireSession(int rows, Guid sessionId)
    {
        if (rows == 0) throw new InvalidOperationException($"Unknown session {sessionId}.");
    }

    private static SessionInfo ReadInfo(SqliteDataReader reader)
    {
        var offset = TimeSpan.FromMinutes(reader.GetInt32(4));
        return new SessionInfo(
            new Guid(reader.GetFieldValue<byte[]>(0)),
            new Game(reader.GetString(1), reader.GetString(2)),
            new DateTimeOffset(reader.GetInt64(3), offset),
            reader.GetDouble(5),
            reader.GetBoolean(6),
            reader.GetBoolean(7)
                ? new Hardware(
                    reader.IsDBNull(8) ? null : reader.GetString(8),
                    reader.IsDBNull(9) ? null : reader.GetString(9))
                : null);
    }

    // Each append is in order already; this only does work if the appends overlapped.
    private static List<T> InTimeOrder<T>(List<T> items, Func<T, TimeSpan> time)
    {
        for (var i = 1; i < items.Count; i++)
        {
            if (time(items[i]) < time(items[i - 1])) return [.. items.OrderBy(time)];
        }

        return items;
    }

    private enum Kind
    {
        Frames = 0,
        Sensors = 1,
        Focus = 2,
    }
}
