namespace Kiwi.App.Monitoring;

/// <summary>Unexpected errors, in a small file. Never throws.</summary>
internal sealed class ErrorLog(string path)
{
    private const long MaxBytes = 64 * 1024;

    private readonly Lock _lock = new();

    public void Write(string context, Exception error)
    {
        lock (_lock)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                // One older file is kept, so the two together stay bounded.
                if (new FileInfo(path) is { Exists: true, Length: > MaxBytes }) File.Move(path, path + ".old", true);
                File.AppendAllText(path, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {context}: {error}{Environment.NewLine}");
            }
            catch (Exception)
            {
                // Nowhere left to tell.
            }
        }
    }
}
