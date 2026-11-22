namespace Axelay.Assets.Png;

/// <summary>
/// A decoded or to-be-written PNG: either indexed (one byte per pixel into a palette, entries 0xAARRGGBB) or true colour
/// (0xAARRGGBB per pixel). Pack images use indexed for sprite frames and sheets, true colour for tilesets and screens.
/// </summary>
public sealed class PngImage
{
    public int Width { get; }
    public int Height { get; }

    /// <summary>Indexed images: palette index per pixel, row by row.</summary>
    public byte[]? Indices { get; }
    /// <summary>Indexed images: palette entries as 0xAARRGGBB.</summary>
    public int[]? Palette { get; }
    /// <summary>True colour images: 0xAARRGGBB per pixel, row by row.</summary>
    public int[]? Argb { get; }

    /// <summary>tEXt chunks (keyword to text), written before the image data.</summary>
    public Dictionary<string, string> Text { get; } = [];

    public bool IsIndexed => Indices != null;

    private PngImage(int width, int height, byte[]? indices, int[]? palette, int[]? argb)
    {
        if (width <= 0 || height <= 0) throw new ArgumentException("An image needs a positive size.");
        Width = width;
        Height = height;
        Indices = indices;
        Palette = palette;
        Argb = argb;
    }

    public static PngImage CreateIndexed(int width, int height, byte[] indices, int[] palette)
    {
        if (indices.Length != width * height) throw new ArgumentException("Pixel count does not match size.");
        if (palette.Length is < 1 or > 256) throw new ArgumentException("A PNG palette holds 1-256 entries.");
        foreach (byte i in indices)
            if (i >= palette.Length) throw new ArgumentException($"Pixel index {i} is outside the {palette.Length}-entry palette.");
        return new PngImage(width, height, indices, palette, null);
    }

    public static PngImage CreateArgb(int width, int height, int[] argb)
    {
        if (argb.Length != width * height) throw new ArgumentException("Pixel count does not match size.");
        return new PngImage(width, height, null, null, argb);
    }

    /// <summary>The colour of a pixel as 0xAARRGGBB, whatever the image type.</summary>
    public int ColorAt(int x, int y) => IsIndexed ? Palette![Indices![y * Width + x]] : Argb![y * Width + x];
}
