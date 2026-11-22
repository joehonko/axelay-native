using Axelay.Assets.Pack;
using Axelay.Assets.Png;

namespace Axelay.PackView;

/// <summary>Preview pictures drawn from a pack alone (no ROM): whole stage layers, metatile sets, sprite frames.</summary>
public static class Previews
{
    private const int Background = unchecked((int)0xFF202020);

    public static int[] PaletteArgb(PaletteFile palette) =>
        palette.Colours.Select(c => unchecked((int)0xFF000000) | System.Convert.ToInt32(c[1..], 16)).ToArray();

    /// <summary>A whole map layer, row 0 at the top (a top-view stage runs from the bottom up, a side-view stage from left to right); colour 0 shows the backdrop.</summary>
    public static PngImage Layer(Pack pack, string stageName, StageLayerInfo layer, TileLoadInfo? load = null)
    {
        var stage = pack.Stage(stageName);
        var grid = pack.Layer(stageName, layer);
        var chr = pack.ReadPng(stage.Chr[layer.Chr].File);
        if (load != null) chr = WithLoad(chr, pack.ReadPng(stage.Chr[load.Chr].File), load);
        var colours = PaletteArgb(pack.ReadJson<PaletteFile>(stage.Palette));
        int w = grid.WidthInTiles * 8, h = grid.HeightInTiles * 8;
        var image = new int[w * h];
        for (int ty = 0; ty < grid.HeightInTiles; ty++)
            for (int tx = 0; tx < grid.WidthInTiles; tx++)
            {
                int e = grid.EntryAt(tx, ty), tile = e & 0x3FF, pal = (e >> 10) & 7;
                bool fx = (e & 0x4000) != 0, fy = (e & 0x8000) != 0;
                for (int y = 0; y < 8; y++)
                    for (int x = 0; x < 8; x++)
                    {
                        int sx = (tile % 16) * 8 + (fx ? 7 - x : x), sy = (tile / 16) * 8 + (fy ? 7 - y : y);
                        int v = sy < chr.Height ? chr.Indices![sy * chr.Width + sx] : 0;
                        image[(ty * 8 + y) * w + tx * 8 + x] = v == 0 ? colours[0] : colours[pal * 16 + v];
                    }
            }
        return PngImage.CreateArgb(w, h, image);
    }

    /// <summary>One BG pixel: the colour index (0 = transparent) of a tile of a sheet at (x, y) within the tile, flips applied.</summary>
    internal static int TilePixel(PngImage chr, int tile, bool flipX, bool flipY, int x, int y)
    {
        int sx = (tile % 16) * 8 + (flipX ? 7 - x : x), sy = (tile / 16) * 8 + (flipY ? 7 - y : y);
        return sy < chr.Height ? chr.Indices![sy * chr.Width + sx] : 0;
    }

    /// <summary>The stage's fixed BG3 picture (bg3.json) as a 256 x 256 BG3 map with the HUD rows left empty; colour 0 shows the backdrop.</summary>
    public static PngImage Bg3(Pack pack, string stageName)
    {
        var stage = pack.Stage(stageName);
        var colours = PaletteArgb(pack.ReadJson<PaletteFile>(stage.Palette));
        int h = (pack.Bg3(stageName, stage)?.MapRows ?? 32) * 8;
        var image = Enumerable.Repeat(colours[0], 256 * h).ToArray();
        DrawBg3(pack, stage, stageName, colours, image, 256, h, 0, 0);
        return PngImage.CreateArgb(256, h, image);
    }

    /// <summary>
    /// A screen of a stage (256 x 224, the original's size) as the layers draw it from the pack: backdrop, BG3 (bg3.json, one
    /// scroll for all lines), then BG2 and BG1 in BG mode 1 order by their tiles' priority bit (no sprites, no per-line effects).
    /// Positions are pixels into the pack's layer pictures (column 0 = the left of the map); vertical positions wrap at the
    /// layer's height, horizontal ones outside the map draw nothing on a side-view stage and wrap on a top-view stage (its 16-metatile rows fill the 64-tile tilemap, M5 step 12b). <paramref name="loads"/>: BG tile loads in effect, applied in order;
    /// <paramref name="colours"/>: the 256 colours (ARGB) to draw with instead of the stage palette.
    /// </summary>
    public static PngImage Screen(Pack pack, string stageName, int bg1X, int bg1Y, int bg2X, int bg2Y, int bg3X = 0, int bg3Y = 0,
        IEnumerable<TileLoadInfo>? loads = null, int[]? colours = null)
    {
        const int W = 256, H = 224;
        var stage = pack.Stage(stageName);
        colours ??= PaletteArgb(pack.ReadJson<PaletteFile>(stage.Palette));
        var image = Enumerable.Repeat(colours[0], W * H).ToArray();
        DrawBg3(pack, stage, stageName, colours, image, W, H, bg3X, bg3Y);
        // mode 1 order, back to front: BG2 low priority, BG1 low, BG2 high, BG1 high (priority = entry bit 13)
        var applied = (loads ?? []).Where(l => l.Target == TileLoadInfo.Bg).ToList();
        bool wrapX = stage.View != StageFile.Side;
        foreach (var (layer, sx, sy, priority) in new[] { (stage.Layers[1], bg2X, bg2Y, 0), (stage.Layers[0], bg1X, bg1Y, 0),
                     (stage.Layers[1], bg2X, bg2Y, 1), (stage.Layers[0], bg1X, bg1Y, 1) })
        {
            var grid = pack.Layer(stageName, layer);
            var chr = pack.ReadPng(stage.Chr[layer.Chr].File);
            foreach (var load in applied) chr = WithLoad(chr, pack.ReadPng(stage.Chr[load.Chr].File), load);
            int lw = grid.WidthInTiles * 8, lh = grid.HeightInTiles * 8;
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    int lx = wrapX ? ((sx + x) % lw + lw) % lw : sx + x, ly = ((sy + y) % lh + lh) % lh;
                    if (lx < 0 || lx >= lw) continue;
                    int e = grid.EntryAt(lx / 8, ly / 8);
                    if ((e >> 13 & 1) != priority) continue;
                    int v = TilePixel(chr, e & 0x3FF, (e & 0x4000) != 0, (e & 0x8000) != 0, lx % 8, ly % 8);
                    if (v != 0) image[y * W + x] = colours[((e >> 10) & 7) * 16 + v];
                }
        }
        return PngImage.CreateArgb(W, H, image);
    }

    private static void DrawBg3(Pack pack, StageFile stage, string stageName, int[] colours, int[] image, int w, int h, int scrollX, int scrollY)
    {
        if (pack.Bg3(stageName, stage) is not { } bg3) return;
        var font = pack.ReadPng(pack.Hud()!.Chr);
        var own = pack.ReadPng(stage.Chr[bg3.Chr].File);
        int mapH = (bg3.MapRows ?? 32) * 8;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int mx = ((scrollX + x) % 256 + 256) % 256, my = ((scrollY + y) % mapH + mapH) % mapH;
                int row = my / 8 - bg3.FirstRow, column = mx / 8;
                if (row < 0 || row >= bg3.Rows || column >= bg3.Columns) continue;
                int e = bg3.Entries[row * bg3.Columns + column], tile = e & 0x3FF;
                var (chr, t) = tile >= bg3.FirstTile ? (own, tile - bg3.FirstTile) : (font, tile);
                int v = TilePixel(chr, t, (e & 0x4000) != 0, (e & 0x8000) != 0, mx % 8, my % 8);
                if (v != 0) image[y * w + x] = colours[((e >> 10) & 7) * 4 + v];
            }
    }

    /// <summary>A copy of a BG tile sheet with a stage.json tile load applied (tiles firstTile.. replaced by the load's sheet).</summary>
    public static PngImage WithLoad(PngImage chr, PngImage sheet, TileLoadInfo load)
    {
        int tiles = Math.Max(chr.Height / 8 * 16, load.FirstTile + load.TileCount);
        int width = 16 * 8, rows = (tiles + 15) / 16 * 8;
        var indices = new byte[width * rows];
        void Put(PngImage from, int fromTile, int toTile)
        {
            for (int y = 0; y < 8; y++)
                for (int x = 0; x < 8; x++)
                    indices[(toTile / 16 * 8 + y) * width + toTile % 16 * 8 + x] = from.Indices![(fromTile / 16 * 8 + y) * from.Width + fromTile % 16 * 8 + x];
        }
        for (int t = 0; t < chr.Height / 8 * 16; t++) Put(chr, t, t);
        for (int i = 0; i < load.TileCount; i++) Put(sheet, i, load.FirstTile + i);
        return PngImage.CreateIndexed(width, rows, indices, chr.Palette!);
    }

    /// <summary>All frame images of frames.json side by side (scaled), in definition order; definitions without an image are left empty.</summary>
    public static PngImage Frames(Pack pack, int scale = 3)
    {
        var defs = pack.ReadJson<FramesFile>("frames.json").Definitions;
        int cell = 64, columns = 8, rows = (defs.Count + columns - 1) / columns;
        int w = columns * cell * scale, h = rows * cell * scale;
        var image = Enumerable.Repeat(Background, w * h).ToArray();
        for (int i = 0; i < defs.Count; i++)
        {
            if (defs[i].Frame is not { } frame) continue;
            var png = pack.ReadPng(frame.File);
            for (int y = 0; y < Math.Min(png.Height, cell); y++)
                for (int x = 0; x < Math.Min(png.Width, cell); x++)
                {
                    int c = png.ColorAt(x, y);
                    if ((c >>> 24) == 0) continue;
                    for (int dy = 0; dy < scale; dy++)
                        for (int dx = 0; dx < scale; dx++)
                            image[(((i / columns) * cell + y) * scale + dy) * w + ((i % columns) * cell + x) * scale + dx] = c;
                }
        }
        return PngImage.CreateArgb(w, h, image);
    }
}
