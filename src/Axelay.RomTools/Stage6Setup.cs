namespace Axelay.RomTools;

/// <summary>
/// How stage 6's graphics, palette and stage data are set up (docs/stage6-findings.md section 8). Every address here was read in the
/// disassembly and checked against the video-memory dumps and palette rows of captures/stage6-20261113 unless marked.
/// </summary>
public static class Stage6Setup
{
    /// <summary>The stage index $1E62.</summary>
    public const int StageIndex = 5;

    /// <summary>Stage 6 entry of the per-stage loader ($00:F3A0 entry 5 = $00:F6C7): the whole routine is $00:F6C7-$F76C. Parsed in
    /// three parts because the two fills between the loads (zero-fills with MVN, $00:F6C7-$F6DC and $00:F73D-$F752) are not load steps:
    /// the first clears $7E:8D80-$AA7F (before the loads: no effect here), the second clears <see cref="SecondFill"/> after them.
    /// The loads: metatiles $09:DC5B to $7E:B000, the map $18:F81A to $7E:8000 and again to $7E:8F80, three BG tile blocks to
    /// $7F:8000, $A000 and $C000, then $6000 bytes from $7F:8000 to VRAM word $2000 (768 tiles; the third block ends at tile 634: tiles 635-767 hold older $7F contents, blank in the pack).</summary>
    public static readonly (int Start, int End)[] LoaderParts = [(0x00F6DF, 0x00F73D), (0x00F755, 0x00F76C)];

    /// <summary>The loader's second fill: $160 bytes of zero from $7E:9880 ($00:F743-$F74F), over the second copy of the map.</summary>
    public const int SecondFill = 0x9880, SecondFillBytes = 0x160;

    /// <summary>Stage 6's setup ($00:DD05 entry 5 = $00:E0BC) after its JSR $00:DD13 (the side-view ship's tiles and sparks, as stage 2):
    /// the ground table quarters $18:F8DB, $18:F90C, $19:F617 and $06:96E8 (zeros) to $7E:FC00-$FF00; the fixed sprite page $18:CDDE to
    /// VRAM word $7000; BG3's tiles 224-255 $19:F635 ($200 bytes, word $5700) and BG3's map rows 4-35 $19:F6B0 ($800 bytes, word $5880).
    /// Then colours 28-31 from $86FC (bank of the data bank at that time: not found in the ROM: <see cref="HudColours"/> is
    /// taken from the capture), the wave table builder $00:B02A and $3E = $800B.</summary>
    public const int SetupStart = 0x00E0C1, SetupEnd = 0x00E169;

    /// <summary>The HUD font and the parts of $00:DD13 (ship tiles $0A:E29D to $7F:0000, sparks $0A:F65A to $7F:8000) and its shared
    /// tail $00:DD51 (sprite tiles 128-135 and 144-151), as stages 2 and 4.</summary>
    public static readonly (int Start, int End)[] CommonLoads = [(0x00B730, 0x00B75B), (0x00DD13, 0x00DD33), (0x00DD51, 0x00DD8E)];

    /// <summary>The fixed sprite page (tiles 256-511): $18:CDDE ($00:E0FD).</summary>
    public const int FixedPageBlock = 0x18CDDE;

    /// <summary>The side-view ship's tiles and the sparks/explosion block, as stage 2 ($00:DD13).</summary>
    public const int ShipTilesBlock = 0x0AE29D, SparksBlock = 0x0AF65A;

    /// <summary>BG3 (2 bpp): the HUD font at VRAM word $5000 with tiles 224-255 replaced by <see cref="Bg3TilesBlock"/> (word $5700), the
    /// 32x64 map at word $5800: rows 0-2 the HUD, rows 4-35 <see cref="Bg3MapBlock"/> (32 rows of 32 entries, word $5880).</summary>
    public const int Bg3TilesBlock = 0x19F635, Bg3MapBlock = 0x19F6B0, Bg3FirstTile = 224, Bg3MapFirstRow = 4, Bg3MapRows = 32, FontBlock = 0x068000;

    /// <summary>Map and metatiles in bank $7E (the scroll routine $00:EAE2 reads both layers through the column fetch $00:F893 with
    /// $082C = 0 and the metatile table $082E = 0, as stage 4): pages of 8 columns x 16 rows of metatiles (256 bytes), pages one after
    /// another to the right; BG1 from $8000, BG2 from $8F80 (the second copy of the same block), 12 pages each; metatiles $7E:B000 (79).</summary>
    public const int Bg1Map = 0x8000, Bg2Map = 0x8F80, MapPages = 12, Metatiles = 0xB000, MapRows = 16;

    /// <summary>VRAM words: BG tiles (tile 0), the BG1 and BG2 tilemaps of the space part (64 x 64 tiles at words 0 and $1000; BG3 as
    /// above). The base part uses 32 x 64 tilemaps at words 0 and $0800 (step 12ah).</summary>
    public const int BgTileWord = 0x2000, Bg1MapWord = 0x0000, Bg2MapWord = 0x1000, LoadedBgTiles = 635;

    /// <summary>Colours the game rewrites while playing (the capture's c rows from 100,020 on: the only ones that differ from the start palette at 100,019; 142 is the ship's pulse; the writers are step 12ai's).</summary>
    public static readonly int[] RunTimeColours = [46, 47, 49, 50, 51, 52, 53, 63, 72, 73, 74, 75, 78, 79, 110, 111, 142, 235, 236];

    /// <summary>The enemy sprite definitions the ported stage 6 types draw (M5 step 12aj2: the addresses <c>SpriteDefinitions.Missing</c> listed over the run; the
    /// beam $22 needs the sprite count right, its links take the carry of the draw). The renderer step (12am) adds the rest and their pictures.</summary>
    public static readonly int[] EnemyDefinitions =
    [
        0xC4FB, 0xC4FF, 0xC503, 0xC507, 0xC50B, 0xC50F, 0xC513, 0xC517, 0xC51B, 0xC51F, 0xC523, 0xC527, 0xC52B, 0xC52F, 0xC533, 0xC537, 0xC53B, 0xC543, 0xC547, 0xC54B, 0xC54F,   // the hull parts $CA-$CD (M5 step 12am)
        0xC553, 0xC557, 0xC55B, 0xC55F, 0xC563, 0xC567, 0xC56B, 0xC56F, 0xC573,   // (C557-C56F: the missile $36's headings $10-$7F, M5 step 12an)
        0xC577, 0xC57B, 0xC57F, 0xC583, 0xC587, 0xC58B, 0xC58F, 0xC593, 0xC597, 0xC59B, 0xC59F, 0xC5A3, 0xC5A7, 0xC5AB,
        0xC5AF, 0xC5B3, 0xC5B7, 0xC5BB, 0xC5BF, 0xC5C3, 0xC5C7, 0xC5CB, 0xC5CF, 0xC5D3, 0xC5D7, 0xC5DB, 0xC84B, 0xC84F, 0xC853, 0xC857,
        0xC85F, 0xC863, 0xC867, 0xC86B, 0xC86F, 0xC873, 0xC877, 0xC87B, 0xC87F, 0xC883, 0xC887, 0xC88B, 0xC88F, 0xC893, 0xC897, 0xC89B,
        0xC89F, 0xC8A3, 0xC8A7, 0xC8AB, 0xC8AF, 0xC8B3, 0xC8B7, 0xC8BB, 0xC8BF, 0xC8C3, 0xC8C7, 0xC8CB, 0xC8CF, 0xC8D3, 0xC8D7, 0xC8DB,
        0xC8DF, 0xC8E3, 0xC8E7, 0xC8EB, 0xC8EF, 0xC8F3, 0xC8FF, 0xC903, 0xC90F, 0xC913, 0xC91F, 0xC923, 0xC927, 0xC92B, 0xC92F, 0xC933, 0xC937, 0xC93B, 0xC93F, 0xC943, 0xC947, 0xC94B, 0xC94F, 0xC953, 0xC967, 0xC96B, 0xC96F, 0xC983, 0xC987, 0xC98B, 0xC98F, 0xC993, 0xC997, 0xC99B,
        0xC99F, 0xC9A3, 0xC9A7, 0xC9AB, 0xC9AF, 0xC9B3, 0xC9B7, 0xC9BB, 0xC9C7, 0xC9CB, 0xC9CF, 0xC9D3, 0xC9D7, 0xC9DB, 0xC9DF, 0xC9E3,
        0xC9E7, 0xC9F3, 0xC9F7, 0xC9FB, 0xC9FF, 0xCA03, 0xCA07, 0xCA0B, 0xCA0F, 0xCA13, 0xCA17, 0xCA1B, 0xCA1F, 0xCA23, 0xCA3B, 0xCA3F, 0xCA43, 0xCA47, 0xCA4B, 0xCA4F, 0xCA5B, 0xCA5F, 0xCA63, 0xCA67, 0xCA6B, 0xCA6F, 0xCA73, 0xCA77, 0xCA7B, 0xCA7F, 0xCA83, 0xCA87, 0xCA8B, 0xCA8F, 0xCA93, 0xCA97, 0xCA9B, 0xCA9F, 0xCAA3, 0xCAA7, 0xCAAB,
        0xCAB7, 0xCABB, 0xCABF, 0xCAC3, 0xCAC7, 0xCACB, 0xCACF, 0xCAD3, 0xCAD7, 0xCADF, 0xCAE3, 0xCAE7, 0xCAEB, 0xCAEF, 0xCAF3, 0xCAF7,
        0xCAFB, 0xCAFF, 0xCB03, 0xCB07, 0xCB0B, 0xCB0F, 0xCB13, 0xCB17, 0xCB1B, 0xCB1F, 0xCB23, 0xCB27, 0xCB2B, 0xCB2F, 0xCB33,
        0xC95F, 0xCB37, 0xCB3B, 0xCB3F, 0xCB43, 0xCB47, 0xCB4B, 0xCB5B, 0xCB5F, 0xCB63, 0xCB67, 0xCB6B, 0xCB6F, 0xCB73, 0xCB77, 0xCB7B,
        0xCB7F, 0xCB83, 0xCB87, 0xCB8B, 0xCB8F, 0xCB93, 0xCB97, 0xCBC3, 0xCBC7, 0xCBCB, 0xCBCF, 0xCBD3, 0xCBDB, 0xCBDF, 0xCBE3, 0xCBE7,
        0xCBEB, 0xCBEF, 0xCBF3, 0xCBF7, 0xCBFB, 0xCBFF, 0xCC03, 0xCC07, 0xCC0B, 0xCC0F, 0xCC13, 0xCC1B, 0xCC1F, 0xCC23, 0xCC27, 0xCC2B,
        0xCC2F, 0xCC33,
        0xD2DF, 0xD2F3,   // the final boss $BA: rock $BE, eye pod $BF (12al)
        // phase 2 (12al2): the body $D2F7, the drones $BD $D2FB-$D3E3, their seekers (pool A $2C) $DF21-$DF2D
        0xD2F7, 0xD2FB, 0xD2FF, 0xD303, 0xD307, 0xD30B, 0xD30F, 0xD313, 0xD317, 0xD31B, 0xD31F, 0xD323, 0xD327, 0xD32B, 0xD32F, 0xD333,
        0xD337, 0xD33B, 0xD33F, 0xD343, 0xD347, 0xD34B, 0xD34F, 0xD353, 0xD357, 0xD35B, 0xD35F, 0xD363, 0xD367, 0xD36B, 0xD36F, 0xD373,
        0xD377, 0xD37B, 0xD37F, 0xD383, 0xD387, 0xD38B, 0xD38F, 0xD393, 0xD397, 0xD39B, 0xD39F, 0xD3A3, 0xD3A7, 0xD3AB, 0xD3AF, 0xD3B3,
        0xD3B7, 0xD3BB, 0xD3BF, 0xD3C3, 0xD3C7, 0xD3CB, 0xD3CF, 0xD3D3, 0xD3D7, 0xD3DB, 0xD3DF, 0xD3E3,
        0xDF21, 0xDF25, 0xDF29, 0xDF2D,
        // the third form $D3E7/$D3EB, the shooters $C2 $D3F3-$D3FF, the probe $C1's bars $D417-$D423 and sparks $D427-$D443
        0xD3E7, 0xD3EB, 0xD3EF, 0xD3F3, 0xD3F7, 0xD3FB, 0xD3FF, 0xD403, 0xD407, 0xD40B, 0xD40F, 0xD413, 0xD417, 0xD41B, 0xD41F, 0xD423,
        0xD427, 0xD42B, 0xD42F, 0xD433, 0xD437, 0xD43B, 0xD43F, 0xD443,
        0xDEA9, 0xDEAD, 0xDEB1, 0xDF31, 0xDF35,   // the mirrors $C0's flames and their shots (pool A $2E, $2F)
        // M13: pictures the lists above lacked (found by the missing-picture sweep and by reading the computed draws; the port drew a blank
        // placeholder tile for them): the ceiling turret $1B aiming down $C85B, the hull part $C53F, the carrier shot $33 moving right $C963,
        // the rocket $1C / $E2 headings $C973-$C97F, the path flyer's headings $CA27-$CA37 and $CA53/$CA57, the arm piece $CBD7, $CADB,
        // the drone $BD $D2EF
        0xC85B, 0xC53F, 0xC963, 0xC973, 0xC977, 0xC97B, 0xC97F, 0xCA27, 0xCA2B, 0xCA2F, 0xCA33, 0xCA37, 0xCA53, 0xCA57, 0xCBD7, 0xCADB, 0xD2EF
    ];

    /// <summary>The base part (the interior; docs/stage6-findings.md section 9): script command $10 at position 3,248 switches the picture to
    /// 64 x 32 tilemaps (BG1 at VRAM word 0, BG2 at $0800, both with tiles from word $1000) and the loads that follow replace the metatiles
    /// ($18:E086 + $18:ECFB + $18:EE9C at $7E:B000), the tiles (four blocks to word $1000-$4FFF) and the maps ($18:F253 to $7E:8780, $19:F3DF
    /// to $7E:9500) by the base's. The loads run up to position <see cref="BaseLoadsUntil"/>.</summary>
    public const int BaseLoadsUntil = 3900, BaseTileWord = 0x1000, BaseBg1MapWord = 0x0000, BaseBg2MapWord = 0x0800;

    /// <summary>The base part's maps are stage 2's format (fetch $00:C3E5: pages of 8 columns x 8 rows of metatiles, 128 bytes, 16-byte rows
    /// top to bottom): the fetch counter starts at $03C0 (column 120, page 15) when the base begins (position 3,840, $00:EB62), so BG1's
    /// first page is at $7E:8000 + 15 x 128 = $8780 ($082C = 0) and BG2's at $9500 ($082C = $0D80, $01:8E63 entry 5). Metatiles $7E:B000.</summary>
    public const int BaseFirstPage = 15, Bg1BasePages = 27, Bg2BasePages = 3, BaseMetatiles = 0xB000, Bg2BaseOffset = 0x0D80, BaseMapRows = 8;

    /// <summary>Stage 6's memory after the base's loads: <see cref="LoadMemory"/> plus the script's decompress (06), tile load (08) and video
    /// copy (07) commands up to <see cref="BaseLoadsUntil"/> in script order (a load's block goes to its buffer; 07 and 08 copy the buffer to
    /// video memory), and command $10's fill of $7F:8000-$9FFF.</summary>
    public static LoadedMemory LoadBaseMemory(SnesRom rom)
    {
        var memory = LoadMemory(rom);
        foreach (var r in StageScript.Read(rom, StageIndex).Where(r => r.IsCommand && r.Command is 6 or 7 or 8 or 0x10 && r.Position <= BaseLoadsUntil).OrderBy(r => r.Position))
        {
            if (r.Command == 0x10) { Array.Clear(memory.Wram7F, 0x8000, 0x2000); continue; }
            var e = TileLoads.Read(rom, r.CommandArgument);
            var buffer = memory.Wram(e.Buffer >> 16);
            if (e.Source != 0)
            {
                var block = Lz.Decompress(rom, e.Source >> 16, e.Source & 0xFFFF).Data;
                Array.Copy(block, 0, buffer, e.Buffer & 0xFFFF, block.Length);
            }
            if (r.Command == 6) continue;
            int bytes = Math.Min(e.Bytes, 0x10000 - 2 * e.VramWord);
            Array.Copy(buffer, e.Buffer & 0xFFFF, memory.Vram, 2 * e.VramWord, bytes);
            Array.Fill(memory.VramWritten, true, 2 * e.VramWord, bytes);
        }
        return memory;
    }

    public static LoadedMemory LoadMemory(SnesRom rom)
    {
        var memory = new LoadedMemory();
        foreach (var (start, end) in CommonLoads) LoadRoutines.Run(rom, LoadRoutines.Parse(rom, start, end), memory);
        LoadRoutines.Run(rom, LoadRoutines.Parse(rom, SetupStart, SetupEnd), memory);
        LoadRoutines.Run(rom, LoadRoutines.Parse(rom, LoaderParts[0].Start, LoaderParts[0].End), memory);
        Array.Clear(memory.Wram7E, SecondFill, SecondFillBytes);
        LoadRoutines.Run(rom, LoadRoutines.Parse(rom, LoaderParts[1].Start, LoaderParts[1].End), memory);
        return memory;
    }

    /// <summary>The 512-byte palette as stage 6 starts: request 0, then the stage list ($01:8E3F entry 5).</summary>
    public static byte[] Palette(SnesRom rom)
    {
        var palette = new byte[512];
        Palettes.Apply(palette, Palettes.ReadList(rom, Palettes.RequestList(rom, 0)));
        Palettes.Apply(palette, Palettes.ReadList(rom, Palettes.StageList(rom, StageIndex)));
        return palette;
    }

    /// <summary>The ground table (BG1 tile numbers 0-1023) as the setup leaves it.</summary>
    public static byte[] Ground(LoadedMemory memory) => memory.Wram7E.AsSpan(0xFC00, ObjectTables.GroundTiles).ToArray();

    /// <summary>BG3's 2 bpp tiles 224-255 and the map's 32 rows of 32 entries, decompressed from the ROM.</summary>
    public static byte[] Bg3Tiles(SnesRom rom) => Lz.Decompress(rom, Bg3TilesBlock >> 16, Bg3TilesBlock & 0xFFFF).Data;
    public static ushort[] Bg3Map(SnesRom rom)
    {
        var data = Lz.Decompress(rom, Bg3MapBlock >> 16, Bg3MapBlock & 0xFFFF).Data;
        return Enumerable.Range(0, Bg3MapRows * 32).Select(i => (ushort)(data[2 * i] | data[2 * i + 1] << 8)).ToArray();
    }
}
