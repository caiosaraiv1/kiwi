using System.Text.RegularExpressions;

namespace Kiwi.Sensors;

/// <summary>Turns the names Windows and the drivers give into short product names.</summary>
internal static partial class HardwareNames
{
    public static string? Cpu(string? name) => Clean(name, CpuNoise());

    public static string? Gpu(string? name) => Clean(name, GpuNoise());

    private static string? Clean(string? name, Regex noise)
    {
        if (name is null) return null;
        // In "Core(TM)2" the mark is all that separates the words.
        var unmarked = Marks().Replace(name, mark => char.IsDigit(name.ElementAtOrDefault(mark.Index + mark.Length)) ? " " : "");
        var cleaned = Spaces().Replace(noise.Replace(unmarked, " "), " ").Trim();
        return cleaned.Length == 0 ? null : cleaned;
    }

    [GeneratedRegex(@"\((R|TM|C)\)", RegexOptions.IgnoreCase)]
    private static partial Regex Marks();

    // "Core" is only dropped before "i7" and the like: in "Core Ultra 7" and "Core 2 Duo" it is the name.
    [GeneratedRegex(
        @"^\s*\d+(st|nd|rd|th) Gen\b|\b(AMD|Intel|CPU|APU)\b|\bCore\s+(?=i\d)|@.*$" +
        @"|\b(with|w/)\s*Radeon.*$|\b([\w]+-Core\s+)?Processor\b|\b\w+-Core\b",
        RegexOptions.IgnoreCase)]
    private static partial Regex CpuNoise();

    [GeneratedRegex(@"^\s*(AMD|NVIDIA|Intel)\b", RegexOptions.IgnoreCase)]
    private static partial Regex GpuNoise();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
