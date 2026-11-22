using Axelay.Core.Objects;

namespace Axelay.Core.Stage;

/// <summary>
/// BG1's RAM tilemap on a side-view stage ($7E:4000: 64 entries per row, 32 rows; docs/ship-findings.md section 9), as the
/// ground checks read it. The scroll's BG1 fetch ($00:F838 with $B0 = $080C and the counter $0808, <see cref="StageScroll.Bg1Fetched"/>)
/// writes one metatile per 4 pixels the stage position moves ($00:C3E5 -> $00:F0E4): metatile k is map column k >> 3, row k &amp; 7, and lands in tile
/// columns 4 x ((column + 12) mod 16) on, rows 4 x row on. While a palette request is set ($D2 != 0), metatiles whose RAM offset
/// falls in [<see cref="ProtectFrom"/>, <see cref="ProtectTo"/>) are not written (the planet band of stage 2 sets $0830/$0832).
/// </summary>
/// Stage 4 ($00:F76D, <paramref name="metatileRows"/> = 16): 64 rows, metatile k is map column k >> 4, row k &amp; 15, placed the same way.
public sealed class SideViewGround(Func<int, int, ushort> mapEntry, int mapWidthInTiles, int metatileRows = 8) : IGroundTiles
{
    public const int Columns = 64;

    /// <summary>Tile rows of the RAM tilemap.</summary>
    public int Rows { get; } = metatileRows * 4;

    private readonly ushort[] _entries = new ushort[Columns * metatileRows * 4];

    /// <summary>$0808: the next metatile the fetch writes.</summary>
    public int Fetched { get; private set; }

    /// <summary>$0830/$0832: RAM offsets (row bits and column byte) the fetch skips while a request is set (signed compares).</summary>
    public short ProtectFrom { get; set; }
    public short ProtectTo { get; set; }

    /// <summary>When set, every cell written is noted here (tile column, tile row): what <see cref="Bg1VideoMemory"/> copies (stage 4).</summary>
    public List<(int Column, int Row)>? Changes { get; set; }

    /// <summary>Counts the changes (a renderer copies the tilemap only when it moved on).</summary>
    public int Version { get; private set; }

    /// <summary>A copy of the RAM tilemap (64 entries per row, <see cref="Rows"/> rows).</summary>
    public ushort[] Snapshot() => (ushort[])_entries.Clone();

    public ushort EntryAt(int column, int row) => row >= 0 && row < Rows ? _entries[row * Columns + (column & 63)] : (ushort)0;

    public void Erase(int column, int row) => Write(column, row, 0);

    /// <summary>Stage 6's base part: the RAM tilemap as <paramref name="previous"/> left it (its first <see cref="Rows"/> rows), the fetch going on from <paramref name="fetched"/>.</summary>
    public void Continue(SideViewGround previous, int fetched)
    {
        for (int row = 0; row < Rows; row++)
            for (int column = 0; column < Columns; column++) _entries[row * Columns + column] = previous.EntryAt(column, row);
        Fetched = fetched;
        Version++;
    }

    public void Write(int column, int row, ushort entry)
    {
        if (row >= 0 && row < Rows)
        {
            _entries[row * Columns + (column & 63)] = entry;
            Version++;
            Changes?.Add((column & 63, row));
        }
    }

    /// <summary>$00:F838 for BG1: writes the metatiles the scroll fetched since the last call (<see cref="StageScroll.Bg1Fetched"/>, which
    /// keeps the count), with the palette request as it was during the scroll (the previous step's).</summary>
    public void CatchUp(int fetched, int request)
    {
        for (int n = 0; Fetched != fetched; n++)
        {
            if (n == 0x4000) throw new InvalidOperationException($"the fetch count {fetched} is not reachable from {Fetched}");
            WriteMetatile(request);
            Fetched &= 0x3FFF;
        }
    }

    // $00:C3E5: metatile Fetched into the tilemap, unless it is protected
    private void WriteMetatile(int request)
    {
        int k = Fetched++;
        Version++;
        int column = k / metatileRows, row = k % metatileRows;
        int firstTile = ((column & 15) * 4 + 48) & 63;
        short offset = (short)(row << 9 | firstTile * 2);
        if (request != 0 && offset >= ProtectFrom && offset < ProtectTo) return;
        for (int y = 0; y < 4; y++)
            for (int x = 0; x < 4; x++)
            {
                int mapX = column * 4 + x;
                // past the map's end the original reads on into the data after it (BG2's map): not modelled, 0 here
                ushort entry = mapX < mapWidthInTiles ? mapEntry(mapX, row * 4 + y) : (ushort)0;
                _entries[(row * 4 + y) * Columns + firstTile + x] = entry;
                Changes?.Add((firstTile + x, row * 4 + y));
            }
    }
}
