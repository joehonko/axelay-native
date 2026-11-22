using Axelay.Assets.Pack;
using Axelay.Assets.Png;

namespace Axelay.PackView;

/// <summary>M6 step 2: a menu screen (screens/&lt;name&gt;/screen.json) drawn from the pack: its layers with the set-up's texts and entries.</summary>
public static class MenuScreenPreview
{
    /// <summary>The layers' entries with the screen's texts and single entries written over them (by VRAM word).</summary>
    public static Dictionary<string, int[]> Maps(Pack pack, ScreenFile screen) => ScreenMaps.Build(pack, screen);

    /// <summary>The 256 x 224 picture: the main-screen layers in mode 1's order with BG3's high priority on top (no sprites),
    /// each layer scrolled by its (x, y); colour 0 shows the backdrop (colour 0 of the palette).</summary>
    public static PngImage Draw(Pack pack, string name, IReadOnlyDictionary<string, (int X, int Y)>? scroll = null)
    {
        var screen = pack.Screen(name);
        var colours = Previews.PaletteArgb(pack.ReadJson<PaletteFile>(screen.Palette));
        var maps = Maps(pack, screen);
        const int w = 256, h = 224;
        var image = Enumerable.Repeat(colours[0], w * h).ToArray();
        var order = new[] { ("bg3", false), ("bg2", false), ("bg1", false), ("bg2", true), ("bg1", true), ("bg3", true) };
        foreach (var (layerName, high) in order)
        {
            int bit = layerName switch { "bg1" => 1, "bg2" => 2, _ => 4 };
            var layer = screen.Layers.FirstOrDefault(l => l.Name == layerName);
            if (layer == null || (screen.MainLayers & bit) == 0) continue;
            var sheet = screen.Chr[layer.Chr];
            var chr = pack.ReadPng(sheet.File);
            int colourShift = sheet.BitsPerPixel == 2 ? 2 : 4;
            var (sx, sy) = scroll != null && scroll.TryGetValue(layerName, out var s) ? s : (0, 0);
            var map = maps[layerName];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int mx = ((x + sx) % (layer.Columns * 8) + layer.Columns * 8) % (layer.Columns * 8);
                    int my = ((y + sy) % (layer.Rows * 8) + layer.Rows * 8) % (layer.Rows * 8);
                    int e = map[my / 8 * layer.Columns + mx / 8];
                    if (((e & 0x2000) != 0) != high) continue;
                    int tile = (e & 0x3FF) + layer.TileOffset;
                    if (tile >= sheet.TileCount) continue;
                    int v = Previews.TilePixel(chr, tile, (e & 0x4000) != 0, (e & 0x8000) != 0, mx % 8, my % 8);
                    if (v != 0) image[y * w + x] = colours[(((e >> 10) & 7) << colourShift) + v];
                }
        }
        return PngImage.CreateArgb(w, h, image);
    }
}
