namespace Axelay.RomTools;

/// <summary>SNES planar tile formats: an 8x8 tile as 64 colour indices, row by row.</summary>
public static class Tiles
{
    public const int Bytes4bpp = 32;
    public const int Bytes2bpp = 16;
    public const int BytesMode7 = 64;

    /// <summary>Mode 7 (256 colours): one byte per pixel, row by row (the high bytes of VRAM words 0-$3FFF, 64 per tile).</summary>
    public static byte[] DecodeMode7(ReadOnlySpan<byte> data, int offset) => data.Slice(offset, BytesMode7).ToArray();

    /// <summary>4 bits per pixel (16 colours): bit planes 0/1 interleaved per row in bytes 0-15, planes 2/3 in bytes 16-31.</summary>
    public static byte[] Decode4bpp(ReadOnlySpan<byte> data, int offset)
    {
        var pixels = new byte[64];
        for (int y = 0; y < 8; y++)
        {
            byte p0 = data[offset + y * 2], p1 = data[offset + y * 2 + 1];
            byte p2 = data[offset + 16 + y * 2], p3 = data[offset + 17 + y * 2];
            for (int x = 0; x < 8; x++)
            {
                int bit = 7 - x;
                pixels[y * 8 + x] = (byte)(((p0 >> bit) & 1) | ((p1 >> bit) & 1) << 1 | ((p2 >> bit) & 1) << 2 | ((p3 >> bit) & 1) << 3);
            }
        }
        return pixels;
    }

    /// <summary>2 bits per pixel (4 colours): bit planes 0/1 interleaved per row.</summary>
    public static byte[] Decode2bpp(ReadOnlySpan<byte> data, int offset)
    {
        var pixels = new byte[64];
        for (int y = 0; y < 8; y++)
        {
            byte p0 = data[offset + y * 2], p1 = data[offset + y * 2 + 1];
            for (int x = 0; x < 8; x++)
            {
                int bit = 7 - x;
                pixels[y * 8 + x] = (byte)(((p0 >> bit) & 1) | ((p1 >> bit) & 1) << 1);
            }
        }
        return pixels;
    }
}

/// <summary>SNES colour: 15 bits, 0bbbbbgggggrrrrr.</summary>
public static class Bgr555
{
    /// <summary>8-bit channels, each 5-bit value expanded as (v &lt;&lt; 3) | (v &gt;&gt; 2) so 31 maps to 255.</summary>
    public static (byte R, byte G, byte B) ToRgb(int colour)
    {
        static byte Expand(int v) => (byte)((v << 3) | (v >> 2));
        return (Expand(colour & 31), Expand((colour >> 5) & 31), Expand((colour >> 10) & 31));
    }

    public static string ToHex(int colour)
    {
        var (r, g, b) = ToRgb(colour);
        return $"#{r:X2}{g:X2}{b:X2}";
    }
}
