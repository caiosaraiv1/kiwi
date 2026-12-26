namespace Kiwi.Capture;

/// <summary>What Kiwi reads from one line of PresentMon's CSV.</summary>
/// <param name="Timestamp">QueryPerformanceCounter value at which the game called Present.</param>
internal readonly record struct PresentMonRow(long Timestamp, ulong SwapChain, double MsBetweenPresents);
