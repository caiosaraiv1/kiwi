using System.Globalization;
using System.Text;
using Kiwi.Core;

namespace Kiwi.Capture.Tests;

internal static class Fixtures
{
    public const string Header = "Application,ProcessID,SwapChainAddress,TimeInQPC,MsBetweenPresents";

    /// <summary>QPC value of the start of the session, at 10 MHz.</summary>
    public const long Start = 1_000_000_000;

    public static SessionClock Clock() => new(new FixedTime());

    public static PresentMonRow Row(double ms, double between = 10, ulong chain = 0xA) =>
        new(Start + (long)Math.Round(ms * 10_000), chain, between);

    public static string Line(double ms, double between = 10, ulong chain = 0xA) => string.Create(
        CultureInfo.InvariantCulture, $"game.exe,1,0x{chain:X},{Start + (long)Math.Round(ms * 10_000)},{between}");

    public static byte[] Csv(params string[] lines) =>
        Encoding.UTF8.GetBytes(string.Concat(lines.Select(line => line + "\r\n")));

    private sealed class FixedTime : TimeProvider
    {
        public override long TimestampFrequency => 10_000_000;
        public override long GetTimestamp() => Start;
    }
}
