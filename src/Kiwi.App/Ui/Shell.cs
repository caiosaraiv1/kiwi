using System.Diagnostics;

namespace Kiwi.App.Ui;

internal static class Shell
{
    public const string PawnIoPage = "https://pawnio.eu/";

    /// <summary>
    /// Opens a file, folder or link as the user, not as administrator: Explorer hands the request to the
    /// shell that is already running unelevated.
    /// </summary>
    public static void Open(string target) =>
        Process.Start(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), $"\"{target}\"")
            .Dispose();

    public static void OpenFolder(string folder)
    {
        Directory.CreateDirectory(folder);
        Open(folder);
    }

    /// <summary>Opens the report, or its folder if the file is gone.</summary>
    public static void OpenReport(string path, string reportsFolder)
    {
        if (File.Exists(path))
        {
            Open(path);
        }
        else
        {
            OpenFolder(reportsFolder);
        }
    }
}
