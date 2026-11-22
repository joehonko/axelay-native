namespace Axelay.RomTools;

/// <summary>
/// How stage 2's graphics, palette and stage data are set up (docs/stage2-findings.md section 8). Every address here was
/// read in the disassembly and checked against the video-memory dumps and palette rows of captures/stage2-20261025, except
/// the ground table (ROM read only).
/// </summary>
public static class Stage2Setup
{
    /// <summary>The stage index $1E62.</summary>
    public const int StageIndex = 1;

    /// <summary>Stage 2 entry of the per-stage loader ($00:F3A0 entry 1): five data blocks into $7E:8000-$967F and
    /// $7E:B000-$D17F, four BG tile blocks into $7F:8000-$FFFF, then 32 KB uploaded to VRAM word $0000. RTL at $00:F4F5.</summary>
    public const int LoaderStart = 0x00F451, LoaderEnd = 0x00F4F6;

    /// <summary>Stage 2's setup ($00:DD05 entry 1 = $00:DDD7, after its JSR $00:DD13): ground table quarters to $7E:FC00-$FFFF,
    /// the fixed sprite page $0E:8000 to VRAM word $7000, the star tiles $0D:FACF to word $57B8 (BG3 tiles 247-255), the BG3
    /// map $0E:C31C to word $5880. The HUD font ($00:B730-$B75B) is loaded before it (the star tiles replace font tiles 247-255).</summary>
    public const int SetupStart = 0x00DDDC, SetupEnd = 0x00DE82;

    public static readonly (int Start, int End)[] CommonLoads = [(0x00B730, 0x00B75B)];

    /// <summary>Colours 28-31 written by the setup from $01:86F4 ($00:DE86-$DE9E).</summary>
    public const int HudColours = 0x0186F4, HudColoursFirst = 28, HudColoursCount = 4;

    /// <summary>Colours the game changes while playing stage 2 (seen in the capture's palette rows, 17,800-29,700): 42-45,
    /// 62-63, 94, 104, 111 (stage effects, writers not read yet) and 142 (8.14, the ship pulse as on stage 1).</summary>
    public static readonly int[] RunTimeColours = [42, 43, 44, 45, 62, 63, 94, 104, 111, 142];

    /// <summary>Map and metatile blocks in bank $7E (stage2-findings section 8): BG1 map 31 pages from $8000, metatiles at
    /// $B000 ($082E = 0); BG2 map 14 pages from $8F80 ($082C), metatiles at $C6E0 ($082E = $16E0, table $01:8E63 entry 1).</summary>
    public const int Bg1Map = 0x8000, Bg1Pages = 31, Bg1Metatiles = 0xB000;
    public const int Bg2Map = 0x8F80, Bg2Pages = 14, Bg2Metatiles = 0xC6E0;

    /// <summary>BG3: the star tiles (9 tiles of 2 bpp from BG3 tile 247) and the starfield map rows 4-31 (32 entries each),
    /// the first $700 bytes of the $800 the setup uploads (the rest lands in the $5C00 map, rewritten while playing).</summary>
    public const int StarTilesBlock = 0x0DFACF, StarMapBlock = 0x0EC31C;
    public const int StarFirstTile = 247, StarTileCount = 9, StarFirstRow = 4, StarRows = 28;

    /// <summary>The fixed sprite page (tiles 256-511) and the block whose parts become the sparks (sprite tiles 128-135 and
    /// 144-151 from + $1000 and + $1200, as on stage 1) and the ship's explosion frames ($00:DD13, $00:DD51-$DD8B).</summary>
    public const int FixedPageBlock = 0x0E8000, SparksBlock = 0x0AF65A, ShipTilesBlock = 0x0AE29D;

    /// <summary>The boss's mode-7 tiles: script data list $01:E9C4 (kind 1, $00:831E) unpacks $0D:9EC8 with the ring
    /// decompressor (<see cref="RingLz"/>) to $7F:C000; boss state 3 ($03:EC7E, $03:F92E) uploads the first $35C0 bytes
    /// (215 tiles) to the high bytes of VRAM words 0-$35BF.</summary>
    public const int BossTilesBlock = 0x0D9EC8, BossTileBytes = 0x35C0;

    /// <summary>VRAM word where the BG1/BG2 tiles start on stage 2 (tile 0).</summary>
    public const int BgTileWord = 0x0000;

    /// <summary>VRAM word of BG2's 64x32 tilemap in stage 2's mode-1 sections (`y` rows, docs/stage2-findings.md section 8).</summary>
    public const int Bg2MapWord = 0x4000;

    /// <summary>Definitions only the side-view ship and its objects draw (M5 step 4, docs/ship-findings.md section 9), as
    /// <see cref="Stage1Setup.PlayerObjectDefinitions"/>: address, piece size (8 for $02:B2B2/$B2CB), use, weapon id.</summary>
    public static readonly (int Address, int Size, string Use, int Weapon)[] SideViewDefinitions =
    [
        (0x8781, 16, "side-view ship ($02:B143)", 0), (0xDE9D, 8, "side-view ship's engine flame ($02:B2B2)", 0),
        (0xDEED, 8, "side-view type 4 straight shot", 0), (0xDEF1, 8, "side-view type 5 shot", 0), (0xDEF5, 8, "side-view type 5 shot", 0),
        .. Enumerable.Range(0, 4).Select(i => (0x879D + 4 * i, 16, "side-view type 7 shot by +16", 2)),
    ];

    /// <summary>Enemy definitions (bank $01, 16x16 pieces) the ported stage 2 code draws ($02:B143, $02:B19B) over the whole stage 2
    /// capture (M5 step 9d: the game's run driven by captures/stage2-20261025, the addresses <c>SpriteDefinitions.Missing</c> listed;
    /// grows if a later run asks for more): type $17 ($8CC9-), the boss $71 and its parts ($9EC7-$9F83), the other types ($A223-$A37B).</summary>
    public static readonly int[] EnemyDefinitions =
    [
        0x8CC9, 0x8CCD, 0x8CD1, 0x8CD5,
        0x9EC7, 0x9ECB, 0x9ECF, 0x9ED3, .. Enumerable.Range(0, 12).Select(i => 0x9EE3 + 4 * i), .. Enumerable.Range(0, 6).Select(i => 0x9F17 + 4 * i),
        .. Enumerable.Range(0, 12).Select(i => 0x9F3B + 4 * i), .. Enumerable.Range(0, 6).Select(i => 0x9F6F + 4 * i),
        .. Enumerable.Range(0, 81).Select(i => 0xA223 + 4 * i), 0xA377, 0xA37B,
    ];

    /// <summary>Bare pieces (no definition header) stage 2's flat bullet routine $02:B276 reads directly: pool A $0F's frames (table
    /// frames0F, $01:EF29-$EF31) and the boss's casings ($01:EFBD-$EFC5).</summary>
    public static readonly int[] EnemyPieces = [0xEF29, 0xEF2D, 0xEF31, 0xEFBD, 0xEFC1, 0xEFC5];

    public static LoadedMemory LoadMemory(SnesRom rom)
    {
        var memory = new LoadedMemory();
        foreach (var (start, end) in CommonLoads) LoadRoutines.Run(rom, LoadRoutines.Parse(rom, start, end), memory);
        LoadRoutines.Run(rom, LoadRoutines.Parse(rom, SetupStart, SetupEnd), memory);
        LoadRoutines.Run(rom, LoadRoutines.Parse(rom, LoaderStart, LoaderEnd), memory);
        return memory;
    }

    /// <summary>The 512-byte palette as stage 2 starts: request 0, the stage list ($01:8E3F entry 1), colours 28-31.</summary>
    public static byte[] Palette(SnesRom rom)
    {
        var palette = new byte[512];
        Palettes.Apply(palette, Palettes.ReadList(rom, Palettes.RequestList(rom, 0)));
        Palettes.Apply(palette, Palettes.ReadList(rom, Palettes.StageList(rom, StageIndex)));
        for (int i = 0; i < HudColoursCount * 2; i++) palette[HudColoursFirst * 2 + i] = rom.Byte(HudColours >> 16, (HudColours & 0xFFFF) + i);
        return palette;
    }

    /// <summary>The ground table (BG1 tile numbers 0-1023) as the setup leaves it.</summary>
    public static byte[] Ground(LoadedMemory memory) => memory.Wram7E.AsSpan(0xFC00, ObjectTables.GroundTiles).ToArray();

    /// <summary>The starfield map rows 4-31 (28 x 32 BG3 entries, row by row).</summary>
    public static ushort[] StarMap(SnesRom rom)
    {
        var data = Lz.Decompress(rom, StarMapBlock >> 16, StarMapBlock & 0xFFFF).Data;
        return Enumerable.Range(0, StarRows * 32).Select(i => (ushort)(data[i * 2] | data[i * 2 + 1] << 8)).ToArray();
    }

    public static byte[] StarTiles(SnesRom rom) =>
        Lz.Decompress(rom, StarTilesBlock >> 16, StarTilesBlock & 0xFFFF).Data.AsSpan(0, StarTileCount * Tiles.Bytes2bpp).ToArray();
}
