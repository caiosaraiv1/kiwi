namespace Kiwi.Detection.Tests;

public sealed class GameLibraryTests : IDisposable
{
    private const string Uninstall = @"HKCU\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";

    private readonly string _root = Directory.CreateTempSubdirectory("kiwi-detection-").FullName;
    private readonly FakeRegistry _registry = new();

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string In(params string[] parts) => Path.Combine([_root, .. parts]);

    private void Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    private GameList Load() => new GameLibrary(_registry, In("ProgramData"), [_root]).Load();

    private static string Escape(string path) => path.Replace(@"\", @"\\");

    [Fact]
    public void Missing_keys_and_folders_give_an_empty_list()
    {
        var games = Load();

        Assert.Empty(games.WindowsList);
        Assert.Empty(games.Folders);
    }

    [Fact]
    public void Reads_the_windows_list_ignoring_case_and_slashes()
    {
        const string Children = @"HKCU\System\GameConfigStore\Children";
        _registry.Set(Children + @"\a", "MatchedExeFullPath", "C:/Games/One/one.exe");
        _registry.Set(Children + @"\b", "Type", "1");

        var games = Load();

        Assert.Single(games.WindowsList);
        Assert.True(games.Contains(@"c:\games\one\ONE.EXE"));
    }

    [Fact]
    public void Reads_every_steam_library_and_the_titles()
    {
        var steam = In("Steam");
        var second = In("Second Library");
        _registry.Set(@"HKCU\Software\Valve\Steam", "SteamPath", steam.Replace('\\', '/'));
        Write(Path.Combine(steam, "steamapps", "libraryfolders.vdf"), $$"""
            "libraryfolders"
            {
                "0"
                {
                    "path"		"{{Escape(steam)}}"
                    "apps"
                    {
                        "228980"		"132595752"
                    }
                }
                "1"
                {
                    "path"		"{{Escape(second)}}"
                }
                "2"
                {
                    "path"		"{{Escape(In("Unplugged"))}}"
                }
            }
            """);
        Directory.CreateDirectory(Path.Combine(steam, "steamapps", "common"));
        Directory.CreateDirectory(Path.Combine(second, "steamapps", "common"));
        Write(Path.Combine(second, "steamapps", "appmanifest_1.acf"), """
            "AppState"
            {
                "name"		"Say \"Hi\""
                "installdir"		"SayHi"
            }
            """);

        var games = Load();

        Assert.True(games.Contains(Path.Combine(steam, "steamapps", "common", "A", "a.exe")));
        var executable = Path.Combine(second, "steamapps", "common", "SayHi", "bin", "hi.exe");
        Assert.True(games.Contains(executable));
        Assert.Equal("Say \"Hi\"", games.NameOf(executable));
        Assert.False(games.Contains(Path.Combine(steam, "steam.exe")));
    }

    [Fact]
    public void Reads_epic_games_and_skips_its_tools_and_broken_manifests()
    {
        var manifests = In("ProgramData", "Epic", "EpicGamesLauncher", "Data", "Manifests");
        Write(Path.Combine(manifests, "broken.item"), "{");
        Write(Path.Combine(manifests, "game.item"),
            $$"""{ "AppCategories": ["public", "games"], "DisplayName": "A Game", "InstallLocation": "{{Escape(In("Epic", "Game"))}}" }""");
        Write(Path.Combine(manifests, "engine.item"),
            $$"""{ "AppCategories": ["engines"], "DisplayName": "Engine", "InstallLocation": "{{Escape(In("Epic", "Engine"))}}" }""");

        var games = Load();

        Assert.Equal("A Game", Assert.Single(games.Folders).Name);
        Assert.True(games.Contains(In("Epic", "Game", "g.exe")));
    }

    [Fact]
    public void Reads_the_other_stores_from_the_registry()
    {
        const string Machine = @"HKLM\SOFTWARE\WOW6432Node\";
        _registry.Set(Machine + @"GOG.com\Games\1", "path", In("Gog"));
        _registry.Set(Machine + @"Ubisoft\Launcher\Installs\2", "InstallDir", In("Ubisoft").Replace('\\', '/') + "/");
        _registry.Set(Machine + @"EA Games\Some Title", "Install Dir", In("Ea"));
        _registry.Set(Uninstall + @"\Riot Game valorant.live", "InstallLocation", In("Riot", "VALORANT"));
        _registry.Set(Uninstall + @"\Riot Game Riot_Client.", "InstallLocation", In("Riot", "Client"));
        _registry.Set(Uninstall + @"\Overwatch", "InstallLocation", In("Overwatch"));
        _registry.Set(Uninstall + @"\Overwatch", "UninstallString", @"C:\Agent\Blizzard Uninstaller.exe --uid=prometheus");
        _registry.Set(Uninstall + @"\Battle.net", "InstallLocation", In("Battle.net"));
        _registry.Set(Uninstall + @"\Battle.net", "UninstallString", @"C:\Agent\Blizzard Uninstaller.exe --uid=battle.net");
        _registry.Set(Uninstall + @"\roblox-player", "InstallLocation", In("Roblox"));
        _registry.Set(Uninstall + @"\Editor", "InstallLocation", In("Editor"));
        Directory.CreateDirectory(In("XboxGames", "Forza"));

        var games = Load();

        Assert.Equal(
            ["Ea", "Forza", "Gog", "Overwatch", "Roblox", "Ubisoft", "VALORANT"],
            games.Folders.Select(folder => Path.GetFileName(Path.TrimEndingDirectorySeparator(folder.Path))).Order());
        Assert.Equal("Some Title", games.NameOf(In("Ea", "game.exe")));
    }

    [Theory]
    [InlineData(@"C:\")]
    [InlineData("")]
    [InlineData("relative")]
    public void A_drive_or_a_partial_path_is_not_a_game_folder(string location)
    {
        _registry.Set(Uninstall + @"\roblox-player", "InstallLocation", location);

        Assert.Empty(Load().Folders);
    }
}
