using Axelay.Core.Objects;

namespace Axelay.Core.Stage;

/// <summary>
/// The BG1 tile entries under objects, as the original's RAM tilemap ($7E:4000: 64 entries per row, 64 rows) holds them,
/// computed from the stage map instead of streaming a tilemap (docs/ship-findings.md section 6b, docs/scroll-findings.md
/// section 3): metatile index a = 16 x stage row + column is fetched in order up to <see cref="StageScroll.Bg1Fetched"/>;
/// stage row n (map metatile row firstRowRead - n) sits in tilemap metatile row t with (t + n) mod 16 = 14, so each tilemap
/// cell holds the newest fetched row for its slot. Cells never fetched read as 0 (the original's start-up fill is unknown;
/// those rows are far behind the ship). Erased tiles (ground byte 2) read as 0 from then on.
/// </summary>
public sealed class StageGround : IGroundTiles
{
    private readonly StageScroll _scroll;
    private readonly Func<int, int, ushort> _mapEntry;
    private readonly int _firstRowRead, _heightInTiles;
    private readonly HashSet<(int Column, int TileRow)> _erased = [];
    private readonly Dictionary<(int Column, int TileRow), ushort> _written = [];

    /// <param name="mapEntry">The BG1 map's tilemap entry at (tile column 0-63, tile row) of the whole stage map.</param>
    public StageGround(StageScroll scroll, Func<int, int, ushort> mapEntry, int firstRowRead, int heightInTiles)
    {
        _scroll = scroll;
        _mapEntry = mapEntry;
        _firstRowRead = firstRowRead;
        _heightInTiles = heightInTiles;
    }

    /// <summary>Tiles erased so far, in map coordinates (tile column, tile row): the renderer draws them empty.</summary>
    public IReadOnlyCollection<(int Column, int TileRow)> Erased => _erased;

    /// <summary>Entries enemy code wrote so far, in map coordinates (type $8C's pictures, drawn through <see cref="StageRun.Bg1Written"/>).</summary>
    public IReadOnlyDictionary<(int Column, int TileRow), ushort> Written => _written;

    /// <summary>Changes with every erase and write.</summary>
    public int Version { get; private set; }

    /// <summary>Stage 3: cells past the map's top read as empty instead of keeping their older row (<see cref="StageRun.StageIndex"/> 2).</summary>
    public bool BlankPastTop { get; set; }

    public ushort EntryAt(int column, int row)
    {
        var tileRow = MapTileRow(column, row);
        if (tileRow is not { } r || _erased.Contains((column, r))) return 0;
        if (_written.TryGetValue((column, r), out var written)) return written;
        return _mapEntry(column, r);
    }

    public void Erase(int column, int row)
    {
        if (MapTileRow(column, row) is not { } r) return;
        _erased.Add((column, r));
        _written.Remove((column, r));
        Version++;
    }

    /// <summary>A write into a cell not fetched yet is lost (the original keeps it until the cell is fetched: Hypothesis, not
    /// reached).</summary>
    public void Write(int column, int row, ushort entry)
    {
        if (MapTileRow(column, row) is not { } r) return;
        _erased.Remove((column, r));
        _written[(column, r)] = entry;
        Version++;
    }

    /// <summary>The map tile row shown at tilemap (column, row), or null when that cell has not been fetched yet.</summary>
    public int? MapTileRow(int column, int row)
    {
        int metatileColumn = column >> 2, slot = row >> 2;
        int newest = (_scroll.Bg1Fetched - 1 - metatileColumn) >> 4;   // newest stage row fetched in this column
        if (newest < 0) return null;
        int n = newest - (((newest - (14 - slot)) % 16 + 16) % 16);
        if (n > _firstRowRead && BlankPastTop) return null;   // stage 3 ($1E62 = 2 fetches the negative offsets too): reads empty memory, the cell is 0 (replay 53,499)
        while (n > _firstRowRead) n -= 16;   // past the map's top nothing is fetched ($00:FACA): the cell keeps its older row
        if (n < 0) return null;
        int tileRow = 4 * (_firstRowRead - n) + (row & 3);
        return tileRow >= 0 && tileRow < _heightInTiles ? tileRow : null;
    }
}
