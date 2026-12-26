using System.Runtime.InteropServices;

namespace Kiwi.Sensors;

/// <summary>
/// The clock Task Manager shows: the base frequency times "% Processor Performance", from Windows'
/// performance counters. PDH is used directly, as it is far lighter than WMI or PerformanceCounter.
/// </summary>
internal sealed partial class PerformanceCounterClock : ICpuClock
{
    // The performance percentage goes above 100 under boost, and would be capped without NoCap100.
    private const uint FormatDouble = 0x200;
    private const uint NoCap100 = 0x8000;

    private readonly nint _query;
    private readonly nint _frequency;
    private readonly nint _performance;

    public PerformanceCounterClock()
    {
        Check(PdhOpenQueryW(null, 0, out _query));
        try
        {
            // English names work on every Windows language.
            Check(PdhAddEnglishCounterW(_query, @"\Processor Information(_Total)\Processor Frequency", 0, out _frequency));
            Check(PdhAddEnglishCounterW(_query, @"\Processor Information(_Total)\% Processor Performance", 0, out _performance));

            // The percentage is a rate, so it needs a first sample to compare against.
            Check(PdhCollectQueryData(_query));
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public float? Read() =>
        PdhCollectQueryData(_query) == 0 && Value(_frequency) is { } mhz && Value(_performance) is { } percent
            ? (float)(mhz * percent / 100)
            : null;

    public void Dispose() => _ = PdhCloseQuery(_query);

    private static double? Value(nint counter) =>
        PdhGetFormattedCounterValue(counter, FormatDouble | NoCap100, 0, out var value) == 0 && value.Status <= 1
            ? value.Number
            : null;

    private static void Check(int status)
    {
        if (status != 0) throw new InvalidOperationException($"PDH error 0x{status:X8}.");
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CounterValue
    {
        public uint Status;
        public double Number;
    }

    [LibraryImport("pdh.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int PdhOpenQueryW(string? dataSource, nint userData, out nint query);

    [LibraryImport("pdh.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int PdhAddEnglishCounterW(nint query, string path, nint userData, out nint counter);

    [LibraryImport("pdh.dll")]
    private static partial int PdhCollectQueryData(nint query);

    [LibraryImport("pdh.dll")]
    private static partial int PdhGetFormattedCounterValue(nint counter, uint format, nint type, out CounterValue value);

    [LibraryImport("pdh.dll")]
    private static partial int PdhCloseQuery(nint query);
}
