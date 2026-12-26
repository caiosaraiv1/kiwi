using System.Buffers.Binary;
using System.IO.Compression;

namespace Kiwi.App.Ui;

internal enum TrayState
{
    Waiting,
    Measuring,
    NotMeasuring,
}

/// <summary>
/// The Kiwi symbol and the tray icons of the design, rasterized here so that the tray needs no graphics
/// library. Pixels are straight-alpha 0xAARRGGBB, top row first, which is what Windows icons take.
/// </summary>
internal static class KiwiArt
{
    // Tokens claro.skin, claro.flesh, claro.core and claro.seed: the symbol is the same in both themes.
    private const uint Skin = 0xFF6E4A26;
    private const uint Flesh = 0xFF8DBB3A;
    private const uint Core = 0xFFF4F3D9;
    private const uint Seed = 0xFF1A1C16;

    private const int Samples = 8;

    /// <summary>The sizes of kiwi.ico. The largest one is stored as PNG, as Windows expects.</summary>
    private static readonly int[] AppIconSizes = [16, 20, 24, 32, 40, 48, 64, 256];

    public static uint[] Symbol(int size) => Render(size, 96, (x, y) =>
    {
        var dx = x - 48;
        var dy = y - 48;
        var radius = Math.Sqrt(dx * dx + dy * dy);
        if (radius > 48)
        {
            return 0;
        }

        if (radius > 42)
        {
            return Skin;
        }

        if (radius <= 16)
        {
            return Core;
        }

        // Six radial seeds: fold the point onto the one at the top.
        var turn = Math.Round(Math.Atan2(dx, -dy) / (Math.PI / 3)) * (Math.PI / 3);
        var across = (dx * Math.Cos(turn) + dy * Math.Sin(turn)) / 3.4;
        var along = (dy * Math.Cos(turn) - dx * Math.Sin(turn) + 26.4) / 5.6;
        return across * across + along * along <= 1 ? Seed : Flesh;
    });

    public static uint[] Tray(TrayState state, int size, bool lightTaskbar)
    {
        var ink = lightTaskbar ? 0xFF1A1C16 : 0xFFF1F3EA;
        var kiwi = lightTaskbar ? 0xFF46780F : 0xFFA9D25A;
        return Render(size, 16, state switch
        {
            // Ring with a center dot.
            TrayState.Waiting => (x, y) =>
            {
                var radius = Distance(x, y, 8, 8);
                return radius <= 2.5 || radius is >= 5.25 and <= 7 ? ink : 0;
            },
            // Disc with a dot cut out of its corner.
            TrayState.Measuring => (x, y) =>
                Distance(x, y, 12.5, 12.5) <= 3.5 ? ink
                : Distance(x, y, 12, 12) > 4.5 && Distance(x, y, 7, 7) <= 7 ? kiwi
                : 0,
            // Ring crossed by a diagonal.
            _ => (x, y) =>
            {
                var toDiagonal = DistanceToDiagonal(x, y);
                return toDiagonal <= 0.875 ? ink
                    : toDiagonal > 2.25 && Distance(x, y, 8, 8) is >= 5.25 and <= 7 ? ink
                    : 0;
            },
        });
    }

    /// <summary>Writes kiwi.ico, the icon of the executable and of the window.</summary>
    public static void WriteAppIcon(Stream output, int largest = 256)
    {
        var images = AppIconSizes.Where(size => size <= largest)
            .Select(size => size < 256 ? Bitmap(Symbol(size), size) : Png(Symbol(size), size))
            .ToArray();

        var writer = new BinaryWriter(output);
        writer.Write((short)0);
        writer.Write((short)1);
        writer.Write((short)images.Length);
        var offset = 6 + 16 * images.Length;
        for (var i = 0; i < images.Length; i++)
        {
            writer.Write((byte)AppIconSizes[i]);   // 256 is written as 0, as the format wants.
            writer.Write((byte)AppIconSizes[i]);
            writer.Write((short)0);
            writer.Write((short)1);
            writer.Write((short)32);
            writer.Write(images[i].Length);
            writer.Write(offset);
            offset += images[i].Length;
        }

        foreach (var image in images)
        {
            writer.Write(image);
        }
    }

    private static double Distance(double x, double y, double cx, double cy) =>
        Math.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));

    // The segment from (1.5, 14.5) to (14.5, 1.5), with round ends.
    private static double DistanceToDiagonal(double x, double y)
    {
        var t = Math.Clamp((x - y + 13) / 26, 0, 1);
        return Distance(x, y, 1.5 + 13 * t, 14.5 - 13 * t);
    }

    /// <param name="units">Side of the square the shape is described in.</param>
    /// <param name="at">Color of a point, or 0 for none.</param>
    private static uint[] Render(int size, double units, Func<double, double, uint> at)
    {
        var pixels = new uint[size * size];
        var step = units / size / Samples;
        for (var row = 0; row < size; row++)
        {
            for (var column = 0; column < size; column++)
            {
                uint a = 0, r = 0, g = 0, b = 0;
                for (var sy = 0; sy < Samples; sy++)
                {
                    for (var sx = 0; sx < Samples; sx++)
                    {
                        var color = at((column * Samples + sx + 0.5) * step, (row * Samples + sy + 0.5) * step);
                        if (color == 0)
                        {
                            continue;
                        }

                        a++;
                        r += (color >> 16) & 0xFF;
                        g += (color >> 8) & 0xFF;
                        b += color & 0xFF;
                    }
                }

                if (a > 0)
                {
                    var alpha = a * 255 / (Samples * Samples);
                    pixels[row * size + column] = alpha << 24 | (r / a) << 16 | (g / a) << 8 | b / a;
                }
            }
        }

        return pixels;
    }

    private static byte[] Bitmap(uint[] pixels, int size)
    {
        // An icon image: a bitmap header with twice the height, the pixels bottom up, then an empty mask.
        var maskStride = (size + 31) / 32 * 4;
        var data = new byte[40 + pixels.Length * 4 + maskStride * size];
        var span = data.AsSpan();
        BinaryPrimitives.WriteInt32LittleEndian(span, 40);
        BinaryPrimitives.WriteInt32LittleEndian(span[4..], size);
        BinaryPrimitives.WriteInt32LittleEndian(span[8..], size * 2);
        BinaryPrimitives.WriteInt16LittleEndian(span[12..], 1);
        BinaryPrimitives.WriteInt16LittleEndian(span[14..], 32);
        for (var row = 0; row < size; row++)
        {
            for (var column = 0; column < size; column++)
            {
                var at = 40 + ((size - 1 - row) * size + column) * 4;
                BinaryPrimitives.WriteUInt32LittleEndian(span[at..], pixels[row * size + column]);
            }
        }

        return data;
    }

    private static byte[] Png(uint[] pixels, int size)
    {
        var raw = new byte[size * (1 + size * 4)];
        for (var row = 0; row < size; row++)
        {
            for (var column = 0; column < size; column++)
            {
                var color = pixels[row * size + column];
                var at = row * (1 + size * 4) + 1 + column * 4;
                BinaryPrimitives.WriteUInt32BigEndian(raw.AsSpan(at), color << 8 | color >> 24);
            }
        }

        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.SmallestSize, leaveOpen: true))
        {
            zlib.Write(raw);
        }

        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, size);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), size);
        header[8] = 8;   // Bits per channel.
        header[9] = 6;   // RGBA.

        using var png = new MemoryStream();
        png.Write([0x89, (byte)'P', (byte)'N', (byte)'G', 13, 10, 26, 10]);
        Chunk(png, "IHDR"u8, header);
        Chunk(png, "IDAT"u8, compressed.ToArray());
        Chunk(png, "IEND"u8, []);
        return png.ToArray();
    }

    private static void Chunk(Stream png, ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
    {
        Span<byte> number = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
        png.Write(number);
        png.Write(type);
        png.Write(data);
        BinaryPrimitives.WriteUInt32BigEndian(number, ~Crc(Crc(uint.MaxValue, type), data));
        png.Write(number);
    }

    private static uint Crc(uint crc, ReadOnlySpan<byte> data)
    {
        foreach (var value in data)
        {
            crc ^= value;
            for (var bit = 0; bit < 8; bit++)
            {
                crc = (crc & 1) != 0 ? 0xEDB88320 ^ (crc >> 1) : crc >> 1;
            }
        }

        return crc;
    }
}
