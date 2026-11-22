namespace Axelay.RomTools;

/// <summary>
/// The intro story's scenes (mode 2, bank 5; M6 step 7, docs/flow-findings.md section 9): what each scene's set-up loads into video
/// memory and the palette's target. The set-ups run one after the other on the same video memory (a scene keeps what an earlier one
/// left where it loads nothing). Each set-up is a range of bank 5 read in the disassembly: its decompress and upload steps are replayed by
/// <see cref="LoadRoutines"/>; the extra steps are named per scene.
/// </summary>
public static class IntroScreens
{
    /// <summary>A scene: its set-up range (bank 5), its palette program (bank $01, started by $00:8A2A), the PPU set-up it writes and the
    /// dump frames of <c>captures/intro-20261117/poweron</c> that show it.</summary>
    /// <param name="Bg1Map">$2107: BG1's map word (bits 2-7 x $400) and size (bits 0-1: 1 = 64 wide, 2 = 64 high).</param>
    /// <param name="Bg2Map">$2108, the same for BG2.</param>
    /// <param name="Chr">$210B: BG1's tile base (low nibble x $1000 words) and BG2's (high nibble).</param>
    /// <param name="Main">$212C, <param name="Sub">$212D</param>, <param name="MathControl">$2130</param>, <param name="Math">$2131</param>
    /// as the set-up writes them (the logic changes some later).</param>
    public sealed record Scene(string Name, int Start, int End, int PaletteProgram, int Bg1Map, int Bg2Map, int Chr, int Main, int Sub,
        int MathControl, int Math, int[] DumpFrames);

    public static readonly Scene[] Scenes =
    [
        new("locket", 0x058311, 0x05840C, 0xF76A, 0x00, 0x13, 0x42, 0x01, 0x00, 0x02, 0x21, [700, 960]),
        new("city", 0x05844B, 0x0584F5, 0xF773, 0x00, 0x13, 0x22, 0x01, 0x02, 0x02, 0xC1, [1200, 1440]),
        new("city2", 0x05853D, 0x0585EB, 0xF77C, 0x00, 0x13, 0x22, 0x03, 0x00, 0x00, 0x00, [1800, 2400]),
        new("planet", 0x0586AA, 0x0587CA, 0xF785, 0x03, 0x13, 0x42, 0x01, 0x10, 0x02, 0x21, [2810, 3000, 3360, 4080]),
        new("hand", 0x0589B5, 0x058A7D, 0xF78E, 0x03, 0x13, 0x22, 0x13, 0x00, 0x00, 0x00, [4700, 4800]),
        new("pilot", 0x058AEA, 0x058BEC, 0xF797, 0x03, 0x13, 0x42, 0x01, 0x00, 0x02, 0x21, [5100, 5760]),
        new("clouds", 0x058C34, 0x058CF4, 0xF7A4, 0x03, 0x13, 0x42, 0x10, 0x01, 0x02, 0x70, [5990, 6240, 6480]),
    ];

    /// <summary>The locket's set-up clears video memory words 0-$2000 and $5800-$6000 ($00:8015, X = word, Y = count - 1) first.</summary>
    public static readonly (int Word, int Count)[] LocketClears = [(0x0000, 0x2001), (0x5800, 0x0801)];

    /// <summary>The pilot's set-up ends with the screen list $01:8288 ($00:8137, kind 1: Hypothesis, a RingLz block into work RAM):
    /// $07:BED2 to $7F:8000.</summary>
    public const int PilotListBlock = 0x07BED2;

    /// <summary>Work RAM $7F:BD00-$BFFF: no block the game loaded before writes it (power-on contents; Verified: the dumps differ there
    /// from anything the replay gives).</summary>
    public const int UnknownStart = 0xBD00, UnknownEnd = 0xC000;

    /// <summary>The memory the intro starts from: video memory as the logo leaves it (zero where it loads nothing; its animation writes only
    /// BG1 map words the locket clears); the logo's blocks went through $7F:8000 ($1C:CC21, then $1C:D6C8 over its start), and
    /// uploads of more bytes than a block holds send that stale tail along.</summary>
    public static LoadedMemory StartMemory(SnesRom rom)
    {
        // the reset ($00:8B9C) clears all video memory ($00:8015 from word 0, $8001 words); the logo loads over it
        var memory = LogoScreen.Memory(rom);
        Array.Fill(memory.VramWritten, true);
        foreach (int block in new[] { LogoScreen.TileBlock, LogoScreen.Bg2MapBlock })
        {
            var data = Lz.Decompress(rom, block >> 16, block & 0xFFFF).Data;
            Array.Copy(data, 0, memory.Wram7F, 0x8000, Math.Min(data.Length, 0x8000));
        }
        return memory;
    }

    /// <summary>
    /// $05:904C (sub-state $19, during the pilot's text): the clouds' mode 7 map (128 x 128 bytes at $7F:C000) built from blocks of 4 x 4
    /// tiles: $7E:8000 holds the block numbers (words, low byte read) as four bands of 4 x 4 groups of 8 x 8 blocks, each group 64 words, each
    /// band 1,024 bytes of which the first 512 are read; $7E:B000 holds per block 16 words (low bytes: the tiles row by row).
    /// </summary>
    public static void BuildCloudMap(LoadedMemory memory)
    {
        var e = memory.Wram7E; var f = memory.Wram7F;
        int x = 0, bandStart = 0xC000;
        for (int band = 0; band < 4; band++)
        {
            for (int group = 0; group < 4; group++)
            {
                int y = bandStart + 0x20 * group;
                for (int row = 0; row < 8; row++, y += 0x1E0)
                    for (int col = 0; col < 8; col++, x += 2, y += 4)
                    {
                        int source = 0xB000 + 32 * e[0x8000 + x];
                        for (int r = 0; r < 4; r++)
                            for (int c = 0; c < 4; c++)
                                f[(y + 0x80 * r + c) & 0xFFFF] = e[(source + 8 * r + 2 * c) & 0xFFFF];
                    }
            }
            bandStart += 0x1000;
            x += 0x200;
        }
    }

    /// <summary>Runs one scene's set-up on <paramref name="memory"/>.</summary>
    public static void SetUp(SnesRom rom, Scene scene, LoadedMemory memory)
    {
        if (scene.Name == "clouds")
        {
            // $05:8C34: $00:8869 sends $7F:8000 ($4000 bytes) to the high bytes of words 0-$3FFF (mode 7's pixels), $00:883A $7F:C000 to
            // the low bytes (the map; built by $05:904C)
            BuildCloudMap(memory);
            for (int i = 0; i < 0x4000; i++)
            {
                memory.Vram[2 * i + 1] = memory.Wram7F[0x8000 + i];
                memory.Vram[2 * i] = memory.Wram7F[0xC000 + i];
                memory.VramWritten[2 * i] = memory.VramWritten[2 * i + 1] = true;
                if (0x8000 + i is >= UnknownStart and < UnknownEnd) { memory.Vram[2 * i + 1] = 0; memory.VramWritten[2 * i + 1] = false; }
            }
            return;
        }
        if (scene.Name == "locket")
            foreach (var (word, count) in LocketClears)
                for (int i = 0; i < count; i++)
                {
                    int v = 2 * (word + i) & 0xFFFF;
                    memory.Vram[v] = memory.Vram[v + 1] = 0;
                    memory.VramWritten[v] = memory.VramWritten[v + 1] = true;
                }
        var steps = LoadRoutines.Parse(rom, scene.Start, scene.End);
        LoadRoutines.Run(rom, steps, memory);
        // $7F:BD00-$BFFF holds what no block wrote since power-on (Mesen's start-up contents): uploads of more bytes than their blocks hold
        // (city2's and the pilot's $4000 from $7F:8000) send it along; it is marked unknown (and zero) here
        foreach (var u in steps.OfType<LoadRoutines.Upload>().Where(u => u.SourceBank == 0x7F))
            for (int k = 0; k < u.ByteCount; k++)
                if (u.Source + k is >= UnknownStart and < UnknownEnd)
                {
                    int v = (u.VramWord * 2 + k) & 0xFFFF;
                    memory.Vram[v] = 0;
                    memory.VramWritten[v] = false;
                }
        if (scene.Name == "pilot")
        {
            var data = RingLz.Decompress(rom, PilotListBlock >> 16, PilotListBlock & 0xFFFF).Data;
            Array.Copy(data, 0, memory.Wram7F, 0x8000, Math.Min(data.Length, 0x8000));
        }
    }
}
