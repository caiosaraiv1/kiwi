using System.ComponentModel;
using System.IO.Pipelines;
using System.Runtime.CompilerServices;
using Kiwi.Core;
using Kiwi.Core.Contracts;
using Kiwi.Core.Models;

namespace Kiwi.Capture;

/// <summary>
/// Frame capture through PresentMon. Frames are delivered about a second after being presented (see
/// <see cref="FrameStream"/>) and must be consumed as they come: a consumer that stalls blocks
/// PresentMon, which then loses frames.
/// </summary>
/// <remarks>
/// The only holes marked <see cref="Frame.AfterGap"/> are those of a PresentMon restart. It can also stop
/// delivering frames for seconds while the game keeps presenting, and nothing in its output tells that
/// apart from a game that really froze, so no guess is made: a real stutter is never marked.
/// </remarks>
public sealed class PresentMonFrameCapture : IFrameCapture
{
    internal const int MaxRestarts = 3;

    private readonly Func<int, ICaptureProcess> _start;
    private readonly Func<int, CancellationToken, Task> _waitForGameExit;
    private readonly TimeSpan _settle;

    /// <param name="presentMonPath">Full path of PresentMon.exe.</param>
    public PresentMonFrameCapture(string presentMonPath)
    {
        var path = Path.GetFullPath(presentMonPath);
        var cleaned = false;
        _start = gameProcessId =>
        {
            if (!cleaned)
            {
                EtwSessions.StopOrphans(path);
                cleaned = true;
            }
            return PresentMonProcess.Start(path, gameProcessId);
        };
        _waitForGameExit = GameProcess.WaitForExitAsync;
        _settle = TimeSpan.FromSeconds(1);
    }

    /// <param name="settle">Time given to the last frames, and to a game exit, to show up.</param>
    internal PresentMonFrameCapture(
        Func<int, ICaptureProcess> start, Func<int, CancellationToken, Task> waitForGameExit, TimeSpan settle)
    {
        _start = start;
        _waitForGameExit = waitForGameExit;
        _settle = settle;
    }

    public async IAsyncEnumerable<Frame> CaptureAsync(
        RunningGame game, SessionClock clock, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        using var finished = new CancellationTokenSource();
        var gameExit = _waitForGameExit(game.ProcessId, finished.Token);
        var cancelled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var registration = cancellationToken.Register(() => cancelled.TrySetResult());
        var frames = new FrameStream(clock);

        try
        {
            for (var restarts = 0; !gameExit.IsCompleted && !cancellationToken.IsCancellationRequested; restarts++)
            {
                await using var process = Start(game.ProcessId);
                var runEnded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                var stopper = StopWhenOverAsync(process, gameExit, cancelled.Task, runEnded.Task);

                var reader = PipeReader.Create(process.Output, new StreamPipeReaderOptions(leaveOpen: true));
                var csv = new PresentMonCsv();
                try
                {
                    while (true)
                    {
                        // Not cancellable: after a cancellation the rest is still read, until the end.
                        var result = await ReadAsync(reader).ConfigureAwait(false);
                        var buffer = result.Buffer;
                        while (csv.TryRead(ref buffer, out var row))
                        {
                            frames.Add(row);
                            while (frames.TryTake(out var frame)) yield return frame;
                        }
                        reader.AdvanceTo(buffer.Start, buffer.End);
                        if (result.IsCompleted) break;
                    }
                }
                finally
                {
                    runEnded.TrySetResult();
                    await stopper.ConfigureAwait(false);
                    await reader.CompleteAsync().ConfigureAwait(false);
                }

                while (frames.TryTake(out var frame, flush: true)) yield return frame;

                // PresentMon ended. Either it was asked to, or the game is closing, or it failed.
                if (cancellationToken.IsCancellationRequested) break;
                await Task.WhenAny(gameExit, cancelled.Task, Task.Delay(_settle)).ConfigureAwait(false);
                if (gameExit.IsCompleted || cancellationToken.IsCancellationRequested) break;

                if (await process.WasDeniedAsync().ConfigureAwait(false))
                    throw new CaptureException("O Windows não permitiu medir os quadros. Abra o Kiwi como "
                        + "administrador ou adicione seu usuário ao grupo \"Usuários de log de desempenho\".");
                if (restarts == MaxRestarts)
                    throw new CaptureException("A medição de quadros parou várias vezes e não pôde continuar.");
                frames.MarkGap();
            }
        }
        finally
        {
            finished.Cancel();
        }
    }

    private ICaptureProcess Start(int gameProcessId)
    {
        try
        {
            return _start(gameProcessId);
        }
        catch (Exception e) when (e is Win32Exception or IOException or InvalidOperationException)
        {
            throw new CaptureException("Não foi possível iniciar a medição de quadros. Reinstale o Kiwi.", e);
        }
    }

    // A pipe broken by a dying PresentMon is just the end of its output.
    // PresentMon flushes row by row, so this runs about once per frame: pooled to not allocate then.
    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    private static async ValueTask<ReadResult> ReadAsync(PipeReader reader)
    {
        try
        {
            return await reader.ReadAsync().ConfigureAwait(false);
        }
        catch (IOException)
        {
            return new ReadResult(default, isCanceled: false, isCompleted: true);
        }
    }

    private async Task StopWhenOverAsync(ICaptureProcess process, Task gameExit, Task cancelled, Task runEnded)
    {
        var first = await Task.WhenAny(gameExit, cancelled, runEnded).ConfigureAwait(false);
        if (first == runEnded) return;
        // The last frames of a closing game are still on their way.
        if (first == gameExit) await Task.WhenAny(cancelled, Task.Delay(_settle)).ConfigureAwait(false);
        await process.StopAsync().ConfigureAwait(false);
    }
}
