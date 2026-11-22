namespace Axelay.RomTools;

/// <summary>
/// How stage 5's graphics, palette and stage data are set up (docs/stage5-findings.md section 8). Every address here was read in
/// the disassembly and checked against the video-memory dumps and palette rows of captures/stage5-20261108 unless marked.
/// </summary>
public static class Stage5Setup
{
    /// <summary>The stage index $1E62.</summary>
    public const int StageIndex = 4;

    /// <summary>Stage 5 entry of the per-stage loader ($00:F3A0 entry 4 = $00:F640): three data blocks into $7E:8000-$A7FF and
    /// $7E:B000-$E1BF, four BG tile blocks into $7F:8000-$E57F, then 32 KB from $7F:8000 uploaded to VRAM word $1000. RTL at $00:F6C6.</summary>
    public const int LoaderStart = 0x00F640, LoaderEnd = 0x00F6C7;

    /// <summary>Stage 5's setup ($00:DD05 entry 4 = $00:E057) after its JSR $00:DD33 (the ship's tiles and sparks, as stage 1) and
    /// JSR $00:DEB0 (the ground table cleared, as stage 1): the fixed sprite page $14:8000 to $7F:8000 and VRAM word $7000 ($2000
    /// bytes); $15:C056 to $7F:8000 with $400 bytes to word $6A00 (sprite tiles 160-191); then $00:AE7C with A = $30 (the wave table
    /// builder, step 12x), $3E = $8009 and $D2 = 10.</summary>
    public const int SetupStart = 0x00E05F, SetupEnd = 0x00E0BC;

    /// <summary>The parts shared with stage 1's setup ($00:DD8E): the HUD font, $00:DD33 (ship tiles $0A:ECBB, sparks $0C:EC88, sprite
    /// tiles 128-135 and 144-151) and $00:DEB0 (the ground quarters from $06:96E8, zeros).</summary>
    public static readonly (int Start, int End)[] CommonLoads = [(0x00B730, 0x00B75B), (0x00DD33, 0x00DD8E), (0x00DEB0, 0x00DEEF)];

    /// <summary>The block whose $400 bytes become sprite tiles 160-191 (VRAM word $6A00).</summary>
    public const int SpriteTilesBlock = 0x15C056;
    public static readonly (int Offset, int Tile, int Count)[] SpriteUploads = [(0x000, 160, 32)];

    /// <summary>The fixed sprite page (tiles 256-511): $14:8000 ($00:E05F).</summary>
    public const int FixedPageBlock = 0x148000;

    /// <summary>Map and metatiles in bank $7E: BG1 and BG2 are 8 metatiles wide (32x64 tilemaps at VRAM words $0000 and $0800), 16-byte
    /// rows in memory order (stage 1's BG2 format): BG1 rows $8000-$93FF (320 rows), BG2 rows $9400-$A7FF (320 rows); one metatile
    /// table at $7E:B000 for both (398 entries, $31C0 bytes).</summary>
    public const int Bg1Map = 0x8000, Bg1MapEnd = 0x9400, Bg2Map = 0x9400, Bg2MapEnd = 0xA800, Metatiles = 0xB000;

    /// <summary>VRAM words: BG tiles (tile 0) and the BG1 and BG2 tilemaps (32 x 64 tiles each; BG3 and the HUD as on stage 3: tiles at $5000, map at $5800).</summary>
    public const int BgTileWord = 0x1000, Bg1MapWord = 0x0000, Bg2MapWord = 0x0800;

    /// <summary>The loader's BG tiles reach $7F:E57F (tile 811, 812 tiles); tiles 812-1023 hold older $7F contents (not modelled: blank in the pack).</summary>
    public const int LoadedBgTiles = 812;

    /// <summary>The HUD colours 29-31 as the stage starts: $04:C25F, as on stage 3 (their writer is not read; Verified: the capture's values).</summary>
    public const int HudColours = 0x04C25F, HudColoursFirst = 29, HudColoursCount = 3;

    /// <summary>Colours the game changes while playing the first part of stage 5 (the capture's palette rows 82,560-86,500, written
    /// every few steps): 41-45 (the lava's cycle, 451 changes), 75-78 (226), 142 (the ship's pulse, 901). The script's palette lists
    /// and commands $23-$25 rewrite colours 176-255 (the capture shows them at 82,548, 82,557 and later: step 12ac).</summary>
    public static readonly int[] RunTimeColours = [41, 42, 43, 44, 45, 75, 76, 77, 78, 142];

    /// <summary>The enemy sprite definitions the ported stage 5 types draw (M5 step 12ac: the addresses <c>SpriteDefinitions.Missing</c> listed over the run to the stage clear; the boss's own are added with its picture).</summary>
    public static readonly int[] EnemyDefinitions =
    [
        0xC0F3, 0xC0FB, 0xC103, 0xC467, 0xC46B, 0xC46F, 0xDADF, 0xDAE3, 0xDAFF, 0xDB03, 
        0xBDA7, 0xBDAB, 0xBDAF, 0xBDB3, 0xBDB7, 0xBDBB, 0xBDBF, 0xBDC3, 0xBDC7, 0xBDCB, 0xBDCF, 0xBDD3, 0xBDD7, 0xBDDB, 0xBDDF, 0xBDE3, 0xC117, 0xC11B, 0xC11F, 0xC123, 0xC127, 0xC12B, 0xC12F, 0xC133, 0xC137, 0xC13B, 0xC13F, 0xC143, 0xC147, 0xC14B, 0xC14F, 0xC153, 0xC157, 0xC15B, 0xC15F, 0xC163, 0xC167, 0xC16B, 0xC16F, 0xC173, 0xC17B, 0xC17F, 0xC183, 0xC187, 0xC18B, 0xC18F, 0xDAA7, 0xDAAB, 0xDAB7, 0xDABB, 0xDACF, 0xDAD3, 0xDAD7, 0xDADB, 
        0xA96F, 0xA973, 0xA977, 0xA97B, 0xA97F, 0xA983, 0xA987, 0xA98B, 0xA98F, 0xA993, 0xA997, 0xA99B, 0xA99F, 0xA9A3, 0xA9A7, 0xA9AB,
        0xA9AF, 0xA9B3, 0xA9B7, 0xA9BB, 0xA9BF, 0xA9C3, 0xBD67, 0xBD6B, 0xBD6F, 0xBD73, 0xBD77, 0xBD7B, 0xBD7F, 0xBD83, 0xBD87, 0xBD8B,
        0xBD8F, 0xBD93, 0xBD97, 0xBD9B, 0xBD9F, 0xBDA3, 0xBDEB, 0xBDEF, 0xBDF3, 0xBDF7, 0xBDFB, 0xBDFF, 0xBE03, 0xBE07, 0xBE0B, 0xBE0F,
        0xBE13, 0xC0AB, 0xC0AF, 0xC0B3, 0xC0B7, 0xC0BB, 0xC0BF, 0xC0C3, 0xC0C7, 0xC0CB, 0xC0CF, 0xC0D3, 0xC0D7, 0xC0DF, 0xC0E3, 0xC0E7,
        0xC0EB, 0xC0EF, 0xC0F7, 0xC0FF, 0xC107, 0xC10B, 0xC10F, 0xC113, 0xC433, 0xC437, 0xC43B, 0xC43F, 0xC443, 0xC447, 0xC44B, 0xC44F,
        0xC453, 0xC457, 0xC45B, 0xC45F, 0xC463, 0xC47B, 0xD7AF, 0xD7B3, 0xD7B7, 0xD7BB, 0xD7BF, 0xD7C7, 0xD7CB, 0xD7CF, 0xD7D3, 0xD7D7,
        0xD7DB, 0xD7DF, 0xD7E3, 0xD7E7, 0xD7EB, 0xD7EF, 0xD7F3, 0xD7F7, 0xD7FB, 0xD7FF, 0xD80B, 0xD80F, 0xD813, 0xD817, 0xD81B, 0xD81F,
        0xD823, 0xD827, 0xD82B, 0xD82F, 0xD833, 0xDA8F, 0xDA93, 0xDAAF, 0xDAB3, 0xDAE7, 0xDAEB, 0xF63E, 0xF642, 0xF646, 0xF64A, 0xF64E, 0xF652, 0xF656, 0xF65A, 0xF65E, 0xF662, 0xF666, 0xF66A, 0xF66E, 0xF672, 0xF676,
    ];

    /// <summary>The 512-byte palette as stage 5 starts: request 0, the stage list ($01:8E3F entry 4 = $01:8E29), colours 29-31 from
    /// $04:C25F. Verified against the capture at 82,547 (play starts) except colours 209-255, which hold what stage 4 left (the
    /// script's commands $24 and $25 and list 5 replace them as the stage goes on).</summary>
    public static byte[] Palette(SnesRom rom)
    {
        var palette = new byte[512];
        Palettes.Apply(palette, Palettes.ReadList(rom, Palettes.RequestList(rom, 0)));
        Palettes.Apply(palette, Palettes.ReadList(rom, Palettes.StageList(rom, StageIndex)));
        for (int i = 0; i < HudColoursCount * 2; i++) palette[HudColoursFirst * 2 + i] = rom.Byte(HudColours >> 16, (HudColours & 0xFFFF) + i);
        return palette;
    }

    public static LoadedMemory LoadMemory(SnesRom rom)
    {
        var memory = new LoadedMemory();
        foreach (var (start, end) in CommonLoads) LoadRoutines.Run(rom, LoadRoutines.Parse(rom, start, end), memory);
        LoadRoutines.Run(rom, LoadRoutines.Parse(rom, SetupStart, SetupEnd), memory);
        LoadRoutines.Run(rom, LoadRoutines.Parse(rom, LoaderStart, LoaderEnd), memory);
        return memory;
    }

    /// <summary>The ground table (BG1 tile numbers 0-1023) as the setup leaves it (all zeros; the script's sub-command $0A fills it).</summary>
    public static byte[] Ground(LoadedMemory memory) => memory.Wram7E.AsSpan(0xFC00, ObjectTables.GroundTiles).ToArray();
}
