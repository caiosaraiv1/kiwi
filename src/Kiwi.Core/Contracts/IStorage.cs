using Kiwi.Core.Models;

namespace Kiwi.Core.Contracts;

/// <summary>
/// Sessions on disk. Synchronous because SQLite is. Safe to call from several threads. Appends are
/// atomic: after a crash, everything appended before is still readable.
/// </summary>
public interface ISessionStore : IDisposable
{
    void Begin(SessionInfo info);

    void AppendFrames(Guid sessionId, ReadOnlySpan<Frame> frames);

    void AppendSensors(Guid sessionId, ReadOnlySpan<SensorSample> samples);

    void AppendFocusChange(Guid sessionId, FocusChange change);

    /// <summary>Marks the session as ended.</summary>
    void End(Guid sessionId, TimeSpan duration);

    /// <summary>
    /// Sessions without a summary, oldest first: interrupted before <see cref="End"/>, or ended but not
    /// analyzed. To be recovered at startup.
    /// </summary>
    IReadOnlyList<SessionInfo> GetPending();

    /// <summary>
    /// Loads the raw data, or null if there is none. For a session that was never ended, the duration
    /// is the time of its last record.
    /// </summary>
    SessionData? Load(Guid sessionId);

    void SaveSummary(SessionSummary summary);

    /// <summary>The latest summary of the same game that started before the given time, or null.</summary>
    SessionSummary? GetPreviousSummary(Game game, DateTimeOffset before);

    /// <summary>Removes the session and everything about it.</summary>
    void Delete(Guid sessionId);

    /// <summary>Deletes the raw data of summarized sessions started before the given time and keeps the summaries.</summary>
    void DeleteRawDataBefore(DateTimeOffset cutoff);
}

/// <summary>User choices per game. Safe to call from several threads.</summary>
public interface IGameSettingsStore
{
    /// <summary>
    /// A game that was never saved gets <see cref="GameSettings.Default"/> with <see cref="DefaultTargetFps"/>.
    /// </summary>
    GameSettings Get(Game game);

    /// <summary>Every game ever saved, by name.</summary>
    IReadOnlyList<SavedGame> GetAll();

    /// <summary>Target of the games not saved yet. Persisted.</summary>
    double DefaultTargetFps { get; set; }

    void Save(Game game, GameSettings settings);
}
