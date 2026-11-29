using Axelay.Assets.Pack;
using Axelay.Assets.Png;
using Axelay.Core.Objects;
using Axelay.Core.Player;
using Microsoft.Xna.Framework;

namespace Axelay.Game;

/// <summary>
/// Paints the hardware sprites of a frame view into a 256x224 layer for the stage shader: per pixel the CGRAM colour index
/// (r), the priority (g = 0-3 x 85) and opacity (a). Sprite tiles come from the pack: tiles 256-511 from the fixed page,
/// tiles 0-255 ("page 0", sprites.json) from the stage's uploads, the weapons by loadout and the ship's streamed frame.
/// As on the console the first sprite in buffer order wins a pixel, whatever its priority; a sprite at OAM Y shows its first
/// row on scanline Y + 1, i.e. picture row Y (picture row r = scanline r + 1); X is 9 bits (256-511 are left of the screen).
/// Not modelled: the hardware's per-line sprite limits (32 sprites, 34 tiles), which can drop sprites in crowded lines.
/// </summary>
public sealed class SpriteLayer
{
    public const int Width = 256, Lines = 224;

    private readonly byte[][] _tiles = new byte[512][];       // 64 colour indices (0-15) per tile
    private readonly Dictionary<string, PngImage> _sheets = [];
    private readonly IReadOnlyList<ShipFrameEntry> _shipFrames;
    private int _shownShipFrame = -1, _shownEnemyFrame = -1;
    private readonly EnemyCycle? _enemyCycle;

    public Color[] Texels { get; } = new Color[Width * Lines];

    /// <summary>The weapons whose tiles the page holds, by slot: the three chosen ones, lost or not (the weapon select loads all
    /// three; a weapon New mode's boss rush carries in lost comes back at a respawn and needs its tiles then, M15 step 2).</summary>
    public static IReadOnlyList<int> LoadoutOf(WeaponSlots slots) =>
        [.. Enumerable.Range(0, 3).Select(s => slots[s] & ~WeaponSlots.LostBit)];

    public SpriteLayer(Pack pack, StageFile stage, IReadOnlyList<int> loadout)
    {
        for (int t = 0; t < 512; t++) _tiles[t] = new byte[64];
        PngImage Sheet(string name) => _sheets.TryGetValue(name, out var s) ? s : _sheets[name] = pack.ReadPng(stage.Chr[name].File);
        void Copy(string sheet, int sheetTile, int pageTile, int count)
        {
            var png = Sheet(sheet);
            for (int i = 0; i < count; i++)
            {
                int t = sheetTile + i, x0 = t % 16 * 8, y0 = t / 16 * 8;
                for (int y = 0; y < 8; y++)
                    for (int x = 0; x < 8; x++)
                        _tiles[pageTile + i][y * 8 + x] = png.Indices![(y0 + y) * png.Width + x0 + x];
            }
        }
        Copy("obj-fixed", 0, 256, 256);
        var sprites = pack.Sprites(stage.Name, stage);
        foreach (var u in sprites.StageUploads) Copy(u.Sheet, u.SheetTile, u.Tile, u.Count);
        for (int slot = 0; slot < 3 && slot < loadout.Count; slot++)
            if (sprites.Weapons.FirstOrDefault(w => w.Id == loadout[slot]) is { } weapon) Copy(weapon.Sheet, 0, 32 * (slot + 1), 32);
        _shipFrames = sprites.ShipFrames;
        _enemyCycle = sprites.EnemyCycle;
        // frame 1 (each spawn) fills tiles 8-15 and 24-31, which then stay
        var spawn = _shipFrames[1];
        Copy(spawn.Sheet, spawn.FirstTile, 8, 8);
        Copy(spawn.Sheet, spawn.FirstTile + 16, 24, 8);
        _copy = (sheet, sheetTile, pageTile, count) => { Copy(sheet, sheetTile, pageTile, count); _copies++; };
        _initial = _tiles.Select(t => (byte[])t.Clone()).ToArray();
        _loads = (stage.TileLoads ?? []).ToDictionary(l => l.Argument);
    }

    private readonly Action<string, int, int, int> _copy;
    private readonly byte[][] _initial;
    private readonly Dictionary<int, TileLoadInfo> _loads;
    private IReadOnlyList<int>? _loadsShown;
    private int _loadsApplied, _copies;
    private bool _restored;

    /// <summary>Paints <paramref name="sprites"/> with the ship's tiles of frame <paramref name="shipFrame"/> (0 = none streamed yet),
    /// the enemies' animated tiles of cycle frame <paramref name="enemyFrame"/> and the script's sprite tile loads so far
    /// (<paramref name="tileLoads"/>, stage.json `tileLoads` with target "obj"; a shorter or different list, a restart, starts
    /// again from the stage's own tiles).</summary>
    public void Paint(IReadOnlyList<OamEntry>? sprites, int shipFrame, int enemyFrame = 0, IReadOnlyList<int>? tileLoads = null)
    {
        LoadTiles(shipFrame, enemyFrame, tileLoads);
        PaintSprites(sprites);
    }

    /// <summary>Counts every change to the sprite page's tiles (a GPU copy of the page uploads again when it changes).</summary>
    public int TileVersion { get; private set; }

    /// <summary>The sprite page as a 128x256 picture (16 tiles a row, tile t at column t % 16, row t / 16): r = colour index 0-15.</summary>
    public void CopyPage(Color[] page)
    {
        for (int t = 0; t < 512; t++)
        {
            int x0 = t % 16 * 8, y0 = t / 16 * 8;
            for (int y = 0; y < 8; y++)
                for (int x = 0; x < 8; x++)
                    page[(y0 + y) * 128 + x0 + x] = new Color((int)_tiles[t][y * 8 + x], 0, 0, 255);
        }
    }

    /// <summary>Brings the page's tiles up to date for <paramref name="shipFrame"/>, <paramref name="enemyFrame"/> and
    /// <paramref name="tileLoads"/> (see <see cref="Paint"/>), without painting.</summary>
    public void LoadTiles(int shipFrame, int enemyFrame = 0, IReadOnlyList<int>? tileLoads = null)
    {
        int before = _copies;
        tileLoads ??= [];
        if (!ReferenceEquals(tileLoads, _loadsShown) || tileLoads.Count < _loadsApplied)
        {
            if (_loadsApplied > 0)
            {
                for (int t = 0; t < _tiles.Length; t++) Array.Copy(_initial[t], _tiles[t], 64);
                _shownShipFrame = _shownEnemyFrame = -1;
                _restored = true;
            }
            _loadsShown = tileLoads;
            _loadsApplied = 0;
        }
        for (; _loadsApplied < tileLoads.Count; _loadsApplied++)
            if (_loads.TryGetValue(tileLoads[_loadsApplied], out var load) && load.Target == TileLoadInfo.Obj)
                _copy(load.Chr, 0, load.FirstTile, load.TileCount);
        if (_enemyCycle is { } c && enemyFrame != _shownEnemyFrame && enemyFrame < c.Frames)
        {
            _copy(c.Sheet, enemyFrame * c.TilesPerFrame, c.FirstTile, c.FirstCount);
            _copy(c.Sheet, enemyFrame * c.TilesPerFrame + c.FirstCount, c.SecondTile, c.TilesPerFrame - c.FirstCount);
            _shownEnemyFrame = enemyFrame;
        }
        if (shipFrame > 1 && shipFrame != _shownShipFrame)
        {
            var f = _shipFrames[shipFrame];
            _copy(f.Sheet, f.FirstTile, 0, 8);
            _copy(f.Sheet, f.FirstTile + 16, 16, 8);
            _shownShipFrame = shipFrame;
        }
        if (_copies != before || _restored) TileVersion++;
        _restored = false;
    }

    /// <summary>Paints <paramref name="sprites"/> with the page's tiles as they are (<see cref="LoadTiles"/>).</summary>
    public void PaintSprites(IReadOnlyList<OamEntry>? sprites)
    {
        Array.Clear(Texels);
        if (sprites == null) return;
        foreach (var s in sprites)
        {
            int size = s.Large ? 16 : 8;
            int x0 = s.X >= 256 ? s.X - 512 : s.X;
            for (int i = 0; i < size; i++)
            {
                int row = (s.Y + i) & 0xFF;   // shown on scanline Y + 1 + i = picture row Y + i (wrapping like the hardware)
                if (row >= Lines) continue;
                int sy = s.FlipY ? size - 1 - i : i;
                for (int j = 0; j < size; j++)
                {
                    int x = x0 + j;
                    if ((uint)x >= Width) continue;
                    ref var texel = ref Texels[row * Width + x];
                    if (texel.A != 0) continue;   // an earlier sprite already owns this pixel
                    int sx = s.FlipX ? size - 1 - j : j;
                    int t = s.Tile;
                    int tile = (t & 0x1F0) + (((t & 0x0F) + sx / 8) & 0x0F) + sy / 8 * 16;
                    int index = _tiles[tile & 0x1FF][(sy & 7) * 8 + (sx & 7)];
                    if (index == 0) continue;
                    texel = new Color(128 + s.Palette * 16 + index, s.Priority * 85, 0, 255);
                }
            }
        }
    }
}
