using Axelay.Assets.Pack;
using Axelay.Assets.Png;
using Axelay.Core.Enemies;
using Axelay.Core.Stage;

namespace Axelay.PackView;

/// <summary>
/// A side-view stage's screen (256 x 224) drawn from the pack and a frame view (M5 step 3; docs/stage2-findings.md section 9):
/// BG3 (the starfield's per-line scrolls), BG2 with its vertical scroll and the gradient added, BG1 with its band (mode 2: no BG3,
/// the HUD rows of the tilemap blank, per-column vertical offsets). Layer order as BG mode 1 with BG3's high-priority tiles on top.
/// Hardware rules used: screen line L shows layer line V + 1 + L; a layer's map x = scroll + scroll.json `mapXOffset` - 512 (the
/// tilemap holds the newest map columns); mode 2's offsets apply to screen tile columns 1-32 and replace BG1's vertical scroll.
/// With <see cref="SideViewFrame.Mode7"/> (stage 2's boss, M5 step 8d) lines from its split (48 or 24) to 199 show only BG1 in mode 7 (<see cref="Mode7Pixel"/>).
/// No sprites and no HUD text (the game's own layers).
/// </summary>
public static class SideViewScreen
{
    private const int W = 256, H = 224;

    public static PngImage Draw(Pack pack, string stageName, SideViewFrame frame, IEnumerable<TileLoadInfo>? loads = null, int[]? colours = null)
    {
        var stage = pack.Stage(stageName);
        var scroll = pack.SideScroll(stageName, stage) ?? throw new InvalidDataException($"{stageName}: no side-view scroll.json");
        colours ??= Previews.PaletteArgb(pack.ReadJson<PaletteFile>(stage.Palette));
        var applied = (loads ?? []).Where(l => l.Target == TileLoadInfo.Bg).ToList();
        PngImage Chr(StageLayerInfo layer)
        {
            var chr = pack.ReadPng(stage.Chr[layer.Chr].File);
            foreach (var load in applied) chr = Previews.WithLoad(chr, pack.ReadPng(stage.Chr[load.Chr].File), load);
            return chr;
        }
        var bg1 = (Grid: pack.Layer(stageName, stage.Layers[0]), Chr: Chr(stage.Layers[0]));
        var bg2 = (Grid: pack.Layer(stageName, stage.Layers[1]), Chr: Chr(stage.Layers[1]));
        var bg3 = pack.Bg3(stageName, stage);
        var font = pack.ReadPng(pack.Hud()!.Chr);
        var own = bg3 == null ? null : pack.ReadPng(stage.Chr[bg3.Chr].File);
        int gradientLayer = stage.Layers.FindIndex(l => l.Name == scroll.GradientLayer);
        var mode7 = frame.Mode7;
        var bossTiles = mode7 != null && stage.Chr.TryGetValue(Mode7Sheet, out var sheet) ? pack.ReadPng(sheet.File) : null;
        var water = frame.Water;   // stage 4: tilemaps 512 high, BG3 alone on the main screen, added onto the cave
        int mapHeight = water != null ? 512 : 256;

        var image = new int[W * H];
        for (int line = 0; line < H; line++)
        {
            var band = frame.Band is { } b && line >= b.FirstLine && line < b.EndLine ? b : (Bg1Band?)null;
            bool mode2 = band is { OffsetPerTile: true };
            int bg1H = band?.HScroll ?? frame.Bg1HScroll, bg1V = band?.VScroll ?? frame.Bg1VScroll;
            int bg2H = water?.Ripple is { } ripple && line >= water.WaterLine ? ripple[(line - water.WaterLine) % Stage4Water.RippleLines] : frame.Bg2HScroll;
            int bg3H = frame.Stars is { } stars && line >= scroll.StarsFirstLine ? stars[(line - scroll.StarsFirstLine) % scroll.StarLines] : 0;
            if (mode7 != null && mode7.OnLine(line))
            {
                // below the HUD the main screen is BG1 in mode 7 (and sprites): $212C = $11, $2105 from $0606
                for (int x = 0; x < W; x++)
                {
                    int p = bossTiles == null ? 0 : Mode7Pixel(mode7, bossTiles, x, line);
                    image[line * W + x] = colours[p];
                }
                continue;
            }
            for (int x = 0; x < W; x++)
            {
                // (colour, layer: 0 BG1, 1 BG2, 2 BG3, -1 backdrop), back to front
                int colour = colours[0], top = -1;
                void Put(int index, int layer) { if (index != 0) { colour = colours[index]; top = layer; } }
                int Bg3Pixel(int priority)
                {
                    if (bg3 == null || own == null || mode2 || water != null) return 0;
                    int mx = (bg3H + x) & 255, my = (1 + line) & 255;
                    int row = my / 8 - bg3.FirstRow, column = mx / 8;
                    if (row < 0 || row >= bg3.Rows || column >= bg3.Columns) return 0;
                    int e = bg3.Entries[row * bg3.Columns + column], tile = e & 0x3FF;
                    if ((e >> 13 & 1) != priority) return 0;
                    var (chr, t) = tile >= bg3.FirstTile ? (own, tile - bg3.FirstTile) : (font, tile);
                    int v = Previews.TilePixel(chr, t, (e & 0x4000) != 0, (e & 0x8000) != 0, mx % 8, my % 8);
                    return v == 0 ? 0 : ((e >> 10) & 7) * 4 + v;
                }
                int BgPixel((StageGrid Grid, PngImage Chr) layer, int h, int v, int priority, bool hudRowsBlank)
                {
                    int lx = h + scroll.MapXOffset - 512 + x, ly = (v + 1 + line) & (mapHeight - 1);
                    if (water != null && layer.Grid == bg2.Grid) lx = (lx % WaterBg2Repeat + WaterBg2Repeat) % WaterBg2Repeat;   // BG2's columns repeat every 4
                    if (lx < 0 || lx >= layer.Grid.WidthInTiles * 8 || hudRowsBlank && ly < 24) return 0;
                    int e = layer.Grid.EntryAt(lx / 8, ly / 8);
                    if ((e >> 13 & 1) != priority) return 0;
                    int p = Previews.TilePixel(layer.Chr, e & 0x3FF, (e & 0x4000) != 0, (e & 0x8000) != 0, lx % 8, ly % 8);
                    return p == 0 ? 0 : ((e >> 10) & 7) * 16 + p;
                }
                int v1 = bg1V;
                if (mode2 && frame.ColumnOffsets is { } offsets)
                {
                    int column = (x + (bg1H & 7)) >> 3;
                    if (column >= 1 && (offsets[(column - 1) & 31] & 0x2000) != 0) v1 = offsets[(column - 1) & 31] & 0x3FF;
                }
                Put(Bg3Pixel(0), 2);
                Put(BgPixel(bg2, bg2H, frame.Bg2VScroll, 0, false), 1);
                Put(BgPixel(bg1, bg1H, v1, 0, mode2), 0);
                Put(BgPixel(bg2, bg2H, frame.Bg2VScroll, 1, false), 1);
                Put(BgPixel(bg1, bg1H, v1, 1, mode2), 0);
                Put(Bg3Pixel(1), 2);
                if (frame.Gradient && top == gradientLayer) colour = Add(colour, scroll.Gradient[line]);
                if (water != null && bg3 != null && own != null)
                {
                    // sub screen: BG1, BG2 (no backdrop: 0 where nothing is drawn); main screen: BG3, else colour 0; colour maths adds them
                    int sub = top < 0 ? unchecked((int)0xFF000000) : colour;
                    int w = WaterPixel(bg3, own, font, water, x, line);
                    colour = AddArgb(sub, colours[w]);
                }
                image[line * W + x] = colour;
            }
        }
        return PngImage.CreateArgb(W, H, image);
    }

    /// <summary>The pixels of BG2's pattern on stage 4 (4 metatile columns of 32).</summary>
    private const int WaterBg2Repeat = 128;

    /// <summary>Stage 4's BG3 pixel at screen (x, line), a colour index (0 = none): a map 64 rows high with the surface's animation frame in
    /// rows 40-41, scrolled by the camera below the HUD lines; the HUD rows themselves are the game's own layer.</summary>
    private static int WaterPixel(Bg3File bg3, PngImage own, PngImage font, WaterPicture water, int x, int line)
    {
        if (line < WaterPicture.FirstLine) return 0;
        int mapRows = bg3.MapRows ?? 64;
        int my = (water.Bg1V + 1 + line) & (mapRows * 8 - 1), mx = x & 255, row = my / 8, column = mx / 8;
        int e;
        if (bg3.Animation is { } a && row >= a.FirstRow && row < a.FirstRow + a.Rows)
            e = a.Frames[water.SurfaceFrame][(row - a.FirstRow) * bg3.Columns + column];
        else if (row - bg3.FirstRow is var r && r >= 0 && r < bg3.Rows && column < bg3.Columns)
            e = bg3.Entries[r * bg3.Columns + column];
        else return 0;
        int tile = e & 0x3FF;
        var (chr, t) = tile >= bg3.FirstTile ? (own, tile - bg3.FirstTile) : (font, tile);
        int v = Previews.TilePixel(chr, t, (e & 0x4000) != 0, (e & 0x8000) != 0, mx % 8, my % 8);
        return v == 0 ? 0 : ((e >> 10) & 7) * 4 + v;
    }

    /// <summary>Colour maths "add" of two ARGB pixels (per 5-bit channel, clamped at 31).</summary>
    private static int AddArgb(int a, int b)
    {
        int C(int shift) { int s = Math.Min(31, ((a >> shift) & 255) / 8 + ((b >> shift) & 255) / 8); return (s << 3 | s >> 2) << shift; }
        return unchecked((int)0xFF000000) | C(16) | C(8) | C(0);
    }

    /// <summary>The stage's sheet key of the boss's mode-7 tiles (8 bits per pixel).</summary>
    public const string Mode7Sheet = "boss-mode7";

    /// <summary>Screen line L shows mode-7 line L + 1 (as the other layers; better than L in the pictures, M5 step 8d).</summary>
    private const int Mode7LineOffset = 1;

    /// <summary>The mode-7 pixel (palette index, 0 = transparent) at screen (x, line): the map pixel M (x + scroll - centre) / 256
    /// + centre; outside the 1024 x 1024 map transparent (large map, no repeat); tiles past the sheet transparent; odd values in
    /// the dissolved bytes transparent.</summary>
    public static int Mode7Pixel(Mode7View v, PngImage tiles, int x, int line)
    {
        int dx = x + v.ScrollX - v.CentreX, dy = line + Mode7LineOffset + v.ScrollY - v.CentreY;
        var m = v.Matrix;
        int u = ((m.A * dx + m.B * dy) >> 8) + v.CentreX, w = ((m.C * dx + m.D * dy) >> 8) + v.CentreY;
        if (u < 0 || w < 0 || u >= 1024 || w >= 1024) return 0;
        int tile = v.Map[(w >> 3) * 128 + (u >> 3)], at = tile * 64 + (w & 7) * 8 + (u & 7);
        if (tile >= tiles.Width / 8 * (tiles.Height / 8)) return 0;   // the sheet holds the 215 uploaded tiles (and blanks to the row end)
        int p = tiles.Indices![((tile / 16) * 8 + (w & 7)) * tiles.Width + (tile % 16) * 8 + (u & 7)];
        return at < v.Dissolved && (p & 1) != 0 ? 0 : p;
    }

    /// <summary>Colour maths "add" of a BGR555 fixed colour to an ARGB pixel (per 5-bit channel, clamped at 31).</summary>
    private static int Add(int argb, int bgr555)
    {
        int C(int shift8, int shift5)
        {
            int c5 = ((argb >> shift8) & 255) >> 3, s = Math.Min(31, c5 + ((bgr555 >> shift5) & 31));
            return (s << 3 | s >> 2) << shift8;
        }
        return unchecked((int)0xFF000000) | C(16, 0) | C(8, 5) | C(0, 10);
    }
}
