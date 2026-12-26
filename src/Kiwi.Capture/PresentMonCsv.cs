using System.Buffers;
using System.Buffers.Text;
using Kiwi.Core.Contracts;

namespace Kiwi.Capture;

/// <summary>
/// Reads the CSV of one PresentMon run straight from its bytes, without a string per line or field.
/// Columns are found by name in the header.
/// </summary>
internal sealed class PresentMonCsv
{
    private const int MaxLineLength = 4096;
    private const int NeededColumns = 3;

    // Index of each needed column, or -1 until the header is read.
    private int _swapChain = -1;
    private int _time = -1;
    private int _msBetweenPresents = -1;
    private int _columns;

    /// <summary>
    /// Takes the next row out of <paramref name="buffer"/>. False when no whole line is left: a line
    /// without its line break may be half written, so it stays there. Malformed lines are skipped.
    /// </summary>
    /// <exception cref="CaptureException">The header lacks a column.</exception>
    public bool TryRead(ref ReadOnlySequence<byte> buffer, out PresentMonRow row)
    {
        Span<byte> copy = stackalloc byte[MaxLineLength];
        while (buffer.PositionOf((byte)'\n') is { } end)
        {
            var line = buffer.Slice(0, end);
            buffer = buffer.Slice(buffer.GetPosition(1, end));
            if (line.Length > MaxLineLength) continue;

            scoped ReadOnlySpan<byte> text;
            if (line.IsSingleSegment) text = line.FirstSpan;
            else
            {
                line.CopyTo(copy);
                text = copy[..(int)line.Length];
            }

            text = text.TrimEnd((byte)'\r');
            if (_columns == 0) ReadHeader(text);
            else if (TryParse(text, out row)) return true;
        }

        row = default;
        return false;
    }

    private void ReadHeader(ReadOnlySpan<byte> line)
    {
        if (line.StartsWith("\uFEFF"u8)) line = line[3..];
        if (line.IsEmpty) return;

        var index = 0;
        foreach (var range in line.Split((byte)','))
        {
            var name = line[range];
            if (name.SequenceEqual("SwapChainAddress"u8)) _swapChain = index;
            else if (name.SequenceEqual("TimeInQPC"u8)) _time = index;
            else if (name.SequenceEqual("MsBetweenPresents"u8)) _msBetweenPresents = index;
            index++;
        }

        if (_swapChain < 0 || _time < 0 || _msBetweenPresents < 0)
            throw new CaptureException("A versão do PresentMon instalada não é compatível com o Kiwi.");
        _columns = index;
    }

    private bool TryParse(ReadOnlySpan<byte> line, out PresentMonRow row)
    {
        // The first column is the executable name, which PresentMon does not quote: any comma beyond
        // the expected ones belongs to it.
        var extra = line.Count((byte)',') + 1 - _columns;
        row = default;
        if (extra < 0) return false;

        ulong swapChain = 0;
        long time = 0;
        double ms = 0;
        var found = 0;
        var index = -extra;
        foreach (var range in line.Split((byte)','))
        {
            var field = line[range];
            if (index == _swapChain)
            {
                if (field.StartsWith("0x"u8) && Utf8Parser.TryParse(field[2..], out swapChain, out var used, 'x')
                    && used == field.Length - 2) found++;
            }
            else if (index == _time)
            {
                if (Utf8Parser.TryParse(field, out time, out var used) && used == field.Length) found++;
            }
            else if (index == _msBetweenPresents)
            {
                if (Utf8Parser.TryParse(field, out ms, out var used) && used == field.Length) found++;
            }
            index++;
        }

        row = new PresentMonRow(time, swapChain, ms);
        return found == NeededColumns;
    }
}
