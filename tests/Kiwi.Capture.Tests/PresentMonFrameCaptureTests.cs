using System.ComponentModel;
using System.IO.Pipelines;
using Kiwi.Core.Contracts;
using Kiwi.Core.Models;
using static Kiwi.Capture.Tests.Fixtures;

namespace Kiwi.Capture.Tests;

public class PresentMonFrameCaptureTests
{
    private static readonly RunningGame Game = new(new Game(@"C:\game.exe", "Game"), 1, IsOnline: false);

    private readonly Queue<FakeProcess> _runs = new();
    private readonly List<FakeProcess> _started = [];
    private readonly TaskCompletionSource _gameExit = new(TaskCreationOptions.RunContinuationsAsynchronously);

    [Fact]
    public async Task Delivers_what_was_captured_and_ends_when_the_game_closes()
    {
        var run = Add(dies: false, Line(10), Line(20));

        var frames = Capture(TestContext.Current.CancellationToken);
        await run.Started.Task;
        _gameExit.SetResult();

        Assert.Equal(2, (await frames).Count);
        Assert.True(run.Disposed);
    }

    [Fact]
    public async Task Does_not_start_for_a_game_already_closed()
    {
        _gameExit.SetResult();

        Assert.Empty(await Capture(TestContext.Current.CancellationToken));
        Assert.Empty(_started);
    }

    [Fact]
    public async Task Cancellation_flushes_and_ends_without_throwing()
    {
        var run = Add(dies: false, Line(10), Line(20));
        using var cancellation = new CancellationTokenSource();

        var frames = Capture(cancellation.Token);
        await run.Started.Task;
        cancellation.Cancel();

        Assert.Equal(2, (await frames).Count);
        Assert.True(run.Disposed);
    }

    [Fact]
    public async Task A_dead_PresentMon_is_restarted_and_the_next_frame_marked()
    {
        Add(dies: true, Line(10), Line(20));
        var second = Add(dies: false, Line(500), Line(510));
        using var cancellation = new CancellationTokenSource();

        var frames = Capture(cancellation.Token);
        await second.Started.Task;
        cancellation.Cancel();

        Assert.Equal([(10, false), (20, false), (500, true), (510, false)],
            (await frames).Select(f => ((int)f.Time.TotalMilliseconds, f.AfterGap)));
    }

    [Fact]
    public async Task Gives_up_after_the_restart_limit_having_delivered_the_frames()
    {
        for (var i = 0; i <= PresentMonFrameCapture.MaxRestarts; i++) Add(dies: true, Line(i * 100 + 10));
        var frames = new List<Frame>();

        var error = await Assert.ThrowsAsync<CaptureException>(async () =>
        {
            await foreach (var frame in Create().CaptureAsync(Game, Clock(), TestContext.Current.CancellationToken))
                frames.Add(frame);
        });

        Assert.Contains("várias vezes", error.Message);
        Assert.Equal(PresentMonFrameCapture.MaxRestarts + 1, frames.Count);
        Assert.All(_started, run => Assert.True(run.Disposed));
    }

    [Fact]
    public async Task Says_when_Windows_refuses_the_capture_without_retrying()
    {
        Add(dies: true).Denied = true;

        var error = await Assert.ThrowsAsync<CaptureException>(
            () => Capture(TestContext.Current.CancellationToken));

        Assert.Contains("administrador", error.Message);
        Assert.Single(_started);
    }

    [Fact]
    public async Task A_PresentMon_that_cannot_start_is_a_capture_error()
    {
        var capture = new PresentMonFrameCapture(
            _ => throw new Win32Exception(2), (_, _) => _gameExit.Task, TimeSpan.Zero);

        await Assert.ThrowsAsync<CaptureException>(async () =>
        {
            await foreach (var _ in capture.CaptureAsync(Game, Clock(), TestContext.Current.CancellationToken)) { }
        });
    }

    [Fact]
    public async Task Disposing_early_ends_the_run()
    {
        var run = Add(dies: false, Line(10), Line(2000, between: 1990));

        await foreach (var _ in Create().CaptureAsync(Game, Clock(), TestContext.Current.CancellationToken))
            break;

        Assert.True(run.Disposed);
    }

    private FakeProcess Add(bool dies, params string[] lines)
    {
        var run = new FakeProcess(Csv([Header, .. lines]), dies);
        _runs.Enqueue(run);
        return run;
    }

    private PresentMonFrameCapture Create() => new(
        _ =>
        {
            var run = _runs.Dequeue();
            _started.Add(run);
            run.Started.SetResult();
            return run;
        },
        (_, _) => _gameExit.Task,
        TimeSpan.Zero);

    private async Task<List<Frame>> Capture(CancellationToken cancellationToken)
    {
        var frames = new List<Frame>();
        await foreach (var frame in Create().CaptureAsync(Game, Clock(), cancellationToken)) frames.Add(frame);
        return frames;
    }

    /// <summary>Writes its CSV and then either dies or stays running until asked to stop.</summary>
    private sealed class FakeProcess : ICaptureProcess
    {
        private readonly Pipe _pipe = new();

        public FakeProcess(byte[] csv, bool dies)
        {
            _pipe.Writer.WriteAsync(csv).AsTask().GetAwaiter().GetResult();
            if (dies) _pipe.Writer.Complete();
            Output = _pipe.Reader.AsStream();
        }

        public Stream Output { get; }
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool Denied { get; set; }
        public bool Disposed { get; private set; }

        public Task StopAsync()
        {
            _pipe.Writer.Complete();
            return Task.CompletedTask;
        }

        public Task<bool> WasDeniedAsync() => Task.FromResult(Denied);

        public ValueTask DisposeAsync()
        {
            Disposed = true;
            return ValueTask.CompletedTask;
        }
    }
}
