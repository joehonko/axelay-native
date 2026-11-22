namespace Axelay.RomTools;

/// <summary>
/// How stage 4's graphics, palette and stage data are set up (docs/stage4-findings.md section 8). Every address here was read in
/// the disassembly and checked against the video-memory dumps and palette rows of captures/stage4-20261107 unless marked.
/// </summary>
public static class Stage4Setup
{
    /// <summary>The stage index $1E62.</summary>
    public const int StageIndex = 3;

    /// <summary>The enemy sprite definitions stage 4 draws (M5 step 12o: the ripples objects make at the surface, $02:98E9, and the splash, pool-A type $08, $02:8835).</summary>
    public static readonly int[] EnemyDefinitions =
        [.. Enumerable.Range(0, 110).Select(i => 0x99DF + 4 * i), .. Enumerable.Range(0, 55).Select(i => 0xA66B + 4 * i), 0xE049, 0xE0A1];

    /// <summary>The bare pieces (no header) stage 4's bullets draw through $02:B276: pool A $0D's and others, $01:E065 + 4n.</summary>
    public static readonly int[] EnemyPieces = [.. Enumerable.Range(0, 7).Select(i => 0xE065 + 4 * i)];

    /// <summary>Stage 4 entry of the per-stage loader ($00:F3A0 entry 3): four data blocks into $7E:8000-$A37F and $7E:B000-$E51F,
    /// four BG tile blocks into $7F:8000-$E55F, then 32 KB from $7F:8000 uploaded to VRAM word $1000. RTL at $00:F63F.</summary>
    public const int LoaderStart = 0x00F5AA, LoaderEnd = 0x00F640;

    /// <summary>Stage 4's setup ($00:DD05 entry 3 = $00:DF64) after its JSR $00:DD13 (the side-view ship's tiles and sparks, as stage
    /// 2): ground table quarters $13:C64C, $13:C663, $13:C69F, $13:C6E6 to $7E:FC00-$FF00; the HUD font block $06:8000 again with its
    /// tiles 247-255 to VRAM word $57B8 (the water tiles: the font block's own, which stage 2 replaces with stars); the fixed sprite page
    /// $12:CF7B to word $7000; $12:EF32 with $100 bytes to word $6880 (sprite tiles 136-143) and $500 from + $200 to word $6980 (tiles
    /// 152-191). Then $2130 = 2, $2131 = $27 and colours 28-31 from $04:BA65 ($00:E026-$E04E).</summary>
    public const int SetupStart = 0x00DF69, SetupEnd = 0x00E026;

    /// <summary>The HUD font and the parts of $00:DD13 (stage 2's: ship tiles $0A:E29D to $7F:0000, sparks $0A:F65A to $7F:8000) and
    /// its shared tail $00:DD51 (sprite tiles 128-135 and 144-151, the $C00-byte copy to $7F:6000).</summary>
    public static readonly (int Start, int End)[] CommonLoads = [(0x00B730, 0x00B75B), (0x00DD13, 0x00DD33), (0x00DD51, 0x00DD8E)];

    /// <summary>The block whose first $100 bytes become sprite tiles 136-143 and bytes $200-$6FF tiles 152-191 (as stage 3's $0F:B180).</summary>
    public const int SpriteTilesBlock = 0x12EF32;
    public static readonly (int Offset, int Tile, int Count)[] SpriteUploads = [(0x000, 136, 8), (0x200, 152, 40)];

    /// <summary>The fixed sprite page (tiles 256-511): $12:CF7B ($00:DFC9).</summary>
    public const int FixedPageBlock = 0x12CF7B;

    /// <summary>The side-view ship's tiles and the sparks/explosion block, as stage 2 ($00:DD13).</summary>
    public const int ShipTilesBlock = 0x0AE29D, SparksBlock = 0x0AF65A;

    /// <summary>Colours 28-31 written by the setup from $04:BA65 into the palette buffer $7E:2238 ($00:E032-$E04E).</summary>
    public const int HudColours = 0x04BA65, HudColoursFirst = 28, HudColoursCount = 4;

    /// <summary>Colours the game changes while playing the first part of stage 4 (the capture's palette rows; writers not read yet,
    /// except 142, the ship pulse as on stage 1). Filled from the capture in step 12m.</summary>
    public static readonly int[] RunTimeColours = [81, 82, 83, 84, 85, 86, 113, 114, 115, 116, 117, 118, 142];

    /// <summary>Map and metatiles in bank $7E (stage 4's scroll routine $00:EBB2: both layers through the column fetch $00:F76D and
    /// the copy $00:F0E4): pages of 8 columns x 16 rows of metatiles (256 bytes, 16-byte rows top to bottom), pages one after another
    /// to the right. BG1 from $8000 ($082C = 0; the block ends at $9E7F, so rows 8-15 of page 30's columns 240-247 lie past it), BG2
    /// from $9F00 ($082C = $1F00, $01:8E63 entry 3; the block ends at $A37F: rows 8-15 of page 4 lie past it). One metatile table
    /// for both at $7E:B000 ($082E = 0), the first $440 bytes (metatiles 0-33) replaced by the second block.</summary>
    public const int Bg1Map = 0x8000, Bg1Pages = 31, Bg2Map = 0x9F00, Bg2Pages = 5, Metatiles = 0xB000, MapRows = 16;

    /// <summary>VRAM word where the BG1/BG2 tiles start (tile 0); BG2's 32x64 tilemap at word $4800 covers tiles 896-1023 of the
    /// $8000-byte upload; BG1's 64x64 tilemap at word 0.</summary>
    public const int BgTileWord = 0x1000, Bg2MapWord = 0x4800, Bg1MapWord = 0x0000;

    /// <summary>The loader's BG tiles reach $7F:E55F (tile 810); tiles 811-895 hold older $7F contents (not modelled: blank in the pack).</summary>
    public const int LoadedBgTiles = 811;

    /// <summary>BG3 (2 bpp, tiles at VRAM word $5000, 32x64 map at word $5800): the water. Rows 0-2 the HUD; rows 3-39 empty; rows 40-41
    /// the surface, copied every step by the stage routine $00:CC29 from <see cref="WaterSurface"/> + 128 x frame (frame = (($C2 + 1)
    /// & $0C) / 4, four frames of 2 rows x 32 entries, tiles $F8-$FF); rows 42-63 entry $3CF7 (tile 247, palette 7, priority). The
    /// tiles 247-255 are the HUD font block's ($06:8000 + $F70).</summary>
    public const int WaterSurface = 0x1EFBA6, WaterSurfaceRow = 40, WaterSurfaceFrames = 4, WaterBodyFirstRow = 42, WaterRows = 64;
    public const ushort WaterBodyEntry = 0x3CF7;
    public const int WaterFirstTile = 247, WaterTileCount = 9, FontBlock = 0x068000;

    public static LoadedMemory LoadMemory(SnesRom rom)
    {
        var memory = new LoadedMemory();
        foreach (var (start, end) in CommonLoads) LoadRoutines.Run(rom, LoadRoutines.Parse(rom, start, end), memory);
        LoadRoutines.Run(rom, LoadRoutines.Parse(rom, SetupStart, SetupEnd), memory);
        LoadRoutines.Run(rom, LoadRoutines.Parse(rom, LoaderStart, LoaderEnd), memory);
        return memory;
    }

    /// <summary>The 512-byte palette as stage 4 starts: request 0, colours 28-31 from the setup, then the stage list ($01:8E3F entry
    /// 3 = $01:8E20, applied after the setup at frame 61,271 in the capture; it rewrites 29-31).</summary>
    public static byte[] Palette(SnesRom rom)
    {
        var palette = new byte[512];
        Palettes.Apply(palette, Palettes.ReadList(rom, Palettes.RequestList(rom, 0)));
        for (int i = 0; i < HudColoursCount * 2; i++) palette[HudColoursFirst * 2 + i] = rom.Byte(HudColours >> 16, (HudColours & 0xFFFF) + i);
        Palettes.Apply(palette, Palettes.ReadList(rom, Palettes.StageList(rom, StageIndex)));
        return palette;
    }

    /// <summary>The ground table (BG1 tile numbers 0-1023) as the setup leaves it.</summary>
    public static byte[] Ground(LoadedMemory memory) => memory.Wram7E.AsSpan(0xFC00, ObjectTables.GroundTiles).ToArray();

    /// <summary>The four surface frames: 4 x 64 BG3 entries (rows 40 and 41, 32 entries each).</summary>
    public static ushort[] WaterSurfaceFrameEntries(SnesRom rom) =>
        Enumerable.Range(0, WaterSurfaceFrames * 64).Select(i => (ushort)rom.Word(WaterSurface >> 16, (WaterSurface & 0xFFFF) + 2 * i)).ToArray();

    /// <summary>The water's BG3 tiles 247-255 (2 bpp) from the HUD font block.</summary>
    public static byte[] WaterTiles(SnesRom rom) =>
        Lz.Decompress(rom, FontBlock >> 16, FontBlock & 0xFFFF).Data.AsSpan(WaterFirstTile * Tiles.Bytes2bpp, WaterTileCount * Tiles.Bytes2bpp).ToArray();
}
