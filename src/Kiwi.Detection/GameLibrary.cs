using System.Security;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Kiwi.Detection;

/// <summary>A folder whose executables are probably games.</summary>
/// <param name="Path">Full path ending in a separator.</param>
/// <param name="Name">Title of the game installed there, if the store says.</param>
internal sealed record GameFolder(string Path, string? Name);

/// <summary>What Windows and the stores say is installed.</summary>
internal sealed class GameList(IReadOnlySet<string> windowsList, IReadOnlyList<GameFolder> folders)
{
    public IReadOnlySet<string> WindowsList => windowsList;

    public IReadOnlyList<GameFolder> Folders => folders;

    public bool Contains(string executablePath) =>
        windowsList.Contains(executablePath)
        || folders.Any(folder => executablePath.StartsWith(folder.Path, StringComparison.OrdinalIgnoreCase));

    public string? NameOf(string executablePath) => folders
        .Where(folder => folder.Name is not null && executablePath.StartsWith(folder.Path, StringComparison.OrdinalIgnoreCase))
        .MaxBy(folder => folder.Path.Length)?.Name;
}

/// <summary>Reads the lists of installed games. A source that is missing or broken gives nothing.</summary>
internal sealed partial class GameLibrary(IRegistry registry, string programData, IReadOnlyList<string> driveRoots)
{
    private const string Machine = @"HKLM\SOFTWARE\WOW6432Node\";
    private const string Uninstall = @"Microsoft\Windows\CurrentVersion\Uninstall";

    public GameList Load()
    {
        var windowsList = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var folders = new List<GameFolder>();
        Try(() => ReadWindowsList(windowsList));
        Try(() => ReadSteam(folders));
        Try(() => ReadEpic(folders));
        Try(() => ReadRegistryInstalls(folders, Machine + @"GOG.com\Games", "path", key => registry.GetString(key, "gameName")));
        Try(() => ReadRegistryInstalls(folders, Machine + @"Ubisoft\Launcher\Installs", "InstallDir", _ => null));
        Try(() => ReadRegistryInstalls(folders, Machine + "EA Games", "Install Dir", key => key[(key.LastIndexOf('\\') + 1)..]));
        Try(() => ReadUninstallEntries(folders, Machine + Uninstall));
        Try(() => ReadUninstallEntries(folders, @"HKLM\SOFTWARE\" + Uninstall));
        Try(() => ReadUninstallEntries(folders, @"HKCU\SOFTWARE\" + Uninstall));
        Try(() => ReadXbox(folders));
        return new GameList(windowsList, folders);
    }

    private static void Try(Action read)
    {
        try
        {
            read();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or SecurityException
            or JsonException or ArgumentException or InvalidOperationException)
        {
            // One unreadable store must not stop detection.
        }
    }

    private void ReadWindowsList(HashSet<string> paths)
    {
        const string Children = @"HKCU\System\GameConfigStore\Children";
        foreach (var child in registry.GetSubKeyNames(Children))
        {
            if (registry.GetString($@"{Children}\{child}", "MatchedExeFullPath") is { Length: > 0 } path)
            {
                paths.Add(Path.GetFullPath(path));
            }
        }
    }

    private void ReadSteam(List<GameFolder> folders)
    {
        var steam = registry.GetString(@"HKCU\Software\Valve\Steam", "SteamPath")
            ?? registry.GetString(Machine + @"Valve\Steam", "InstallPath");
        if (steam is null)
        {
            return;
        }

        var libraries = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { Path.GetFullPath(steam) };
        var index = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
        if (File.Exists(index))
        {
            foreach (var library in ReadVdfValues(File.ReadAllText(index), "path"))
            {
                libraries.Add(Path.GetFullPath(library));
            }
        }

        foreach (var library in libraries)
        {
            var apps = Path.Combine(library, "steamapps");
            var common = Path.Combine(apps, "common");
            if (!Directory.Exists(common))
            {
                continue;
            }

            Add(folders, common, null);
            foreach (var manifest in Directory.EnumerateFiles(apps, "appmanifest_*.acf"))
            {
                Try(() =>
                {
                    var text = File.ReadAllText(manifest);
                    if (ReadVdfValues(text, "installdir").FirstOrDefault() is { Length: > 0 } directory)
                    {
                        Add(folders, Path.Combine(common, directory), ReadVdfValues(text, "name").FirstOrDefault());
                    }
                });
            }
        }
    }

    /// <summary>All values of a key, at any depth, of Valve's text format.</summary>
    internal static IEnumerable<string> ReadVdfValues(string text, string key) => VdfPair().Matches(text)
        .Where(match => match.Groups[1].Value.Equals(key, StringComparison.OrdinalIgnoreCase))
        .Select(match => VdfEscape().Replace(match.Groups[2].Value, "$1"));

    [GeneratedRegex("""
        "((?:\\.|[^"\\])*)"[ \t]+"((?:\\.|[^"\\])*)"
        """)]
    private static partial Regex VdfPair();

    [GeneratedRegex(@"\\(.)")]
    private static partial Regex VdfEscape();

    private void ReadEpic(List<GameFolder> folders)
    {
        var manifests = Path.Combine(programData, "Epic", "EpicGamesLauncher", "Data", "Manifests");
        if (!Directory.Exists(manifests))
        {
            return;
        }

        foreach (var file in Directory.EnumerateFiles(manifests, "*.item"))
        {
            Try(() =>
            {
                using var manifest = JsonDocument.Parse(File.ReadAllBytes(file));
                var root = manifest.RootElement;
                // The launcher also installs engines and tools.
                if (root.TryGetProperty("AppCategories", out var categories)
                    && categories.EnumerateArray().Any(category => category.GetString() == "games")
                    && root.TryGetProperty("InstallLocation", out var location))
                {
                    Add(folders, location.GetString(), root.TryGetProperty("DisplayName", out var name) ? name.GetString() : null);
                }
            });
        }
    }

    private void ReadRegistryInstalls(List<GameFolder> folders, string root, string value, Func<string, string?> nameOf)
    {
        foreach (var subKey in registry.GetSubKeyNames(root))
        {
            var key = $@"{root}\{subKey}";
            Add(folders, registry.GetString(key, value), nameOf(key));
        }
    }

    // Riot, Battle.net and Roblox have no list of their own that is as simple as this.
    private void ReadUninstallEntries(List<GameFolder> folders, string root)
    {
        foreach (var subKey in registry.GetSubKeyNames(root))
        {
            var key = $@"{root}\{subKey}";
            var riot = subKey.StartsWith("Riot Game ", StringComparison.OrdinalIgnoreCase)
                && !subKey.StartsWith("Riot Game Riot_Client", StringComparison.OrdinalIgnoreCase);
            var roblox = subKey.Equals("roblox-player", StringComparison.OrdinalIgnoreCase);
            var uninstaller = registry.GetString(key, "UninstallString");
            var blizzard = uninstaller is not null
                && uninstaller.Contains("Blizzard Uninstaller", StringComparison.OrdinalIgnoreCase)
                && !uninstaller.Contains("--uid=battle.net", StringComparison.OrdinalIgnoreCase);
            if (riot || roblox || blizzard)
            {
                // Roblox's display name carries the user's name.
                Add(folders, registry.GetString(key, "InstallLocation"), roblox ? "Roblox" : registry.GetString(key, "DisplayName"));
            }
        }
    }

    // The Xbox app installs to this folder of whichever drive the user picked.
    private void ReadXbox(List<GameFolder> folders)
    {
        foreach (var drive in driveRoots)
        {
            var root = Path.Combine(drive, "XboxGames");
            if (!Directory.Exists(root))
            {
                continue;
            }

            foreach (var game in Directory.EnumerateDirectories(root))
            {
                Add(folders, game, Path.GetFileName(game));
            }
        }
    }

    private static void Add(List<GameFolder> folders, string? path, string? name)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path))
        {
            return;
        }

        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        // A whole drive would turn every program into a game.
        if (!full.Equals(Path.TrimEndingDirectorySeparator(Path.GetPathRoot(full)!), StringComparison.OrdinalIgnoreCase))
        {
            folders.Add(new GameFolder(full + Path.DirectorySeparatorChar, string.IsNullOrWhiteSpace(name) ? null : name.Trim()));
        }
    }
}
