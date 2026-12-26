using Microsoft.Win32;

namespace Kiwi.App.Ui;

internal static class SystemTheme
{
    /// <summary>Theme of the taskbar, where the tray icon sits.</summary>
    public static bool TaskbarIsLight => IsLight("SystemUsesLightTheme");

    /// <summary>Theme of apps, which the tray menu follows.</summary>
    public static bool AppsAreLight => IsLight("AppsUseLightTheme");

    private static bool IsLight(string name) =>
        Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", name, 1) is not 0;
}
