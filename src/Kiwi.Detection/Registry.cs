using Microsoft.Win32;

namespace Kiwi.Detection;

/// <summary>Read-only registry access. Keys start with HKCU\ or HKLM\.</summary>
internal interface IRegistry
{
    IReadOnlyList<string> GetSubKeyNames(string key);

    string? GetString(string key, string name);
}

internal sealed class WindowsRegistry : IRegistry
{
    public IReadOnlyList<string> GetSubKeyNames(string key)
    {
        using var opened = Open(key);
        return opened?.GetSubKeyNames() ?? [];
    }

    public string? GetString(string key, string name)
    {
        using var opened = Open(key);
        return opened?.GetValue(name) as string;
    }

    private static RegistryKey? Open(string key)
    {
        var hive = key.StartsWith(@"HKCU\", StringComparison.Ordinal) ? Registry.CurrentUser : Registry.LocalMachine;
        return hive.OpenSubKey(key[5..]);
    }
}
