namespace Axelay.RomTools;

/// <summary>
/// The ending's scenes (mode $0C, bank 4; M6 step 8, docs/flow-findings.md section 10): what each set-up loads into video memory. The set-ups
/// run one after the other on the same video memory; the ending starts from the last stage's video memory, which no scene uses (the converter
/// checks that every used byte was written by a replayed load). Ranges and extra steps read in the disassembly.
/// </summary>
public static class EndingScreens
{
    /// <summary>The scenes (the record of <see cref="IntroScreens"/>): ship ($04:9BAA, sub-state 0: mode 7, the ship and the space behind
    /// it), pilot ($04:9F84, sub-state 5), staff ($04:A04B, sub-state 8: the sprite font; the mode 7 picture stays the ship's), earth
    /// ($04:A35E, sub-state $0C). Dump frames of <c>captures/ending-20261117/normal</c>.</summary>
    public static readonly IntroScreens.Scene[] Scenes =
    [
        new("ship", 0x049BAA, 0x049C6B, 0xF2FB, 0x00, 0x00, 0x00, 0x10, 0x01, 0x02, 0x70, [139300]),
        new("pilot", 0x049F84, 0x049FE6, 0xF2F2, 0x40, 0x00, 0x66, 0x01, 0x00, 0x02, 0x21, [141640]),
        new("staff", 0x04A04B, 0x04A07C, 0xF304, 0x00, 0x00, 0x00, 0x11, 0x00, 0x02, 0x70, [142400, 145000]),
        new("earth", 0x04A35E, 0x04A449, 0xF2E9, 0x08, 0x01, 0x22, 0x10, 0x03, 0x02, 0x22, [149300]),
    ];

    /// <summary>The mode 7 pixels: the screen list $01:8292 ($00:8137, kind 1) decompresses $07:8000 (RingLz) to $7F:8000.</summary>
    public const int ShipPixelsBlock = 0x078000;

    /// <summary>The earth's BG1 maps ($04:A502, five calls): VRAM words $0800, $0C00, $1000, $1400, $1800 from $7E:8000 + $80 k. Sub-state $0F
    /// steps $2107 through them (the hard ending's earth turns).</summary>
    public static readonly int[] EarthMaps = [0x0800, 0x0C00, 0x1000, 0x1400, 0x1800];

    public static bool IsMode7(IntroScreens.Scene scene) => scene.Name is "ship" or "staff";

    /// <summary>Runs one scene's set-up on <paramref name="memory"/>.</summary>
    public static void SetUp(SnesRom rom, IntroScreens.Scene scene, LoadedMemory memory)
    {
        LoadRoutines.Run(rom, LoadRoutines.Parse(rom, scene.Start, scene.End), memory);
        switch (scene.Name)
        {
            case "ship":
                // $04:9BF2: $7F:8000-$FFFF cleared; $05:9089 (X = 0, Y = $C000) builds 8 x 8 blocks of 4 x 4 tiles into the top left
                // 32 x 32 of the 128 x 128 map; the list $01:8292 decompresses the pixels; $00:8869 and $00:883A send them
                Array.Clear(memory.Wram7F, 0x8000, 0x8000);
                BuildShipMap(memory);
                var pixels = RingLz.Decompress(rom, ShipPixelsBlock >> 16, ShipPixelsBlock & 0xFFFF).Data;
                Array.Copy(pixels, 0, memory.Wram7F, 0x8000, Math.Min(pixels.Length, 0x4000));
                for (int i = 0; i < 0x4000; i++)
                {
                    memory.Vram[2 * i + 1] = memory.Wram7F[0x8000 + i];
                    memory.Vram[2 * i] = memory.Wram7F[0xC000 + i];
                    memory.VramWritten[2 * i] = memory.VramWritten[2 * i + 1] = true;
                }
                break;
            case "earth":
                for (int k = 0; k < EarthMaps.Length; k++) BuildEarthMap(memory, EarthMaps[k], 0x8000 + 0x80 * k);
                break;
        }
    }

    /// <summary>$05:9089 with X = 0, Y = $7F:C000: 8 rows of 8 blocks; block n (the low byte of word $7E:8000 + 2 i) is 16 words at $7E:B000 + 32 n,
    /// whose low bytes are its 4 x 4 tiles row by row.</summary>
    public static void BuildShipMap(LoadedMemory memory)
    {
        var e = memory.Wram7E; var f = memory.Wram7F;
        int x = 0;
        for (int row = 0; row < 8; row++)
            for (int col = 0; col < 8; col++, x += 2)
            {
                int source = 0xB000 + 32 * e[0x8000 + x];
                int y = 0xC000 + 0x200 * row + 4 * col;
                for (int r = 0; r < 4; r++)
                    for (int c = 0; c < 4; c++)
                        f[y + 0x80 * r + c] = e[source + 8 * r + 2 * c];
            }
    }

    /// <summary>$04:A502: 7 rows of 8 blocks (word numbers at $7E:<paramref name="blocks"/>, rows $10 bytes apart), each block 4 x 4 map words at
    /// $7E:B000 + 32 n, written as 28 rows of 32 words from VRAM word <paramref name="word"/>.</summary>
    public static void BuildEarthMap(LoadedMemory memory, int word, int blocks)
    {
        var e = memory.Wram7E;
        int y = blocks;
        for (int blockRow = 0; blockRow < 7; blockRow++, y += 0x10)
            for (int r = 0; r < 4; r++)
                for (int b = 0; b < 8; b++)
                {
                    int n = e[y + 2 * b] | e[y + 2 * b + 1] << 8;
                    int source = (n * 32 + 0xB000 + 8 * r) & 0xFFFF;
                    for (int c = 0; c < 4; c++)
                    {
                        int v = 2 * word & 0xFFFF;
                        memory.Vram[v] = e[source + 2 * c];
                        memory.Vram[v + 1] = e[source + 2 * c + 1];
                        memory.VramWritten[v] = memory.VramWritten[v + 1] = true;
                        word++;
                    }
                }
    }

    /// <summary>
    /// The ship's animated map rows ($04:A575 in sub-states 2-4 and 9, $04:A5CC in sub-state $0A, through the video-memory queue: mode 7 map
    /// bytes, the low bytes of words 0-$3FFF). Each routine has two variants by the clock's lowest bit ($D6 odd: the first). A variant is a list
    /// of (map index, tile): copies of rows of the blocks at $7E:B000 (the ship scene's block data) to the map rows 12-23.
    /// </summary>
    public static List<List<int[]>> ShipPatches(LoadedMemory memory)
    {
        var e = memory.Wram7E;
        List<int[]> Patch(params (int Source, int[] Small, int[] Wide)[] parts)
        {
            var list = new List<int[]>();
            foreach (var (start, small, wide) in parts)
            {
                int source = start;
                // $04:A661: 4 map bytes from source, +2, +4, +6; the next call's source is 8 further (the next row of the block)
                foreach (int at in small)
                {
                    for (int c = 0; c < 4; c++) list.Add([at + c, e[source + 2 * c]]);
                    source += 8;
                }
                // $04:A699: 16 map bytes: the row of four blocks $20 apart
                foreach (int at in wide)
                {
                    for (int b = 0; b < 4; b++)
                        for (int c = 0; c < 4; c++) list.Add([at + 4 * b + c, e[source + 0x20 * b + 2 * c]]);
                    source += 8;
                }
            }
            return list;
        }
        int[] smallA = [0x0604, 0x0684, 0x0704, 0x0784], smallB = [0x0608, 0x0688, 0x0708, 0x0788];
        int[] wideA = [0x0804, 0x0884, 0x0904, 0x0984], wideB = [0x0A04, 0x0A84, 0x0B04, 0x0B84];
        // $04:A575: small rows from the first source, wide rows from the second (odd $D6: $B0A0, $B120; even: $B1C0, $B1E0)
        // $04:A5CC: three sources (odd: $B260, $B280, $B2A0; even: $B3A0, $B0C0, $B3C0): small rows at columns 4 and 8, wide rows twice
        return
        [
            Patch((0xB0A0, smallA, []), (0xB120, [], wideA)),
            Patch((0xB1C0, smallA, []), (0xB1E0, [], wideA)),
            Patch((0xB260, smallA, []), (0xB280, smallB, []), (0xB2A0, [], wideA), (0xB2A0 + 0x80, [], wideB)),
            Patch((0xB3A0, smallA, []), (0xB0C0, smallB, []), (0xB3C0, [], wideA), (0xB3C0 + 0x80, [], wideB)),
        ];
    }
}
