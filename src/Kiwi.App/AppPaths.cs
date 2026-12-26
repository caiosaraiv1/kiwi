namespace Kiwi.App;

/// <summary>
/// Where Kiwi keeps its files. Local, not synced: the report promises not to leave the computer. KIWI_DATA
/// moves them, for trials that must not mix with the real history.
/// </summary>
internal static class AppPaths
{
    private static readonly string Root = Environment.GetEnvironmentVariable("KIWI_DATA") ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Kiwi");

    /// <summary>One Kiwi per data folder, so that a trial can run beside the real one.</summary>
    public static string InstanceName => Environment.GetEnvironmentVariable("KIWI_DATA") is null
        ? @"Local\Kiwi"
        : @"Local\Kiwi:" + Path.GetFullPath(Root).ToUpperInvariant().Replace('\\', '/');

    public static string Database => Path.Combine(Root, "kiwi.db");

    public static string Log => Path.Combine(Root, "kiwi.log");

    public static string Reports => Path.Combine(Root, "Relatórios");
}
