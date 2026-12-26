using Kiwi.Core.Models;

namespace Kiwi.Core.Contracts;

public interface ISessionAnalyzer
{
    /// <summary>A session without usable frames gets no suggestion that depends on FPS.</summary>
    /// <param name="previous">Summary of the previous session of the same game, or null if this is the first.</param>
    SessionAnalysis Analyze(SessionData session, SessionSummary? previous);
}

public interface IReportGenerator
{
    /// <summary>Writes a single HTML document that works offline, with no external files.</summary>
    void Write(SessionData session, SessionAnalysis analysis, TextWriter output);
}
