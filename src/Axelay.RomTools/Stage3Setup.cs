namespace Axelay.RomTools;

/// <summary>
/// How stage 3's graphics, palette and stage data are set up (docs/stage3-findings.md section 8). Every address here was read in
/// the disassembly and checked against the video-memory dumps and palette rows of captures/stage3-20261101 unless marked.
/// </summary>
public static class Stage3Setup
{
    /// <summary>The stage index $1E62.</summary>
    public const int StageIndex = 2;

    /// <summary>Stage 3 entry of the per-stage loader ($00:F3A0 entry 2): seven data blocks into $7E:8000-$E3BF, three BG tile
    /// blocks into $7F:8000-$935F, $7F:BAA0-$BFFF and $7F:C000-$CDFF, then 24 KB from $7F:8000 uploaded to VRAM word $2000 (as
    /// stage 1). RTL at $00:F5A9.</summary>
    public const int LoaderStart = 0x00F4F6, LoaderEnd = 0x00F5AA;

    /// <summary>Stage 3's setup ($00:DD05 entry 2 = $00:DEEF) after its JSR $00:DD33 (the ship's tiles and sparks, as stage 1) and
    /// JSR $00:DEB0 (the ground table cleared, as stage 1): $0F:B180 to $7F:8000 with $100 bytes to VRAM word $6880 (sprite tiles
    /// 136-143) and $500 bytes from + $200 to word $6980 (tiles 152-191); the fixed sprite page $0F:9DE2 to $7F:8000 and word $7000.
    /// It runs before the loader, so $7F:9360-$9FFF keep the fixed page's tail: BG tiles 155-255.</summary>
    public const int SetupStart = 0x00DEF7, SetupEnd = 0x00DF63;

    /// <summary>The parts shared with stage 1's setup ($00:DD8E): $00:DD33 (ship tiles $0A:ECBB to $7F:0000, sparks $0C:EC88 to
    /// $7F:8000, sprite tiles 128-135 and 144-151) and $00:DEB0 (the four ground quarters from $06:96E8, zeros); the HUD font.</summary>
    public static readonly (int Start, int End)[] CommonLoads = [(0x00B730, 0x00B75B), (0x00DD33, 0x00DD8E), (0x00DEB0, 0x00DEEF)];

    /// <summary>The block whose first $100 bytes become sprite tiles 136-143 and bytes $200-$6FF tiles 152-191.</summary>
    public const int SpriteTilesBlock = 0x0FB180;
    public static readonly (int Offset, int Tile, int Count)[] SpriteUploads = [(0x000, 136, 8), (0x200, 152, 40)];

    /// <summary>The fixed sprite page (tiles 256-511): $0F:9DE2 ($00:DF30; script tile loads $24 and $75 load it again).</summary>
    public const int FixedPageBlock = 0x0F9DE2;

    /// <summary>BG tiles the loader does not fill: 155-255 hold the fixed page's tail (Verified: equal in the dumps); 256-468 and
    /// 624-767 hold older $7F contents of unknown origin (not stage 2's BG tiles; Hypothesis: not visible before the script's tile
    /// loads replace them). The pack fills only the first range.</summary>
    public const int FixedTailFirstTile = 155, FixedTailLastTile = 255;

    /// <summary>Map and metatiles in bank $7E (both layers use the top-view fetch $00:FACA with map words at $7E:8000 + offset,
    /// $00:F0E4): BG1 rows $8000-$A2FF (280 rows, the first read is the last, base $0828 = $22F0), BG2 rows $A300-$B6FF (160 rows,
    /// base $082A = $36F0; $01:8E4B entry 2); one metatile table for both at $7E:B700 ($082E = $0700: $00:EA7C for BG1, $01:8E63
    /// entry 2 for BG2), 358 entries from four blocks.</summary>
    public const int Bg1Map = 0x8000, Bg1MapEnd = 0xA300, Bg2Map = 0xA300, Bg2MapEnd = 0xB700, Metatiles = 0xB700;

    /// <summary>The HUD colours 29-31 as the stage starts: $04:C25F as on stage 1 (their writer is not read; seen in the capture).</summary>
    public const int HudColours = 0x04C25F, HudColoursFirst = 29, HudColoursCount = 3;

    /// <summary>Colours the game changes while playing the first part of stage 3 (the capture's palette rows 42,900-45,000): 40-44 and
    /// 68-70 (stage effects, writers not read yet) and 142 (8.14, the ship pulse as on stage 1). Later parts change more (script
    /// lists, the bosses): step 12i.</summary>
    public static readonly int[] RunTimeColours = [40, 41, 42, 43, 44, 68, 69, 70, 142];

    /// <summary>The sky colours: HDMA channel 5 -> $2122 (CGRAM colour 0 per line, channel 4 sets the address) from $1E:FB04 (stage 1:
    /// $1E:FAB7).</summary>
    public const int SkyTable = 0x1EFB04;

    /// <summary>VRAM word where the BG1/BG2 tiles start (tile 0), as on stage 1.</summary>
    public const int BgTileWord = 0x2000;

    /// <summary>The enemy sprite definitions stage 3 draws in the capture (M5 step 12i: the run driven by captures/stage3-20261101 to the
    /// stage clear, the addresses <c>SpriteDefinitions.Missing</c> listed).</summary>
    public static readonly int[] EnemyDefinitions =
    [
        0xB407, 0xB437,
        0xB43B, 0xB43F, 0xB443, 0xB447, 0xB44B, 0xB44F, 0xB453, 0xB457, 0xB45B, 0xB45F, 0xB463, 0xB467, 0xB46B, 0xB46F, 0xB473, 0xB477,   // $4B's parts by direction ($05:F27F; 12j)
        0xB47B, 0xB47F, 0xB483, 0xB48F, 0xB49F, 0xB4A7, 0xB4C7, 0xB4D3, 0xB4D7, 0xB4DB, 0xB4DF, 0xB4E3, 0xB4E7, 
        0xB4EB, 0xB4EF, 0xB4F3, 0xB4F7, 0xB4FB, 0xB4FF, 0xB503, 0xB507, 0xB50B, 0xB50F, 0xB513, 0xB517, 0xB51B, 0xB51F, 0xB527, 
        0xB537, 0xB53B, 0xB547, 0xB557, 0xB55B, 0xB56B, 0xB5CB, 0xB5CF, 0xB5D3, 0xB5D7, 0xB5DB, 0xB5DF, 0xB5E3, 0xB5E7, 0xB5EB, 
        0xB5EF, 0xB5F3, 0xB5F7, 0xB5FB, 0xB5FF, 0xB603, 0xB607, 0xB60B, 0xB60F, 0xB613, 0xB617, 0xB61B, 0xB61F, 0xB623, 0xB627, 
        0xB62B, 0xB62F, 0xB633, 0xB637, 0xB63B, 0xB63F, 0xB643, 0xB64B, 0xB64F, 0xB653, 0xB657, 0xB65B, 0xB65F, 0xB663, 0xB667, 
        0xB673, 0xB677, 0xB67B, 0xB67F, 0xB683, 0xB687, 0xB68B, 0xB68F,   // the pillar's pictures through $02:B42C ($01:FA04 + frame; 12j)
        0xB693, 0xB697, 0xE101, 0xE105, 0xE109, 0xE10D, 0xF37E, 0xF382, 0xF386, 0xF38A, 0xF38E, 0xF392, 0xF396, 0xF39A, 0xF39E, 
        0xF3A2, 0xF3A6, 0xF3AA, 0xF3AE, 0xF3B2, 0xF3B6, 0xF3BA, 0xF3BE, 0xF3C2, 0xF3C6, 0xF3CA, 0xF3CE, 0xF3D2, 0xF3D6, 0xF3DA, 
        0xF3DE, 0xF3E2, 0xF3E6, 0xF3EA, 0xF3EE, 0xF3F2, 0xF3F6, 0xF3FA, 0xF3FE, 0xF402, 0xF406, 0xF40A, 0xF40E, 0xF412, 0xF416, 
        0xF41A, 0xF41E, 0xF422, 0xF426, 0xF42A, 0xF42E, 0xF432, 0xF436, 0xF43A, 0xF43E, 0xF442, 0xF446, 0xF44A, 0xF44E, 0xF452, 
        0xF456, 0xF45A, 0xF45E,
        // M13: pictures the list lacked (found by the missing-picture sweep; the port drew a blank placeholder tile for them): the pod $38 rising,
        // left and right by height ($B487-$B4A3), the pool A $3F flyer's angles with their flicker ($B523-$B55F)
        0xB487, 0xB48B, 0xB48F, 0xB493, 0xB497, 0xB49B, 0xB49F, 0xB4A3,
        0xB523, 0xB527, 0xB52B, 0xB52F, 0xB533, 0xB537, 0xB53B, 0xB53F, 0xB543, 0xB547, 0xB54B, 0xB54F, 0xB553, 0xB557, 0xB55B, 0xB55F
    ];

    /// <summary>Bare pieces (no header) $02:B565 reads through the table $01:E0E1: the spin of $D9's falling pieces (M5 step 12ae).</summary>
    public static readonly int[] EnemyPieces = [0xE0F1, 0xE0F5, 0xE0F9, 0xE0FD];

    public static LoadedMemory LoadMemory(SnesRom rom)
    {
        var memory = new LoadedMemory();
        foreach (var (start, end) in CommonLoads) LoadRoutines.Run(rom, LoadRoutines.Parse(rom, start, end), memory);
        LoadRoutines.Run(rom, LoadRoutines.Parse(rom, SetupStart, SetupEnd), memory);
        LoadRoutines.Run(rom, LoadRoutines.Parse(rom, LoaderStart, LoaderEnd), memory);
        return memory;
    }

    /// <summary>The 512-byte palette as stage 3 starts: request 0, the stage list ($01:8E3F entry 2 = $01:8E0F), colours 29-31.</summary>
    public static byte[] Palette(SnesRom rom)
    {
        var palette = new byte[512];
        Palettes.Apply(palette, Palettes.ReadList(rom, Palettes.RequestList(rom, 0)));
        Palettes.Apply(palette, Palettes.ReadList(rom, Palettes.StageList(rom, StageIndex)));
        for (int i = 0; i < HudColoursCount * 2; i++) palette[HudColoursFirst * 2 + i] = rom.Byte(HudColours >> 16, (HudColours & 0xFFFF) + i);
        return palette;
    }

    /// <summary>The ground table (BG1 tile numbers 0-1023) as the setup leaves it (all zeros; the script's sub-command $0A fills it).</summary>
    public static byte[] Ground(LoadedMemory memory) => memory.Wram7E.AsSpan(0xFC00, ObjectTables.GroundTiles).ToArray();
}
