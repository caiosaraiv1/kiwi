namespace Kiwi.App;

/// <summary>Where Kiwi keeps its files. Local, not synced: the report promises not to leave the computer.</summary>
internal static class AppPaths
{
    private static readonly string Root = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Kiwi");

    public static string Database => Path.Combine(Root, "kiwi.db");

    public static string Reports => Path.Combine(Root, "Relatórios");
}
