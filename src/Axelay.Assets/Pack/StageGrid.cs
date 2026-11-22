namespace Axelay.Assets.Pack;

/// <summary>
/// A stage map layer as tilemap entries: cell (column, row) holds a metatile number and flips (Tiled GID flags: bit 31
/// horizontal mirror, bit 30 vertical flip; GID = number + 1, 0 = empty). The 4x4 block is turned like the original's copy
/// routines do: mirrored = columns reversed and every entry's X flip toggled; flipped = rows reversed and Y flip toggled.
/// </summary>
public sealed class StageGrid
{
    public const long FlipHorizontal = 0x80000000L, FlipVertical = 0x40000000L;

    private readonly long[] _cells;
    private readonly Dictionary<int, int[]> _metatiles;

    public int WidthInMetatiles { get; }
    public int RowCount { get; }
    public int WidthInTiles => WidthInMetatiles * 4;
    public int HeightInTiles => RowCount * 4;

    private StageGrid(int width, int rows, long[] cells, Dictionary<int, int[]> metatiles)
    {
        WidthInMetatiles = width;
        RowCount = rows;
        _cells = cells;
        _metatiles = metatiles;
    }

    public static StageGrid From(TiledMap map, MetatileFile metatiles)
    {
        var layer = map.Layers.Single();
        if (layer.Data.Count != map.Width * map.Height) throw new InvalidDataException("Tiled layer size does not match the map.");
        return new StageGrid(map.Width, map.Height, layer.Data.ToArray(), metatiles.Metatiles.ToDictionary(m => m.Number, m => m.Entries));
    }

    public (int Number, bool Mirror, bool Flip) Cell(int column, int row)
    {
        long gid = _cells[row * WidthInMetatiles + column];
        return ((int)(gid & 0x0FFFFFFF) - 1, (gid & FlipHorizontal) != 0, (gid & FlipVertical) != 0);
    }

    public bool HasMetatile(int number) => _metatiles.ContainsKey(number);

    /// <summary>SNES tilemap entry at tile (x, y) of metatile <paramref name="number"/> unturned (for cells outside the layer that hold it).</summary>
    public int MetatileEntry(int number, int x, int y) => _metatiles[number][(y & 3) * 4 + (x & 3)];

    /// <summary>SNES tilemap entry at tile (x, y) of the layer.</summary>
    public int EntryAt(int x, int y)
    {
        var (number, mirror, flip) = Cell(x / 4, y / 4);
        int r = y % 4, c = x % 4;
        if (flip) r = 3 - r;
        if (mirror) c = 3 - c;
        int entry = _metatiles[number][r * 4 + c];
        return entry ^ (mirror ? 0x4000 : 0) ^ (flip ? 0x8000 : 0);
    }
}
