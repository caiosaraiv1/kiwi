using Kiwi.Core.Contracts;
using Kiwi.Core.Models;

namespace Kiwi.Core.Analysis;

public sealed class SessionAnalyzer : ISessionAnalyzer
{
    public SessionAnalysis Analyze(SessionData session, SessionSummary? previous)
    {
        var measurement = Measurement.Of(session);
        var worst = WorstStretchFinder.Find(session, measurement);
        return new SessionAnalysis(
            measurement.Summary,
            Compare(measurement.Summary, previous),
            SuggestionRules.Apply(session, measurement, worst?.Cause),
            measurement.Stutters,
            worst);
    }

    private static SummaryComparison? Compare(SessionSummary current, SessionSummary? previous) =>
        previous is null || previous.FrameCount == 0 || current.FrameCount == 0
            ? null
            : new SummaryComparison(
                previous,
                current.AverageFps - previous.AverageFps,
                current.OnePercentLowFps - previous.OnePercentLowFps,
                current.PercentBelowTarget - previous.PercentBelowTarget);
}
