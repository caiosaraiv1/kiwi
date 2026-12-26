using Kiwi.Core.Models;

namespace Kiwi.Core.Contracts;

public interface IFrameCapture
{
    /// <summary>
    /// Streams the frames of a running game, in time order, as one continuous sequence. Handled inside:
    /// a game that replaces its swap chain, and a capture process that dies and is restarted, in which
    /// case the next frame comes marked <see cref="Frame.AfterGap"/>.
    /// The sequence ends normally, after delivering what was already captured, when the game closes or
    /// when the token is cancelled; cancelling does not throw.
    /// </summary>
    /// <exception cref="CaptureException">The capture cannot start or cannot go on.</exception>
    IAsyncEnumerable<Frame> CaptureAsync(RunningGame game, SessionClock clock, CancellationToken cancellationToken);
}

/// <param name="message">In Portuguese, ready to be shown to the user.</param>
public sealed class CaptureException(string message, Exception? innerException = null)
    : Exception(message, innerException);
