using Axelay.Assets.Pack;
using Axelay.Assets.Png;
using Axelay.Core.Flow;
using Axelay.Core.Objects;
using Microsoft.Xna.Framework;

namespace Axelay.Game;

/// <summary>
/// The intro story's and the ending's 256 x 224 pictures (M6 steps 7 and 8; docs/flow-findings.md sections 9 and 10), composed on the CPU from
/// the scene's screen in the pack (screens/intro-&lt;scene&gt;, screens/ending-&lt;scene&gt;) and the view (Core IntroView, EndingView): BG1 and BG2
/// (mode 1) or BG1 in mode 7, the sprites, a main and a sub screen and the colour maths between them (add or subtract, halved, per layer;
/// sprites of palettes 4-7 only; where the sub screen shows nothing the fixed colour black is used and nothing is halved). Line offsets as
/// everywhere in the port: picture row r shows BG1's map row r + $1E22 and BG2's r + 1 + $1E26; mode 7 samples line r + 1.
/// </summary>
public sealed class IntroPicture(Pack pack, bool ending = false)
{
    public const int Width = 256, Height = 224;

    public Color[] Texels { get; } = new Color[Width * Height];

    private readonly IReadOnlyList<IntroSceneInfo> _infos = ending ? pack.Ending()!.Scenes : pack.Intro()!.Scenes;
    private readonly Dictionary<int, Scene> _scenes = [];
    private readonly int[] _objIndex = new int[Width * Height], _objRank = new int[Width * Height];
    private List<List<int[]>>? _patches;

    private sealed record Scene(ScreenFile Screen, ScreenLayerInfo? Bg1, ScreenLayerInfo? Bg2, Dictionary<string, PngImage> Sheets, bool Mode7);

    /// <summary>What one picture needs (the intro's and the ending's views in one shape). <paramref name="Bg1"/>: BG1's entries when the logic
    /// changed them (the earth's other maps, the pilot's text, the ship's light rows), null for the scene's own.</summary>
    private sealed record Frame(int Scene, IReadOnlyList<ushort> Palette, int Bg1H, int Bg1V, int Bg2H, int Bg2V, int Main, int Sub, int Math,
        (int A, int B, int C, int D) Matrix, int CentreX, int CentreY, int[]? Bg1, IReadOnlyList<OamEntry> Sprites, int Brightness);

    // priorities, front to back (mode 1 without BG3): sprites 3, BG1 high, BG2 high, sprites 2, BG1 low, BG2 low, sprites 1, sprites 0;
    // mode 7's BG1 sits between sprites 1 and 0; the backdrop behind all
    private static readonly int[] ObjRank = [14, 12, 6, 0];
    private const int Backdrop = 16;

    /// <summary>The earth's BG1 maps (RomTools EndingScreens.EarthMaps; the pack's layers bg1, bg1-0C00 ..).</summary>
    private static readonly int[] EarthMaps = [0x0800, 0x0C00, 0x1000, 0x1400, 0x1800];

    private Scene Load(int index)
    {
        if (_scenes.TryGetValue(index, out var s)) return s;
        var info = _infos[index];
        var screen = pack.Screen(info.Screen);
        var sheets = screen.Chr.ToDictionary(c => c.Key, c => pack.ReadPng(c.Value.File));
        return _scenes[index] = new Scene(screen, screen.Layers.FirstOrDefault(l => l.Name == "bg1"), screen.Layers.FirstOrDefault(l => l.Name == "bg2"),
            sheets, info.Mode == 7);
    }

    /// <summary>The intro: mode 7's matrix is A = D (B = C = 0), the centre ($80, $300).</summary>
    public void Paint(IntroView v) => Paint(new Frame(v.Scene, v.Palette, v.Bg1H, v.Bg1V, v.Bg2H, v.Bg2V, v.Main, v.Sub, v.Math,
        (v.Mode7Scale, 0, 0, v.Mode7Scale), 0x80, 0x300, null, v.Sprites, v.Brightness));

    /// <summary>The ending: BG1's map as the earth turns, the pilot's text written into it, the ship's light rows written into the mode 7 map
    /// (screens/ending/ending.json <c>shipPatches</c>), the whole mode 7 matrix and its centre.</summary>
    public void Paint(EndingView v)
    {
        if (v.Scene < 0) { Array.Fill(Texels, Color.Black); return; }
        var scene = Load(v.Scene);
        var layer = v.Bg1Map == 0 ? scene.Bg1! : scene.Screen.Layers.First(l => l.Name == $"bg1-{EarthMaps[v.Bg1Map]:X4}");
        var bg1 = layer.Entries.ToArray();
        foreach (var (word, value) in v.Text)
        {
            int i = word - layer.MapWord;
            if (i >= 0 && i < bg1.Length) bg1[i] = value;
        }
        _patches ??= pack.Ending()!.ShipPatches;
        foreach (int variant in new[] { v.ShipPatch.A575, v.ShipPatch.A5CC })
            if (variant >= 0 && scene.Mode7) foreach (var p in _patches[variant]) bg1[p[0]] = p[1];
        Paint(new Frame(v.Scene, v.Palette, v.Bg1H, v.Bg1V, v.Bg2H, v.Bg2V, v.Main, v.Sub, v.Math, v.Matrix, v.CentreX, v.CentreY, bg1,
            v.Sprites, v.Brightness));
    }

    private void Paint(Frame v)
    {
        if (v.Scene < 0) { Array.Fill(Texels, Color.Black); return; }
        var scene = Load(v.Scene);
        var palette = v.Palette;
        var bg1 = v.Bg1 ?? (scene.Bg1 is { } l ? [.. l.Entries] : null);
        float scale = Math.Clamp(v.Brightness, 0, 15) / 15f;
        Color Out(int c) { var k = StageRenderer.Bgr555(c); return new Color((int)(k.R * scale), (int)(k.G * scale), (int)(k.B * scale)); }

        PaintSprites(scene, v.Sprites);
        int used = v.Main | v.Sub;
        for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
            {
                int p = y * Width + x;
                // each layer's pixel (colour index, 0 = none) and rank
                int b1 = 0, r1 = Backdrop, b2 = 0, r2 = Backdrop;
                if ((used & 1) != 0 && bg1 != null)
                {
                    if (scene.Mode7) { b1 = Mode7Pixel(scene, bg1, v, x, y); r1 = 13; }
                    else (b1, r1) = BgPixel(scene, scene.Bg1!, bg1, x + v.Bg1H, y + v.Bg1V, 2, 8);
                }
                if ((used & 2) != 0 && !scene.Mode7 && scene.Bg2 != null)
                    (b2, r2) = BgPixel(scene, scene.Bg2, scene.Bg2.Entries, x + v.Bg2H, y + 1 + v.Bg2V, 4, 10);
                int o = _objIndex[p], ro = o != 0 ? _objRank[p] : Backdrop;
                var (mainColour, mainLayer) = Front(v.Main, b1, r1, b2, r2, o, ro);
                var (subColour, subLayer) = Front(v.Sub, b1, r1, b2, r2, o, ro);
                int main = palette[mainColour];
                bool math = mainLayer switch
                {
                    1 => (v.Math & 1) != 0,
                    2 => (v.Math & 2) != 0,
                    3 => (v.Math & 0x10) != 0 && mainColour >= 192,
                    _ => (v.Math & 0x20) != 0,
                };
                if (!math) { Texels[p] = Out(main); continue; }
                bool hasSub = subLayer != 0;
                int sub = hasSub ? palette[subColour] : 0;
                bool subtract = (v.Math & 0x80) != 0, halve = (v.Math & 0x40) != 0 && hasSub;
                int Channel(int shift)
                {
                    int a = main >> shift & 31, b = sub >> shift & 31;
                    int c = subtract ? Math.Max(0, a - b) : a + b;
                    if (halve) c >>= 1;
                    return Math.Min(31, c);
                }
                Texels[p] = Out(Channel(0) | Channel(5) << 5 | Channel(10) << 10);
            }
    }

    // the frontmost pixel of the layers a screen shows ($212C / $212D bits: 1 BG1, 2 BG2, 16 sprites): colour index and layer (1 BG1, 2 BG2,
    // 3 sprites, 0 the backdrop: colour 0)
    private static (int Colour, int Layer) Front(int layers, int b1, int r1, int b2, int r2, int o, int ro)
    {
        int colour = 0, layer = 0, rank = Backdrop;
        if ((layers & 1) != 0 && b1 != 0 && r1 < rank) (colour, layer, rank) = (b1, 1, r1);
        if ((layers & 2) != 0 && b2 != 0 && r2 < rank) (colour, layer, rank) = (b2, 2, r2);
        if ((layers & 0x10) != 0 && o != 0 && ro < rank) (colour, layer) = (o, 3);
        return (colour, layer);
    }

    private static (int Colour, int Rank) BgPixel(Scene scene, ScreenLayerInfo layer, IReadOnlyList<int> entries, int mx, int my, int highRank, int lowRank)
    {
        int w = layer.Columns * 8, h = layer.Rows * 8;
        mx = (mx % w + w) % w;
        my = (my % h + h) % h;
        int e = entries[my / 8 * layer.Columns + mx / 8];
        bool flipX = (e & 0x4000) != 0, flipY = (e & 0x8000) != 0;
        var sheet = scene.Sheets[layer.Chr];
        int v = TilePixel(sheet, (e & 0x3FF) + layer.TileOffset, flipX ? 7 - mx % 8 : mx % 8, flipY ? 7 - my % 8 : my % 8);
        if (v == 0) return (0, Backdrop);
        return ((e >> 10 & 7) * 16 + v, (e & 0x2000) != 0 ? highRank : lowRank);
    }

    // mode 7: texel X = A (H - X0) + B (V - Y0) + B line + X0 + A x, Y = C (H - X0) + D (V - Y0) + D line + Y0 + C x (8.8 matrix; the
    // hardware's products of the scroll and line terms drop their low 6 bits), the 1,024 x 1,024 map repeating
    private static int Mode7Pixel(Scene scene, int[] map, Frame v, int x, int y)
    {
        var (a, b, c, d) = (Signed16(v.Matrix.A), Signed16(v.Matrix.B), Signed16(v.Matrix.C), Signed16(v.Matrix.D));
        int cx = Signed13(v.CentreX), cy = Signed13(v.CentreY);
        int h = Clip(Signed13(v.Bg1H) - cx), vv = Clip(Signed13(v.Bg1V - 1) - cy);
        int line = y + Mode7LineOffset;
        int sx = (a * h & ~63) + (b * vv & ~63) + (b * line & ~63) + (cx << 8) + a * x;
        int sy = (c * h & ~63) + (d * vv & ~63) + (d * line & ~63) + (cy << 8) + c * x;
        int tx = sx >> 8 & 1023, ty = sy >> 8 & 1023;
        int tile = map[ty / 8 * 128 + tx / 8];
        return TilePixel(scene.Sheets[scene.Bg1!.Chr], tile, tx % 8, ty % 8);
    }

    private const int Mode7LineOffset = 1;   // picture row r is line r + 1 (Verified: 100 % against Mesen at 6,240 and 6,480; 0 and 2 are worse)

    private static int Signed16(int v) => (short)(v & 0xFFFF);
    private static int Signed13(int v) => (v & 0x1000) != 0 ? (v & 0x1FFF) - 0x2000 : v & 0x1FFF;
    private static int Clip(int n) => (n & 0x2000) != 0 ? n | ~1023 : n & 1023;

    private void PaintSprites(Scene scene, IReadOnlyList<OamEntry> sprites)
    {
        Array.Clear(_objIndex);
        foreach (var s in sprites)
        {
            int size = s.Large ? 16 : 8, sx = s.X >= 256 ? s.X - 512 : s.X;
            for (int ty = 0; ty < size; ty += 8)
                for (int tx = 0; tx < size; tx += 8)
                {
                    int col = s.FlipX ? size - 8 - tx : tx, row = s.FlipY ? size - 8 - ty : ty;
                    int tile = (s.Tile & 0x100) | ((s.Tile & 0xF0) + row / 8 * 16 & 0xF0) | (s.Tile + col / 8 & 0x0F);
                    if (!scene.Sheets.TryGetValue(tile >= 256 ? "obj-page1" : "obj-page0", out var chr)) continue;
                    for (int y = 0; y < 8; y++)
                        for (int x = 0; x < 8; x++)
                        {
                            int px = sx + tx + x, py = (s.Y + ty + y) & 0xFF;
                            if (px < 0 || px >= Width || py >= Height) continue;
                            int p = py * Width + px;
                            if (_objIndex[p] != 0) continue;
                            int v = TilePixel(chr, tile & 0xFF, s.FlipX ? 7 - x : x, s.FlipY ? 7 - y : y);
                            if (v == 0) continue;
                            _objIndex[p] = 128 + s.Palette * 16 + v;
                            _objRank[p] = ObjRank[s.Priority];
                        }
                }
        }
    }

    private static int TilePixel(PngImage chr, int tile, int x, int y)
    {
        int perRow = chr.Width / 8;
        int sx = tile % perRow * 8 + x, sy = tile / perRow * 8 + y;
        return sy < chr.Height ? chr.Indices![sy * chr.Width + sx] : 0;
    }
}
