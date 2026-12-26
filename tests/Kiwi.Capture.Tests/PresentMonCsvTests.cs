using System.Buffers;
using System.Text;
using Kiwi.Core.Contracts;
using static Kiwi.Capture.Tests.Fixtures;

namespace Kiwi.Capture.Tests;

public class PresentMonCsvTests
{
    [Fact]
    public void Reads_columns_by_name()
    {
        var rows = Parse(Csv(
            "Application,Other,MsBetweenPresents,TimeInQPC,SwapChainAddress",
            "game.exe,x,6.94450000000000,123456789012,0x205D1928CC0"));

        Assert.Equal(new PresentMonRow(123456789012, 0x205D1928CC0, 6.9445), Assert.Single(rows));
    }

    [Fact]
    public void Accepts_byte_order_mark_and_commas_in_the_executable_name()
    {
        var rows = Parse(Csv("\uFEFF" + Header, "a,b.exe,1,0xA,100,5"));

        Assert.Equal(new PresentMonRow(100, 0xA, 5), Assert.Single(rows));
    }

    [Fact]
    public void Skips_malformed_rows()
    {
        var rows = Parse(Csv(Header, "game.exe,1,0xA", "game.exe,1,0xA,NA,5", "game.exe,1,0xA,100,NA",
            "game.exe,1,zz,100,5", "", "game.exe,1,0xA,200,5"));

        Assert.Equal(200, Assert.Single(rows).Timestamp);
    }

    [Fact]
    public void Leaves_a_line_without_line_break_in_the_buffer()
    {
        var buffer = new ReadOnlySequence<byte>(
            Encoding.UTF8.GetBytes($"{Header}\ngame.exe,1,0xA,100,5\ngame.exe,1,0xA,200,6"));
        var csv = new PresentMonCsv();

        Assert.True(csv.TryRead(ref buffer, out _));
        Assert.False(csv.TryRead(ref buffer, out _));
        Assert.Equal("game.exe,1,0xA,200,6", Encoding.UTF8.GetString(buffer));
    }

    [Fact]
    public void Reads_a_line_split_between_segments()
    {
        var bytes = Csv(Header, Line(1));
        var first = new Segment(bytes.AsMemory(0, bytes.Length - 8), 0);
        var last = new Segment(bytes.AsMemory(bytes.Length - 8), bytes.Length - 8);
        first.Append(last);
        var buffer = new ReadOnlySequence<byte>(first, 0, last, last.Memory.Length);

        Assert.True(new PresentMonCsv().TryRead(ref buffer, out var row));
        Assert.Equal(Row(1), row);
    }

    [Fact]
    public void Rejects_a_header_without_a_needed_column()
    {
        var error = Assert.Throws<CaptureException>(
            () => Parse(Csv("Application,SwapChainAddress,TimeInMs,MsBetweenPresents")));

        Assert.Contains("PresentMon", error.Message);
    }

    private static List<PresentMonRow> Parse(byte[] bytes)
    {
        var buffer = new ReadOnlySequence<byte>(bytes);
        var csv = new PresentMonCsv();
        var rows = new List<PresentMonRow>();
        while (csv.TryRead(ref buffer, out var row)) rows.Add(row);
        return rows;
    }

    private sealed class Segment : ReadOnlySequenceSegment<byte>
    {
        public Segment(ReadOnlyMemory<byte> memory, long index)
        {
            Memory = memory;
            RunningIndex = index;
        }

        public void Append(Segment next) => Next = next;
    }
}
