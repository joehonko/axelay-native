using Axelay.Assets.Pack;
using Axelay.Core.Stage;
using Microsoft.Xna.Framework;

namespace Axelay.Game;

/// <summary>
/// Paints the BG3 HUD (rows 0-3 of its map, picture lines 0-31) into a 256x32 layer: the map rows from the frame view's
/// <see cref="StageHud"/> through the pack's layout, tiles from the font sheet (2bpp: palette p uses colours 4p..4p+3, index 0
/// transparent). With priority the HUD is above everything, and on these lines only the backdrop is under it.
/// </summary>
public sealed class HudLayer
{
    public const int Width = 256, Lines = 32, Rows = Lines / 8;

    private readonly HudLayout _layout;
    private readonly byte[] _font;
    private readonly int _fontWidth;

    public Color[] Texels { get; } = new Color[Width * Lines];

    public HudLayer(Pack pack, HudFile file, HudLayout layout)
    {
        _layout = layout;
        var sheet = pack.ReadPng(file.Chr);
        _font = sheet.Indices ?? throw new InvalidDataException($"{file.Chr}: the HUD font must be an indexed sheet");
        _fontWidth = sheet.Width;
    }

    /// <summary>Paints <paramref name="hud"/> with the palette <paramref name="colours"/> (CGRAM order).</summary>
    public void Paint(StageHud hud, IReadOnlyList<Color> colours)
    {
        Array.Clear(Texels);
        var map = _layout.Build(hud, Rows);
        int tilesPerRow = _fontWidth / 8;
        for (int e = 0; e < map.Length; e++)
        {
            int entry = map[e], tile = entry & 0x3FF, palette = entry >> 10 & 7;
            bool flipX = (entry & 0x4000) != 0, flipY = (entry & 0x8000) != 0;
            int x0 = e % HudLayout.MapWidth * 8, y0 = e / HudLayout.MapWidth * 8;
            int sx = tile % tilesPerRow * 8, sy = tile / tilesPerRow * 8;
            if ((sy + 8) * _fontWidth > _font.Length) continue;
            for (int y = 0; y < 8; y++)
                for (int x = 0; x < 8; x++)
                {
                    int index = _font[(sy + (flipY ? 7 - y : y)) * _fontWidth + sx + (flipX ? 7 - x : x)] & 3;
                    if (index != 0) Texels[(y0 + y) * Width + x0 + x] = colours[palette * 4 + index];
                }
        }
    }
}
