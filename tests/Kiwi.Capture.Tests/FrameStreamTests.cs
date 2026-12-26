using System.Buffers;
using System.Globalization;
using System.Text;
using Kiwi.Core.Models;
using Kiwi.TestData;
using static Kiwi.Capture.Tests.Fixtures;

namespace Kiwi.Capture.Tests;

public class FrameStreamTests
{
    private readonly FrameStream _stream = new(Clock());

    [Fact]
    public void Holds_frames_for_a_moment_before_delivering()
    {
        _stream.Add(Row(100));
        _stream.Add(Row(1100));
        Assert.False(_stream.TryTake(out _));

        _stream.Add(Row(1101));
        Assert.True(_stream.TryTake(out var frame));
        Assert.Equal(TimeSpan.FromMilliseconds(100), frame.Time);
        Assert.Equal(10, frame.FrameTimeMs);
        Assert.False(_stream.TryTake(out _));
    }

    [Fact]
    public void Late_rows_are_put_in_order_and_do_not_become_stutters()
    {
        // As PresentMon writes them: a long frame that never was, then the rows it skipped, with 0.
        var frames = Run(Row(10), Row(20), Row(60, between: 40), Row(30, between: 0), Row(40, between: 0),
            Row(50, between: 0), Row(70));

        Assert.Equal([10, 20, 30, 40, 50, 60, 70], frames.Select(f => f.Time.TotalMilliseconds));
        Assert.All(frames, f => Assert.Equal(10, f.FrameTimeMs, 6));
    }

    [Fact]
    public void A_real_stutter_is_kept_and_not_marked()
    {
        var frames = Run(Row(10), Row(5010, between: 5000));

        Assert.Equal(new Frame(TimeSpan.FromMilliseconds(5010), 5000), frames[1]);
    }

    [Fact]
    public void Drops_repeated_timestamps_rows_too_late_and_a_first_row_without_frame_time()
    {
        var frames = Run(Row(5, between: 0), Row(10), Row(10), Row(2000, between: 1990), Row(2001, between: 1));
        Assert.Equal([10, 2000, 2001], frames.Select(f => f.Time.TotalMilliseconds));

        _stream.Add(Row(1500));
        Assert.False(_stream.TryTake(out _, flush: true));
    }

    [Fact]
    public void Drops_frames_from_before_the_session()
    {
        var frames = Run(Row(-20), Row(-10), Row(0), Row(10));

        Assert.Equal([0, 10], frames.Select(f => f.Time.TotalMilliseconds));
        Assert.All(frames, f => Assert.Equal(10, f.FrameTimeMs));
    }

    [Fact]
    public void Follows_a_replaced_swap_chain()
    {
        var old = Enumerable.Range(1, 10).Select(i => Row(i * 10, chain: 0xA));
        // The new chain measures its first frame from a present that is not written.
        var next = Enumerable.Range(1, 10).Select(i => Row(400 + i * 10, chain: 0xB));

        var frames = Run([.. old, .. next]);

        Assert.Equal(20, frames.Count);
        Assert.All(frames, f => Assert.Equal(10, f.FrameTimeMs));
    }

    [Fact]
    public void Follows_a_new_swap_chain_that_presents_slowly()
    {
        var frames = Run(Row(10, chain: 0xA), Row(20, chain: 0xA),
            Row(1500, between: 200, chain: 0xB), Row(1700, between: 200, chain: 0xB));

        Assert.Equal([10, 20, 1500, 1700], frames.Select(f => f.Time.TotalMilliseconds));
        Assert.Equal(200, frames[^1].FrameTimeMs);
    }

    [Theory]
    [InlineData(0xA)]
    [InlineData(0xB)]
    public void Keeps_the_main_one_of_two_simultaneous_swap_chains(ulong first)
    {
        var main = Enumerable.Range(1, 600).Select(i => Row(i * 7, between: 7, chain: 0xA));
        var minor = Enumerable.Range(1, 120).Select(i => Row(i * 35 + 1, between: 35, chain: 0xB));
        var rows = main.Concat(minor)
            .OrderBy(r => r.Timestamp)
            .SkipWhile(r => r.SwapChain != first);

        var frames = Run([.. rows]);

        // A secondary chain seen first may give one frame before the main one is known.
        var mine = frames.SkipWhile(f => f.FrameTimeMs != 7).ToList();
        Assert.True(frames.Count - mine.Count <= 1);
        Assert.True(mine.Count >= 590);
        Assert.All(mine, f => Assert.Equal(7, f.FrameTimeMs, 6));
    }

    [Fact]
    public void Marks_the_frame_after_a_gap_with_the_length_of_the_hole()
    {
        var before = Run(Row(10), Row(20));
        _stream.MarkGap();
        var after = Run(Row(3020), Row(3030));

        Assert.All(before, f => Assert.False(f.AfterGap));
        Assert.Equal(new Frame(TimeSpan.FromMilliseconds(3020), 3000, AfterGap: true), after[0]);
        Assert.Equal(new Frame(TimeSpan.FromMilliseconds(3030), 10), after[1]);
    }

    [Fact]
    public void A_gap_before_any_frame_is_not_marked()
    {
        _stream.MarkGap();

        Assert.False(Assert.Single(Run(Row(10))).AfterGap);
    }

    [Fact]
    public void Joins_the_two_swap_chains_of_the_real_excerpt()
    {
        // The excerpt was recorded with milliseconds since the capture start instead of QPC.
        var lines = SampleSessions.Rdr2RawExcerpt().ReadToEnd().ReplaceLineEndings("\n")
            .Split('\n', StringSplitOptions.RemoveEmptyEntries);
        var time = Array.IndexOf(lines[0].Split(','), "TimeInMs");
        for (var i = 1; i < lines.Length; i++)
        {
            var fields = lines[i].Split(',');
            var ms = double.Parse(fields[time], CultureInfo.InvariantCulture);
            fields[time] = (Start + (long)Math.Round(ms * 10_000)).ToString(CultureInfo.InvariantCulture);
            lines[i] = string.Join(',', fields);
        }
        lines[0] = lines[0].Replace(",TimeInMs,", ",TimeInQPC,");

        var buffer = new ReadOnlySequence<byte>(Encoding.UTF8.GetBytes(string.Join('\n', lines) + "\n"));
        var csv = new PresentMonCsv();
        var rows = new List<PresentMonRow>();
        while (csv.TryRead(ref buffer, out var row)) rows.Add(row);
        var frames = Run([.. rows]);

        Assert.Equal(2, rows.Select(r => r.SwapChain).Distinct().Count());
        Assert.Equal(40, frames.Count);
        Assert.Equal(frames.OrderBy(f => f.Time), frames);
        Assert.All(frames, f => Assert.False(f.AfterGap));
        // Only the pause while the game replaced the chain is longer, and it is nobody's frame time.
        Assert.All(frames, f => Assert.InRange(f.FrameTimeMs, 0.1, 50));
    }

    private List<Frame> Run(params PresentMonRow[] rows)
    {
        var frames = new List<Frame>();
        foreach (var row in rows)
        {
            _stream.Add(row);
            while (_stream.TryTake(out var frame)) frames.Add(frame);
        }
        while (_stream.TryTake(out var frame, flush: true)) frames.Add(frame);
        return frames;
    }
}
