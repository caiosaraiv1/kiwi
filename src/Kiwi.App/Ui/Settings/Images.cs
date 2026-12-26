using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace Kiwi.App.Ui.Settings;

internal static class Images
{
    public static Bitmap Symbol(int size)
    {
        var bitmap = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        var data = bitmap.LockBits(new Rectangle(0, 0, size, size), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        Marshal.Copy((int[])(object)KiwiArt.Symbol(size), 0, data.Scan0, size * size);
        bitmap.UnlockBits(data);
        return bitmap;
    }
}
