using System.IO.Compression;
using System.Text;

namespace Axelay.Assets.Png;

/// <summary>
/// PNG reader and writer for what packs need. Writes 8-bit indexed (PLTE + tRNS) or 8-bit RGBA, filter 0. Reads
/// indexed images of 1, 2, 4 or 8 bits and 8-bit RGB / RGBA, with all five row filters, tRNS for indexed, and tEXt;
/// anything else (16-bit, greyscale, interlaced) is refused with a message, as art tools can be told to export plainly.
/// </summary>
public static class PngCodec
{
    private static readonly byte[] Signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>Largest picture read (8192 x 4096): far above any pack sheet, and the size arithmetic stays inside an int.</summary>
    public const int MaxPixels = 1 << 25;

    public static void Save(string path, PngImage image) => File.WriteAllBytes(path, Encode(image));

    public static PngImage Load(string path) => Decode(File.ReadAllBytes(path));

    public static byte[] Encode(PngImage image)
    {
        int w = image.Width, h = image.Height;
        int bytesPerPixel = image.IsIndexed ? 1 : 4;
        var raw = new byte[h * (1 + w * bytesPerPixel)];
        int o = 0;
        for (int y = 0; y < h; y++)
        {
            raw[o++] = 0;   // filter: none
            for (int x = 0; x < w; x++)
            {
                if (image.IsIndexed) raw[o++] = image.Indices![y * w + x];
                else
                {
                    int c = image.Argb![y * w + x];
                    raw[o++] = (byte)(c >> 16);
                    raw[o++] = (byte)(c >> 8);
                    raw[o++] = (byte)c;
                    raw[o++] = (byte)(c >> 24);
                }
            }
        }

        using var ms = new MemoryStream();
        ms.Write(Signature);
        var header = new byte[13];
        BigEndian(header, 0, w);
        BigEndian(header, 4, h);
        header[8] = 8;
        header[9] = (byte)(image.IsIndexed ? 3 : 6);
        WriteChunk(ms, "IHDR", header);
        if (image.IsIndexed)
        {
            var pal = image.Palette!;
            var plte = new byte[pal.Length * 3];
            for (int i = 0; i < pal.Length; i++)
            {
                plte[i * 3] = (byte)(pal[i] >> 16);
                plte[i * 3 + 1] = (byte)(pal[i] >> 8);
                plte[i * 3 + 2] = (byte)pal[i];
            }
            WriteChunk(ms, "PLTE", plte);
            int last = -1;   // tRNS only needs to reach the last entry that is not fully opaque
            for (int i = 0; i < pal.Length; i++) if ((byte)(pal[i] >> 24) != 0xFF) last = i;
            if (last >= 0)
            {
                var trns = new byte[last + 1];
                for (int i = 0; i <= last; i++) trns[i] = (byte)(pal[i] >> 24);
                WriteChunk(ms, "tRNS", trns);
            }
        }
        foreach (var (key, value) in image.Text)
            WriteChunk(ms, "tEXt", [.. Encoding.Latin1.GetBytes(key), 0, .. Encoding.Latin1.GetBytes(value)]);
        WriteChunk(ms, "IDAT", Deflate(raw));
        WriteChunk(ms, "IEND", []);
        return ms.ToArray();
    }

    public static PngImage Decode(ReadOnlySpan<byte> data)
    {
        if (data.Length < 8 || !data[..8].SequenceEqual(Signature)) throw new FormatException("Not a PNG file.");
        int pos = 8;
        int width = 0, height = 0, bitDepth = 0, colorType = -1;
        int[]? palette = null;
        byte[]? transparency = null;
        var text = new Dictionary<string, string>();
        using var idat = new MemoryStream();
        bool seenEnd = false;
        while (pos + 12 <= data.Length && !seenEnd)
        {
            int length = ReadBigEndian(data, pos);
            if (length < 0 || pos + 12 + length > data.Length) throw new FormatException("PNG chunk runs past the end of the file.");
            string type = Encoding.ASCII.GetString(data.Slice(pos + 4, 4));
            var body = data.Slice(pos + 8, length);
            uint expected = (uint)ReadBigEndian(data, pos + 8 + length);
            if (Crc32.Compute(data.Slice(pos + 4, 4 + length)) != expected) throw new FormatException($"PNG chunk {type} has a bad checksum.");
            switch (type)
            {
                case "IHDR":
                    if (length != 13) throw new FormatException("Bad IHDR.");
                    width = ReadBigEndian(body, 0);
                    height = ReadBigEndian(body, 4);
                    bitDepth = body[8];
                    colorType = body[9];
                    if (body[12] != 0) throw new NotSupportedException("Interlaced PNG files are not supported; export without interlacing.");
                    break;
                case "PLTE":
                    palette = new int[length / 3];
                    for (int i = 0; i < palette.Length; i++)
                        palette[i] = unchecked((int)0xFF000000) | (body[i * 3] << 16) | (body[i * 3 + 1] << 8) | body[i * 3 + 2];
                    break;
                case "tRNS":
                    transparency = body.ToArray();
                    break;
                case "tEXt":
                    int zero = body.IndexOf((byte)0);
                    if (zero > 0) text[Encoding.Latin1.GetString(body[..zero])] = Encoding.Latin1.GetString(body[(zero + 1)..]);
                    break;
                case "IDAT":
                    idat.Write(body);
                    break;
                case "IEND":
                    seenEnd = true;
                    break;
            }
            pos += 12 + length;
        }
        if (colorType < 0) throw new FormatException("PNG has no IHDR.");
        if (width <= 0 || height <= 0) throw new FormatException("PNG has no size.");
        if ((long)width * height > MaxPixels) throw new FormatException($"PNG of {width} x {height} pixels is too large.");

        int channels = colorType switch
        {
            3 => 1,
            2 => 3,
            6 => 4,
            _ => throw new NotSupportedException($"PNG colour type {colorType} is not supported; use indexed, RGB or RGBA."),
        };
        if (colorType == 3 ? bitDepth is not (1 or 2 or 4 or 8) : bitDepth != 8)
            throw new NotSupportedException($"PNG bit depth {bitDepth} is not supported for colour type {colorType}.");
        int bitsPerPixel = channels * bitDepth;
        int stride = (width * bitsPerPixel + 7) / 8;
        int bpp = Math.Max(1, bitsPerPixel / 8);

        idat.Position = 0;
        var raw = new byte[height * (1 + stride)];
        using (var z = new ZLibStream(idat, CompressionMode.Decompress))
        {
            int read = 0;
            while (read < raw.Length)
            {
                int n = z.Read(raw, read, raw.Length - read);
                if (n == 0) throw new FormatException("PNG image data ends early.");
                read += n;
            }
        }

        var rows = new byte[height * stride];
        var zeroRow = new byte[stride];
        for (int y = 0; y < height; y++)
        {
            int filter = raw[y * (1 + stride)];
            var src = raw.AsSpan(y * (1 + stride) + 1, stride);
            var dst = rows.AsSpan(y * stride, stride);
            ReadOnlySpan<byte> prev = y > 0 ? rows.AsSpan((y - 1) * stride, stride) : zeroRow;
            for (int i = 0; i < stride; i++)
            {
                int a = i >= bpp ? dst[i - bpp] : 0, b = prev[i], c = i >= bpp ? prev[i - bpp] : 0;
                dst[i] = (byte)(src[i] + filter switch
                {
                    0 => 0,
                    1 => a,
                    2 => b,
                    3 => (a + b) / 2,
                    4 => Paeth(a, b, c),
                    _ => throw new FormatException($"Unknown PNG row filter {filter}."),
                });
            }
        }

        PngImage image;
        if (colorType == 3)
        {
            if (palette == null) throw new FormatException("Indexed PNG has no palette.");
            if (transparency != null)
                for (int i = 0; i < Math.Min(transparency.Length, palette.Length); i++)
                    palette[i] = (palette[i] & 0x00FFFFFF) | (transparency[i] << 24);
            var indices = new byte[width * height];
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    int bit = x * bitDepth;
                    int v = (rows[y * stride + bit / 8] >> (8 - bitDepth - bit % 8)) & ((1 << bitDepth) - 1);
                    indices[y * width + x] = (byte)v;
                }
            image = PngImage.CreateIndexed(width, height, indices, palette);
        }
        else
        {
            var argb = new int[width * height];
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    int o = y * stride + x * channels;
                    int alpha = channels == 4 ? rows[o + 3] : 0xFF;
                    argb[y * width + x] = (alpha << 24) | (rows[o] << 16) | (rows[o + 1] << 8) | rows[o + 2];
                }
            image = PngImage.CreateArgb(width, height, argb);
        }
        foreach (var (k, v) in text) image.Text[k] = v;
        return image;
    }

    private static int Paeth(int a, int b, int c)
    {
        int p = a + b - c, pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
        return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
    }

    private static byte[] Deflate(byte[] data)
    {
        using var ms = new MemoryStream();
        using (var z = new ZLibStream(ms, CompressionLevel.Optimal, leaveOpen: true)) z.Write(data);
        return ms.ToArray();
    }

    private static void WriteChunk(Stream s, string type, byte[] data)
    {
        var length = new byte[4];
        BigEndian(length, 0, data.Length);
        s.Write(length);
        var body = new byte[4 + data.Length];
        for (int i = 0; i < 4; i++) body[i] = (byte)type[i];
        data.CopyTo(body, 4);
        s.Write(body);
        var crc = new byte[4];
        BigEndian(crc, 0, (int)Crc32.Compute(body));
        s.Write(crc);
    }

    private static void BigEndian(byte[] buffer, int offset, int value)
    {
        buffer[offset] = (byte)(value >> 24);
        buffer[offset + 1] = (byte)(value >> 16);
        buffer[offset + 2] = (byte)(value >> 8);
        buffer[offset + 3] = (byte)value;
    }

    private static int ReadBigEndian(ReadOnlySpan<byte> data, int offset) =>
        (data[offset] << 24) | (data[offset + 1] << 16) | (data[offset + 2] << 8) | data[offset + 3];
}
