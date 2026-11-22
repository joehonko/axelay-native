using Axelay.Assets.Pack;
using Axelay.Assets.Png;
using Axelay.Core.Objects;
using Microsoft.Xna.Framework;

namespace Axelay.Game;

/// <summary>
/// A menu screen's 256x224 picture (M6 step 4): the pack's screen (screens/&lt;name&gt;/screen.json) with the maps its logic wrote, its
/// sprites, palette changes and brightness, composed on the CPU (tile screens are cheap) for <see cref="MenuRenderer"/>. Mode 1's
/// layer order with BG3's high priority on top (both menu screens set it): BG3 high, sprites 3, BG1 high, BG2 high, sprites 2,
/// BG1 low, BG2 low, sprites 1, BG3 low... sprites 0; the first sprite in buffer order wins a pixel. Line offsets as everywhere in the
/// port: picture row r shows map row r + 1 + the layer's vertical scroll (a scroll of -1, as the screens give BG1, shows row r), and
/// a sprite at Y shows its first row on picture row Y. Brightness b scales each colour by b / 15 (as the stage renderers).
/// </summary>
public sealed class MenuPicture
{
    public const int Width = 256, Height = 224;

    public ScreenFile Screen { get; }
    private readonly Pack _pack;
    private readonly Dictionary<string, int[]> _baseMaps;
    private readonly Dictionary<string, PngImage> _sheets = [];
    private readonly int[] _baseColours;
    private readonly Dictionary<string, int> _vscroll;
    private readonly Dictionary<string, int> _hscroll = [], _wrap = [];
    private readonly HashSet<string> _large = [];

    /// <summary>The maps the next <see cref="Compose"/> draws (start each picture from <see cref="ResetMaps"/>).</summary>
    public Dictionary<string, int[]> Maps { get; private set; } = [];

    public Color[] Texels { get; } = new Color[Width * Height];

    /// <param name="vscroll">Per layer its vertical scroll ($210E-$2112) as the screen sets it (missing: 0).</param>
    public MenuPicture(Pack pack, string name, IReadOnlyDictionary<string, int> vscroll)
    {
        _pack = pack;
        Screen = pack.Screen(name);
        _baseMaps = ScreenMaps.Build(pack, Screen);
        _baseColours = [.. pack.ReadJson<PaletteFile>(Screen.Palette).Raw];
        _vscroll = new(vscroll);
        ResetMaps();
    }

    public void ResetMaps() => Maps = _baseMaps.ToDictionary(p => p.Key, p => (int[])p.Value.Clone());

    /// <summary>Sets a layer's vertical scroll (the title's BG2 moves a line a step).</summary>
    public void SetVScroll(string layer, int value) => _vscroll[layer] = value;

    /// <summary>Sets a layer's horizontal scroll ($210D-$2111).</summary>
    public void SetHScroll(string layer, int value) => _hscroll[layer] = value;

    /// <summary>A layer in 16 x 16 tiles (($2105) bit 4; the entry's tile is the top left of four, columns t, t + 1, rows + 16) on a map that wraps
    /// after <paramref name="wrapPixels"/> pixels (a 64 x 64 map: 1,024 for 16 x 16 tiles, 512 for 8 x 8) of which only the screen the pack holds is written.</summary>
    public void SetLarge(string layer, int wrapPixels) { _large.Add(layer); _wrap[layer] = wrapPixels; }

    /// <summary>A layer on a map larger than the pack's screen: it wraps after <paramref name="wrapPixels"/> pixels, the rest is empty.</summary>
    public void SetWrap(string layer, int wrapPixels) => _wrap[layer] = wrapPixels;

    /// <summary>Writes one map entry at a VRAM word (as the screen's logic does).</summary>
    public void Put(int word, int value) => ScreenMaps.Put(Screen, Maps, word, value);

    private PngImage Sheet(string key) => _sheets.TryGetValue(key, out var s) ? s : _sheets[key] = _pack.ReadPng(Screen.Chr[key].File);

    // per pixel, cached while the maps stay the same: the colour index of the frontmost background pixel and its place in mode 1's order
    // (0 BG3 high, 2 BG1 high, 3 BG2 high, 5 BG1 low, 6 BG2 low, 8 BG3 low, 10 the backdrop); sprites of priority 3, 2, 1, 0 sit at 1, 4, 7, 9
    private readonly int[] _bgColour = new int[Width * Height], _bgRank = new int[Width * Height];
    private readonly int[] _objIndex = new int[Width * Height], _objPriority = new int[Width * Height], _subIndex = new int[Width * Height];
    private readonly bool[] _taken = new bool[Width * Height];
    private readonly int[] _palette = new int[256];
    private readonly Color[] _rgb = new Color[256];
    private long _mapsHash = -1;
    private static readonly int[] ObjRank = [9, 7, 4, 1];

    /// <summary>Draws the picture into <see cref="Texels"/>.</summary>
    /// <param name="colours">Palette entries changed by the logic (over the pack's palette).</param>
    /// <param name="baseColours">A whole palette in place of the pack's (null: the pack's).</param>
    public void Compose(IReadOnlyList<OamEntry> sprites, IReadOnlyDictionary<int, ushort>? colours, int brightness, IReadOnlyList<int>? baseColours = null,
        MenuMath? math = null)
    {
        var source = baseColours ?? _baseColours;
        for (int i = 0; i < 256; i++) _palette[i] = source[i];
        if (colours != null) foreach (var (i, c) in colours) _palette[i] = c;
        float scale = Math.Clamp(brightness, 0, 15) / 15f;
        Color Out(int c) { var k = StageRenderer.Bgr555(c); return new Color((int)(k.R * scale), (int)(k.G * scale), (int)(k.B * scale)); }
        for (int i = 0; i < 256; i++) _rgb[i] = Out(_palette[i]);

        PaintBackground();
        Array.Clear(_objIndex);
        Array.Clear(_subIndex);
        PaintSprites(sprites);
        if (math != null)
            for (int p = 0; p < math.SubSpritesBefore * Width; p++) { _subIndex[p] = _objIndex[p]; _objIndex[p] = 0; }

        bool showObj = (Screen.MainLayers & 16) != 0;
        for (int p = 0; p < Width * Height; p++)
        {
            int colour = _bgColour[p];
            bool fromObj = false;
            if (showObj && _objIndex[p] != 0 && ObjRank[_objPriority[p]] < _bgRank[p]) { colour = _objIndex[p]; fromObj = true; }
            int y = p / Width, x = p % Width;
            var w = math?.Window[y];
            if (math == null || w == null || x < w[0] || x > w[1] || fromObj && colour < 192) { Texels[p] = _rgb[colour]; continue; }
            // colour maths inside the window (add, all layers and the backdrop; sprite palettes 0-3 never take part): the sub screen's
            // sprite, else the fixed colour, added per 5-bit channel
            int main = _palette[colour], add = _subIndex[p] != 0 ? _palette[_subIndex[p]] : math.Fixed(y);
            Texels[p] = Out(Math.Min(31, (main & 31) + (add & 31)) | Math.Min(31, (main >> 5 & 31) + (add >> 5 & 31)) << 5 | Math.Min(31, (main >> 10 & 31) + (add >> 10 & 31)) << 10);
        }
    }

    private void PaintBackground()
    {
        long hash = 17;
        foreach (var map in Maps.Values) foreach (var e in map) hash = hash * 31 + e;
        foreach (var v in _vscroll.Values) hash = hash * 31 + v;
        foreach (var v in _hscroll.Values) hash = hash * 31 + v;
        if (hash == _mapsHash) return;
        _mapsHash = hash;
        Array.Clear(_bgColour);
        Array.Fill(_bgRank, 10);
        foreach (var layer in Screen.Layers)
        {
            int bit = layer.Name switch { "bg1" => 1, "bg2" => 2, _ => 4 };
            if ((Screen.MainLayers & bit) == 0) continue;
            var (high, low) = layer.Name switch { "bg1" => (2, 5), "bg2" => (3, 6), _ => (0, 8) };
            PaintLayer(layer, high, low);
        }
    }

    private void PaintLayer(ScreenLayerInfo layer, int highRank, int lowRank)
    {
        var sheetInfo = Screen.Chr[layer.Chr];
        var chr = Sheet(layer.Chr);
        int shift = sheetInfo.BitsPerPixel == 2 ? 2 : 4;
        bool large = _large.Contains(layer.Name);
        int cell = large ? 16 : 8, wrap = _wrap.GetValueOrDefault(layer.Name, layer.Rows * 8);
        int dy = 1 + _vscroll.GetValueOrDefault(layer.Name), dx = _hscroll.GetValueOrDefault(layer.Name);
        var map = Maps[layer.Name];
        for (int y = 0; y < Height; y++)
        {
            int my = ((y + dy) % wrap + wrap) % wrap, cy = my / cell;
            if (cy >= layer.Rows) continue;
            for (int x = 0; x < Width; x++)
            {
                int mx = ((x + dx) % wrap + wrap) % wrap, cx = mx / cell;
                if (cx >= layer.Columns) continue;
                int e = map[cy * layer.Columns + cx];
                bool flipX = (e & 0x4000) != 0, flipY = (e & 0x8000) != 0;
                int tile = (e & 0x3FF) + layer.TileOffset;
                if (large)
                {
                    int sx = mx % 16 / 8, sy = my % 16 / 8;
                    tile += (flipX ? 1 - sx : sx) + 16 * (flipY ? 1 - sy : sy);
                }
                if (tile >= sheetInfo.TileCount) continue;
                int v = TilePixel(chr, tile, flipX, flipY, mx % 8, my % 8);
                if (v == 0) continue;
                int rank = (e & 0x2000) != 0 ? highRank : lowRank, p = y * Width + x;
                if (rank >= _bgRank[p]) continue;
                _bgRank[p] = rank;
                _bgColour[p] = (((e >> 10) & 7) << shift) + v;
            }
        }
    }

    private void PaintSprites(IReadOnlyList<OamEntry> sprites)
    {
        Array.Clear(_taken);
        var index = _objIndex; var priority = _objPriority; var taken = _taken;
        foreach (var s in sprites)
        {
            int size = s.Large ? 16 : 8;
            for (int ty = 0; ty < size; ty += 8)
                for (int tx = 0; tx < size; tx += 8)
                {
                    // 16 x 16: tiles t, t + 1, t + 16, t + 17 (columns wrap in the 16-tile row), mirrored with the flips
                    int col = s.FlipX ? size - 8 - tx : tx, row = s.FlipY ? size - 8 - ty : ty;
                    int tile = (s.Tile & 0x100) | ((s.Tile & 0xF0) + row / 8 * 16 & 0xF0) | (s.Tile + col / 8 & 0x0F);
                    var sheet = tile >= 256 ? "obj-page1" : "obj-page0";
                    if (!Screen.Chr.ContainsKey(sheet)) continue;
                    var chr = Sheet(sheet);
                    for (int y = 0; y < 8; y++)
                        for (int x = 0; x < 8; x++)
                        {
                            int px = (s.X + tx + x) & 0x1FF, py = (s.Y + ty + y) & 0xFF;
                            if (px >= Width || py >= Height) continue;
                            int v = TilePixel(chr, tile & 0xFF, s.FlipX, s.FlipY, x, y);
                            int p = py * Width + px;
                            if (v == 0 || taken[p]) continue;
                            taken[p] = true;
                            index[p] = 128 + s.Palette * 16 + v;
                            priority[p] = s.Priority;
                        }
                }
        }
    }

    private static int TilePixel(PngImage chr, int tile, bool flipX, bool flipY, int x, int y)
    {
        int perRow = chr.Width / 8;
        int sx = tile % perRow * 8 + (flipX ? 7 - x : x), sy = tile / perRow * 8 + (flipY ? 7 - y : y);
        return sy < chr.Height ? chr.Indices![sy * chr.Width + sx] : 0;
    }
}

/// <summary>A screen's colour maths (M6 step 4): inside colour window 1 (<paramref name="Window"/>: per picture row [left, right]) the main
/// screen gets the sub screen added: the sprites on rows above <paramref name="SubSpritesBefore"/> (there they are on the sub screen only),
/// else the fixed colour of the row (<paramref name="Fixed"/>, BGR555).</summary>
public sealed record MenuMath(IReadOnlyList<int[]> Window, int SubSpritesBefore, Func<int, int> Fixed);
