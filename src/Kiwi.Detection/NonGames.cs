namespace Kiwi.Detection;

/// <summary>
/// Executables that show up in the Windows list or in store folders and are never the game itself.
/// The user's Include overrides it.
/// </summary>
internal static class NonGames
{
    private static readonly HashSet<string> Names = new(StringComparer.OrdinalIgnoreCase)
    {
        // Store and publisher launchers
        "steam.exe", "steamwebhelper.exe", "steamservice.exe",
        "EpicGamesLauncher.exe", "EpicWebHelper.exe", "EpicOnlineServicesInstaller.exe",
        "Battle.net.exe", "Agent.exe",
        "RiotClientServices.exe", "RiotClientUx.exe", "RiotClientUxRender.exe", "Riot Client.exe",
        "LeagueClient.exe", "LeagueClientUx.exe", "LeagueClientUxRender.exe",
        "GalaxyClient.exe", "upc.exe", "UbisoftConnect.exe", "UbisoftGameLauncher.exe",
        "EADesktop.exe", "EALauncher.exe", "Origin.exe",
        "SocialClubHelper.exe", "RockstarService.exe", "PlayGTAV.exe", "PlayRDR2.exe", "FiveM.exe", "RedM.exe",
        "Minecraft.exe", "MinecraftLauncher.exe", "gamelaunchhelper.exe",

        // Game launchers
        "Launcher.exe", "REDprelauncher.exe", "REDlauncher.exe", "ffxivboot.exe", "ffxivlauncher64.exe",
        "NewWorldLauncher.exe", "marvelrivals_launcher.exe", "df_launcher.exe", "squad_launcher.exe", "zula_launcher.exe",

        // Crash reporters
        "crashpad_handler.exe", "CrashReportClient.exe", "CrashReporter.exe", "CrashHandler.exe",
        "CrashSender.exe", "BugSplatHD.exe", "BsSndRpt.exe", "BsSndRpt64.exe",

        // Anti-cheat services and the wrappers that start protected games
        "EasyAntiCheat.exe", "EasyAntiCheat_EOS.exe", "EasyAntiCheat_Setup.exe", "start_protected_game.exe",
        "BEService.exe", "BEService_x64.exe", "vgc.exe", "vgtray.exe",
        "EAAntiCheat.GameService.exe", "EAAntiCheat.GameServiceLauncher.exe",
        "rainbowsix_BE.exe", "GTA5_BE.exe", "GTA5_Enhanced_BE.exe", "TslGame_BE.exe", "ArkAscended_BE.exe",
        "fortniteclient-win64-shipping_eac_eos.exe", "fortniteclient-win64-shipping_be.exe",

        // Overlays, VR runtime and tools
        "gameoverlayui.exe", "gameoverlayui64.exe", "Discord.exe", "obs64.exe", "RTSS.exe", "MSIAfterburner.exe",
        "DS4Windows.exe", "DSX.exe", "reWASD.exe",
        "vrserver.exe", "vrmonitor.exe", "vrcompositor.exe", "vrdashboard.exe", "vrwebhelper.exe",

        // Wallpaper Engine
        "wallpaper32.exe", "wallpaper64.exe", "webwallpaper32.exe", "webwallpaper64.exe", "ui32.exe",

        // Installers
        "DXSETUP.exe", "dotNetFx40_Full_setup.exe", "oalinst.exe",

        // Windows itself
        "explorer.exe",
    };

    // Versioned names.
    private static readonly string[] Prefixes = ["UnityCrashHandler", "vc_redist", "vcredist", "unins0"];

    public static bool Contains(string fileName) =>
        Names.Contains(fileName)
        || Array.Exists(Prefixes, prefix => fileName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
}
