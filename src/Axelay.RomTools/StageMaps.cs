namespace Axelay.RomTools;

/// <summary>One tilemap entry as the SNES stores it: tile number, palette row, priority, flips.</summary>
public readonly record struct TileEntry(ushort Value)
{
    public int Tile => Value & 0x3FF;
    public int Palette => (Value >> 10) & 7;
    public bool Priority => (Value & 0x2000) != 0;
    public bool FlipX => (Value & 0x4000) != 0;
    public bool FlipY => (Value & 0x8000) != 0;
}

/// <summary>One cell of a stage map: a metatile number and how the 4x4 block is turned.</summary>
public readonly record struct MapCell(ushort Word)
{
    public int Metatile => Word & 0x7FF;
    public bool MirrorX => (Word & 0x8000) != 0;
    public bool FlipY => (Word & 0x4000) != 0;
}

/// <summary>
/// A stage map layer (docs/stage-data-findings.md sections 2, 5, 6). Metatile = 4x4 finished tilemap entries (32 bytes, row
/// by row) at <see cref="TableStart"/> + 32 x number in bank $7E. Map word: bits 0-10 metatile, bit 15 horizontal mirror
/// (columns reversed, every entry's X flip toggled), bit 14 vertical flip (rows reversed, Y flip toggled), as the copy
/// routines at $00:F132 / $00:EE88 do. Rows are kept in memory order: row 0 = lowest address = the far end of the stage;
/// the game reads from the last row backwards.
/// </summary>
public sealed class StageLayer
{
    public required string Name { get; init; }
    public required int WidthInMetatiles { get; init; }
    public required int TableStart { get; init; }
    public required MapCell[][] Rows { get; init; }

    /// <summary>Work-RAM image of bank $7E the metatiles are read from.</summary>
    public required byte[] Wram { get; init; }

    public int RowCount => Rows.Length;

    public TileEntry[] RawMetatile(int number)
    {
        var entries = new TileEntry[16];
        int address = (number * 32 + TableStart) & 0xFFFF;
        for (int i = 0; i < 16; i++)
        {
            int a = (address + i * 2) & 0xFFFF;
            entries[i] = new TileEntry((ushort)(Wram[a] | Wram[(a + 1) & 0xFFFF] << 8));
        }
        return entries;
    }

    /// <summary>The 16 entries of a cell as they reach the tilemap.</summary>
    public TileEntry[] Expand(MapCell cell)
    {
        var raw = RawMetatile(cell.Metatile);
        var result = new TileEntry[16];
        ushort toggle = (ushort)((cell.FlipY ? 0x8000 : 0) | (cell.MirrorX ? 0x4000 : 0));
        for (int r = 0; r < 4; r++)
            for (int c = 0; c < 4; c++)
            {
                int sr = cell.FlipY ? 3 - r : r, sc = cell.MirrorX ? 3 - c : c;
                result[r * 4 + c] = new TileEntry((ushort)(raw[sr * 4 + sc].Value ^ toggle));
            }
        return result;
    }

    /// <summary>Tilemap entry at tile (x, y) of the whole layer, y = 0 at the top of row 0.</summary>
    public TileEntry EntryAt(int x, int y) => Expand(Rows[y / 4][x / 4])[(y % 4) * 4 + x % 4];
}

public static class StageMaps
{
    /// <summary>
    /// Stage 1 layers from the loaded work RAM. BG1: map $7E:7000-$95FF, 64 tiles wide, 256-byte pages of 8 rows of the right
    /// half (columns 32-63) followed by the same 8 rows of the left half; metatiles at $7E:AF80. BG2: map $7E:9600-$AF7F,
    /// 32 tiles wide, 16-byte rows; metatiles at $7E:DF80. (Verified against 46 tilemap copies of a headless capture.)
    /// BG1's fetch ($00:FACA, base $0828 = $25F0) reads down to $7E:7000 before the final boss: $7500-$77FF is the stage's
    /// end, $7000-$74FF zero (metatile 0, empty) (Verified: a capture watch at frame 10,315 shows a fetch of $7E:775A).
    /// </summary>
    public static (StageLayer Bg1, StageLayer Bg2) Stage1(byte[] wram7E)
    {
        var bg1 = new MapCell[(0x9600 - 0x7000) / 32][];
        for (int r = 0; r < bg1.Length; r++)
        {
            bg1[r] = new MapCell[16];
            int page = 0x7000 + (r / 8) * 256 + (r % 8) * 16;
            for (int c = 0; c < 8; c++)
            {
                bg1[r][c] = new MapCell(Word(wram7E, page + 0x80 + c * 2));
                bg1[r][8 + c] = new MapCell(Word(wram7E, page + c * 2));
            }
        }
        var bg2 = new MapCell[(0xAF80 - 0x9600) / 16][];
        for (int r = 0; r < bg2.Length; r++)
        {
            bg2[r] = new MapCell[8];
            for (int c = 0; c < 8; c++) bg2[r][c] = new MapCell(Word(wram7E, 0x9600 + r * 16 + c * 2));
        }
        return (new StageLayer { Name = "bg1", WidthInMetatiles = 16, TableStart = 0xAF80, Rows = bg1, Wram = wram7E },
                new StageLayer { Name = "bg2", WidthInMetatiles = 8, TableStart = 0xDF80, Rows = bg2, Wram = wram7E });
    }

    /// <summary>
    /// Stage 2 layers (side view, docs/stage2-findings.md section 8): the map is pages of 8 x 8 metatiles (128 bytes, 16-byte
    /// rows top to bottom), pages one after another to the right, as the fetch $00:C3E5 reads them. Rows here are screen rows
    /// (8, top to bottom) and columns run from the stage start (column 0, left) to the right. (Verified against the
    /// tilemaps in the capture's video-memory dumps.)
    /// </summary>
    public static (StageLayer Bg1, StageLayer Bg2) Stage2(byte[] wram7E) =>
        (SideView("bg1", wram7E, Stage2Setup.Bg1Map, Stage2Setup.Bg1Pages, Stage2Setup.Bg1Metatiles),
         SideView("bg2", wram7E, Stage2Setup.Bg2Map, Stage2Setup.Bg2Pages, Stage2Setup.Bg2Metatiles));

    /// <summary>
    /// Stage 3 layers (top view, docs/stage3-findings.md section 8): both in stage 1's BG1 format (16 metatiles wide, 256-byte
    /// pages of 8 rows, left half at + $80), map words at $7E:8000 + offset; BG1 rows $8000-$A2FF, BG2 rows $A300-$B6FF, one
    /// metatile table at $7E:B700. Rows in memory order, read from the last row back. (Verified against the tilemaps in the
    /// capture's video-memory dumps.)
    /// </summary>
    public static (StageLayer Bg1, StageLayer Bg2) Stage3(byte[] wram7E) =>
        (TopView("bg1", wram7E, Stage3Setup.Bg1Map, Stage3Setup.Bg1MapEnd, Stage3Setup.Metatiles),
         TopView("bg2", wram7E, Stage3Setup.Bg2Map, Stage3Setup.Bg2MapEnd, Stage3Setup.Metatiles));


    /// <summary>
    /// Stage 4 layers (side view, docs/stage4-findings.md section 8): pages of 8 columns x 16 rows of metatiles (256 bytes, 16-byte
    /// rows top to bottom), pages one after another to the right, as the column fetch $00:F76D reads them (the 64-tile-high tilemaps).
    /// BG1 from $7E:8000 (31 pages), BG2 from $7E:9F00 (5 pages, its columns repeat every 4); one metatile table at $7E:B000.
    /// (Verified against the tilemaps in the capture's video-memory dumps.)
    /// </summary>
    public static (StageLayer Bg1, StageLayer Bg2) Stage4(byte[] wram7E) =>
        (SideView("bg1", wram7E, Stage4Setup.Bg1Map, Stage4Setup.Bg1Pages, Stage4Setup.Metatiles, Stage4Setup.MapRows),
         SideView("bg2", wram7E, Stage4Setup.Bg2Map, Stage4Setup.Bg2Pages, Stage4Setup.Metatiles, Stage4Setup.MapRows));

    /// <summary>
    /// Stage 5 layers (top view, docs/stage5-findings.md section 8): both 8 metatiles wide with 16-byte rows in memory order (stage
    /// 1's BG2 format, tilemaps of 32 x 64 tiles at VRAM words $0000 and $0800); BG1 rows $7E:8000-$93FF (320), BG2 rows $9400-$A7FF
    /// (320), one metatile table at $7E:B000. Row 0 = lowest address = the far end. (Verified against the tilemaps in the capture's
    /// video-memory dumps: every aligned 4-tile row that no enemy or fetch was writing.)
    /// </summary>
    public static (StageLayer Bg1, StageLayer Bg2) Stage5(byte[] wram7E) =>
        (Linear("bg1", wram7E, Stage5Setup.Bg1Map, Stage5Setup.Bg1MapEnd, Stage5Setup.Metatiles),
         Linear("bg2", wram7E, Stage5Setup.Bg2Map, Stage5Setup.Bg2MapEnd, Stage5Setup.Metatiles));

    /// <summary>
    /// Stage 6's layers for the space part (side view, docs/stage6-findings.md section 8): pages of 8 columns x 16 rows of metatiles
    /// as stage 4, BG1 from $7E:8000 and BG2 from $7E:8F80 (12 pages each, the same block), metatiles $7E:B000. (Verified against the
    /// 64 x 64 tilemaps of the capture's dumps at the start; the base part's 32 x 64 maps: step 12ah.)
    /// </summary>
    public static (StageLayer Bg1, StageLayer Bg2) Stage6(byte[] wram7E) =>
        (SideView("bg1", wram7E, Stage6Setup.Bg1Map, Stage6Setup.MapPages, Stage6Setup.Metatiles, Stage6Setup.MapRows),
         SideView("bg2", wram7E, Stage6Setup.Bg2Map, Stage6Setup.MapPages, Stage6Setup.Metatiles, Stage6Setup.MapRows));

    /// <summary>
    /// Stage 6's layers for the base part (side view, docs/stage6-findings.md section 9): stage 2's format, pages of 8 columns x 8 rows of
    /// metatiles (128 bytes, 16-byte rows top to bottom) from page 15 on (column 0 here = stage column 120, position 3,840): BG1 at
    /// $7E:8000 + page x 128 (27 pages), BG2 at $7E:8D80 + page x 128 (3 pages); metatiles $7E:B000. Use the memory of
    /// <see cref="Stage6Setup.LoadBaseMemory"/>. (Verified against the 64 x 32 tilemaps of the dumps 106,200-114,600.)
    /// </summary>
    public static (StageLayer Bg1, StageLayer Bg2) Stage6Base(byte[] wram7E) =>
        (SideViewFrom("base-bg1", wram7E, Stage6Setup.Bg1Map, Stage6Setup.BaseFirstPage, Stage6Setup.Bg1BasePages, Stage6Setup.BaseMetatiles, Stage6Setup.BaseMapRows),
         SideViewFrom("base-bg2", wram7E, Stage6Setup.Bg1Map + Stage6Setup.Bg2BaseOffset, Stage6Setup.BaseFirstPage, Stage6Setup.Bg2BasePages, Stage6Setup.BaseMetatiles, Stage6Setup.BaseMapRows));

    private static StageLayer SideViewFrom(string name, byte[] wram7E, int map, int firstPage, int pages, int tableStart, int height)
    {
        var rows = new MapCell[height][];
        for (int r = 0; r < height; r++)
        {
            rows[r] = new MapCell[pages * 8];
            for (int c = 0; c < pages * 8; c++) rows[r][c] = new MapCell(Word(wram7E, map + (firstPage + c / 8) * height * 16 + r * 16 + (c % 8) * 2));
        }
        return new StageLayer { Name = name, WidthInMetatiles = pages * 8, TableStart = tableStart, Rows = rows, Wram = wram7E };
    }

    private static StageLayer Linear(string name, byte[] wram7E, int start, int end, int tableStart)
    {
        var rows = new MapCell[(end - start) / 16][];
        for (int r = 0; r < rows.Length; r++)
        {
            rows[r] = new MapCell[8];
            for (int c = 0; c < 8; c++) rows[r][c] = new MapCell(Word(wram7E, start + r * 16 + c * 2));
        }
        return new StageLayer { Name = name, WidthInMetatiles = 8, TableStart = tableStart, Rows = rows, Wram = wram7E };
    }
    private static StageLayer TopView(string name, byte[] wram7E, int start, int end, int tableStart)
    {
        var rows = new MapCell[(end - start) / 32][];
        for (int r = 0; r < rows.Length; r++)
        {
            rows[r] = new MapCell[16];
            int page = start + (r / 8) * 256 + (r % 8) * 16;
            for (int c = 0; c < 8; c++)
            {
                rows[r][c] = new MapCell(Word(wram7E, page + 0x80 + c * 2));
                rows[r][8 + c] = new MapCell(Word(wram7E, page + c * 2));
            }
        }
        return new StageLayer { Name = name, WidthInMetatiles = 16, TableStart = tableStart, Rows = rows, Wram = wram7E };
    }

    private static StageLayer SideView(string name, byte[] wram7E, int map, int pages, int tableStart, int height = 8)
    {
        var rows = new MapCell[height][];
        for (int r = 0; r < height; r++)
        {
            rows[r] = new MapCell[pages * 8];
            for (int c = 0; c < pages * 8; c++) rows[r][c] = new MapCell(Word(wram7E, map + (c / 8) * height * 16 + r * 16 + (c % 8) * 2));
        }
        return new StageLayer { Name = name, WidthInMetatiles = pages * 8, TableStart = tableStart, Rows = rows, Wram = wram7E };
    }

    private static ushort Word(byte[] b, int a) => (ushort)(b[a] | b[a + 1] << 8);
}
