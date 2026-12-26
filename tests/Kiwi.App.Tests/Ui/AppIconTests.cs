using System.Runtime.CompilerServices;
using Kiwi.App.Ui;

namespace Kiwi.App.Tests.Ui;

public class AppIconTests
{
    /// <summary>
    /// kiwi.ico is generated from the symbol drawn in KiwiArt. To write it again after changing the drawing,
    /// run this test with the environment variable KIWI_WRITE_ICON=1.
    /// </summary>
    [Fact]
    public void CommittedIconMatchesTheDrawing()
    {
        var path = Path.Combine(Path.GetDirectoryName(ThisFile())!, "..", "..", "..", "src", "Kiwi.App", "Ui", "kiwi.ico");
        using var drawn = new MemoryStream();
        // Without the 256px PNG, whose compressed bytes depend on the zlib of the runtime.
        KiwiArt.WriteAppIcon(drawn, largest: 64);

        if (Environment.GetEnvironmentVariable("KIWI_WRITE_ICON") == "1")
        {
            using var file = File.Create(path);
            KiwiArt.WriteAppIcon(file);
        }

        var committed = File.ReadAllBytes(path);
        var small = Images(drawn.ToArray());
        Assert.Equal(small, Images(committed).Take(small.Count));
    }

    [Fact]
    public void TrayIconsFillOnlyTheirShapes()
    {
        var waiting = KiwiArt.Tray(TrayState.Waiting, 16, lightTaskbar: true);

        Assert.Equal(0u, waiting[0]);
        Assert.Equal(0xFF1A1C16, waiting[8 * 16 + 8]);
    }

    private static List<byte[]> Images(byte[] icon) =>
        Enumerable.Range(0, BitConverter.ToInt16(icon, 4))
            .Select(i => 6 + 16 * i)
            .Select(entry => icon.AsSpan(BitConverter.ToInt32(icon, entry + 12), BitConverter.ToInt32(icon, entry + 8)).ToArray())
            .ToList();

    private static string ThisFile([CallerFilePath] string path = "") => path;
}
