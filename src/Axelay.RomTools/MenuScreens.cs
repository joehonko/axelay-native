namespace Axelay.RomTools;

/// <summary>
/// The menu screens' graphics (M6 step 2; docs/flow-findings.md section 5): the title, the set-up screen, the weapon select and the
/// continue screen. Each screen's load routine was read in the disassembly and replayed against video-memory and palette dumps of
/// <c>log-flow.lua</c> (<c>captures/flow-20261116/dumps</c>; <c>tools/analysis/menu-screens.cs</c>): every tile the screen's maps use and
/// every map entry the loads write equal the dumps (Verified), except where a member says otherwise.
/// </summary>
public static class MenuScreens
{
    /// <summary>A BG layer as the screen sets it up: tiles at VRAM word <see cref="ChrWord"/>, map at <see cref="MapWord"/>
    /// (32 x <see cref="Rows"/> entries; 64 rows = two 32 x 32 screens one below the other).</summary>
    public sealed record Layer(string Name, int ChrWord, int MapWord, int Rows, int BitsPerPixel);

    /// <summary>A text record drawn when the screen is set up, with the base its caller gives (<see cref="MenuText"/>).</summary>
    public sealed record Text(int Address, int Base, string Use);

    /// <summary>The PPU set-up: layers, the main screen layers ($212C: bit 0 BG1, 1 BG2, 2 BG3, 4 sprites), the sprite tile base.</summary>
    public sealed record Screen(string Name, Layer[] Layers, int MainLayers, int ObjWord, Text[] Texts, Entry[]? Entries = null);

    /// <summary>A single map entry the screen's set-up writes (a cursor, a picture), at a VRAM word.</summary>
    public sealed record Entry(int Word, int Value, string Use);

    public const int FontWord = 0x5000, Bg3MapWord = 0x5800, MenuTileWord = 0x1000, ObjWord = 0x6000, ObjSecondPageWord = 0x7000;

    // ---- title (mode 1; fly-in state 0 $00:B655 sets the PPU, state 4 $00:B866 the palette and texts) ----
    /// <summary>The title's loads ($00:B6B3-$B7A3) and the font ($00:E1F5): BG tiles $06:96F0, $06:AA49, $06:B8FF, $06:E092 via $7F:8000
    /// to word $1000 ($8000 bytes: tiles 0-1023; $06:AA49 is $1C00 bytes, so tiles 480-511 are stale $7F contents: unused by the maps,
    /// blank here); sprite tiles $06:D666 to word $7000 ($2000 bytes from $7F:8000, the tail of $06:96F0 after the block's $1260);
    /// the font $06:8000 to word $5000; BG1's map $0B:F958 to word 0 and BG2's $06:EFC6 to word $0800 (32 x 32 each). $0A:E29D to $7F:0000
    /// is the side-view ship (not shown).</summary>
    public static readonly (int Start, int End)[] TitleLoads = [(0x00B6B3, 0x00B7A3), (0x00E1F5, 0x00E21B)];
    /// <summary>The title's whole palette ($00:B69A: $200 bytes from $04:C409 to $7E:2200; the fly-in blanks rows 2 and 9 and brings them
    /// back with state 4 $00:B866).</summary>
    public const int TitlePaletteAddress = 0x04C409;

    public static readonly Screen Title = new("title",
        [new("bg1", MenuTileWord, 0x0000, 32, 4), new("bg2", MenuTileWord, 0x0800, 32, 4), new("bg3", FontWord, Bg3MapWord, 32, 2)],
        0x17, ObjWord,
        [new(0x1FFEA0, 0x2000, "START / SET UP, the cursor on START ($00:B877; $1F:FE9C is a table of it and $1F:FEB3, the cursor on SET UP)"),
         new(0x1FFE4C, 0x2000, "the copyright lines ($00:B887)"),
         new(0x1FFE8A, 0x2B00, "the TM mark on BG1 ($00:B88E, base $2B00)"),
         new(0x1FFFDE, 0x2000, "CREDIT ($00:B898; the digit after it, $1E60 + 1 at word $5B5D, is the game's)")]);

    // ---- set-up screen (mode $0A, $00:D698) ----
    /// <summary>The set-up's loads: the font ($00:E1F5), then $00:D6EC-$D787: $06:EFC6 to $7E:C000 (data), BG tiles $06:96F0, $06:AA49,
    /// $06:B8FF to word $1000 ($8000 bytes; tiles 768-1023 keep the title's $06:E092: unused by the map, not exported), BG1's map
    /// $06:EFC6 to word $0800, BG3's map $0B:F7E5 to word $5800.</summary>
    public static readonly (int Start, int End)[] SetupLoads = [(0x00E1F5, 0x00E21B), (0x00D6EC, 0x00D787)];
    /// <summary>The set-up's palette list ($00:D6E5, bank $01; Verified: equal to the dump's palette).</summary>
    public const int SetupPaletteList = 0x8429;
    /// <summary>The set-up's text tables (bank $1E, read by $00:D97D-$DA8C): the line labels $1E:F90A (10 records: SHOT, MISSILE, ARM
    /// CHANGE x2, TRIGGER SPEED, LEVEL, SOUND, BRIGHTNESS, EXIT, SOUND TEST), drawn with base $3C00 or, the cursor's line, $2000 and
    /// the cursor entry $2025 at the record's first word ($00:D9C6); the values by setting: TRIGGER SPEED $1E58 ($1E:F99E), LEVEL $1E5A
    /// ($F9A8), SOUND $1E5C ($F9B0), BRIGHTNESS $1E5E ($F9B4), drawn with the line's base ($00:8033); the button lines' pictures
    /// ($00:DA90: three entries from $1E:FA48 + 8 x $1E50/$1E52/$1E54/$1E56 at words $5915, $5935, $5955, $5975).</summary>
    public const int SetupLines = 0x1EF90A, SetupLineCount = 10, ButtonPictures = 0x1EFA48, ButtonPictureCount = 6;
    public static readonly (string Name, int Table, int Count, int Setting)[] SetupValues =
        [("triggerSpeed", 0x1EF99E, 5, 0x1E58), ("level", 0x1EF9A8, 4, 0x1E5A), ("sound", 0x1EF9B0, 2, 0x1E5C), ("brightness", 0x1EF9B4, 5, 0x1E5E)];
    public static readonly int[] ButtonPictureWords = [0x5915, 0x5935, 0x5955, 0x5975];

    /// <summary>The settings at power-on (the setup dump's work RAM, frame 1,600 of the setup run before any change: $1E50-$1E56 the
    /// buttons 1, 0, 4, 5; $1E58-$1E5E the values 2, 1, 1, 2; the cursor $0E00 on line 0). Verified (dump).</summary>
    public static readonly int[] PowerOnButtons = [1, 0, 4, 5], PowerOnValues = [2, 1, 1, 2];
    public const int SetupLineBase = 0x3C00, SetupCursorBase = 0x2000, SetupCursor = 0x2025;

    /// <summary>The set-up screen as its set-up draws it ($00:D788-$D7A0: lines 4-7 with their values in base $3C00, then the cursor's
    /// line in base $2000 with the cursor entry; every value drawing also draws the four button pictures), for the given settings.</summary>
    public static Screen SetupScreen(SnesRom rom, int cursorLine, int[] buttons, int[] values)
    {
        var lines = MenuText.Table(rom, SetupLines, SetupLineCount);
        var texts = new List<Text>();
        for (int line = 4; line < 8; line++)
        {
            texts.Add(new(lines[line], SetupLineBase, $"line {line} ($00:D97D)"));
            var (name, table, count, _) = SetupValues[line - 4];
            texts.Add(new(MenuText.Table(rom, table, count)[values[line - 4]], SetupLineBase, $"{name} {values[line - 4]} ($00:DA09)"));
        }
        texts.Add(new(lines[cursorLine], SetupCursorBase, $"line {cursorLine}, the cursor's ($00:D9C6)"));
        if (cursorLine is >= 4 and < 8)
        {
            var (name, table, count, _) = SetupValues[cursorLine - 4];
            texts.Add(new(MenuText.Table(rom, table, count)[values[cursorLine - 4]], SetupCursorBase, $"{name}, the cursor's line"));
        }
        var entries = new List<Entry> { new(MenuText.Read(rom, lines[cursorLine])[0].Word, SetupCursor, "the cursor ($00:D9F2)") };
        for (int b = 0; b < 4; b++)
            for (int i = 0; i < 3; i++)
                entries.Add(new(ButtonPictureWords[b] + i, rom.Word(ButtonPictures >> 16, (ButtonPictures & 0xFFFF) + 8 * buttons[b] + 2 * i), $"button line {b}: picture {buttons[b]} ($00:DA90)"));
        return new("setup", [new("bg1", MenuTileWord, 0x0800, 32, 4), new("bg3", FontWord, Bg3MapWord, 32, 2)], 0x05, ObjWord, [.. texts], [.. entries]);
    }

    // ---- weapon select (mode 3/4, $02:F2A0) ----
    /// <summary>The weapon select's loads ($02:F2A7-$F379 and the font $00:E1F5): BG tiles $06:96F0, $06:AA49, $06:B8FF, $06:CAE0 to word
    /// $1000 (tiles 480-511 and from 907 stale: unused by the maps, blank here), sprite tiles $06:D48E to word $7000 ($2000 bytes from
    /// $7F:8000: the block's 50 tiles, then the tail of $06:96F0), BG2's map $06:EFC6 to word $0800, BG1's $06:F430 to word 0 (the top
    /// halves of the 32 x 64 maps; the lower halves stay empty).</summary>
    public static readonly (int Start, int End)[] WeaponLoads = [(0x02F2A7, 0x02F379), (0x00E1F5, 0x00E21B)];
    /// <summary>$06:F731, decompressed by $05:9831 to $7F:8000, stays there (the dump's work RAM holds it, video memory does not): data the
    /// selection reads (step 4). BG3's map holds only what the selection writes (the weapon's name, the stage number): empty here.</summary>
    public const int WeaponDataBlock = 0x06F731;
    /// <summary>The weapon select's palette list ($02:F2A0, bank $01) over the title's palette (a new game comes from the title: the
    /// list leaves colours 208-255 as they were; Verified against the dump of a new game's weapon select; after a stage clear they are
    /// the stage's: Hypothesis, step 4). Colours 119 and 120 differ in the dump: the selection changes them (Hypothesis: the cursor's
    /// colours, $05:9865 copies $04:C30F to colours 117-122; step 4).</summary>
    public const int WeaponPaletteList = 0xEC88;
    public static readonly int[] WeaponRunTimeColours = [119, 120];

    public static readonly Screen Weapon = new("weapon",
        [new("bg1", MenuTileWord, 0x0000, 64, 4), new("bg2", MenuTileWord, 0x0800, 64, 4), new("bg3", FontWord, Bg3MapWord, 64, 2)],
        0x17, ObjWord, []);

    // ---- continue screen (mode 7 sub-states 4-6, $00:A4F7-$A6CF) ----
    /// <summary>Sub-state 4 decompresses $07:AAE1 to $7F:8000, $08:B830 to $7F:A000, $13:DD8C to $7F:C000 and, with continues left
    /// ($1E60 != 0), $09:E4F3 (else $09:E27D) to $7F:E000, clears $7F:E800-$EFFF and sends $7F:8000 ($4000 bytes) to word $2000
    /// (BG1's tiles; BG2's tiles at word $3000 are its second half: $08:B830). Sub-state 5 clears $7F:B000-$BFFF and sends $7F:B000
    /// ($3000 bytes) to word $5800 (BG3's map cleared, sprite tiles 0-255 from $13:DD8C), sub-state 6 $7F:E000 ($1000 bytes) to word 0
    /// (BG1's map from the block, BG2's map at word $0400 cleared). The sends go through the NMI ($D8-$DD).</summary>
    public const int ContinueBg1Block = 0x07AAE1, ContinueBg2Block = 0x08B830, ContinueObjBlock = 0x13DD8C, ContinueMapBlock = 0x09E4F3, GameOverMapBlock = 0x09E27D;
    /// <summary>The continue screen's palette: the list $01:8370 ($00:A5BE; the mode 7 code runs with data bank $01) has one item,
    /// $04:D2A9 (512 bytes) to $7E:2000, the fade's target, which sub-state 7 fades the palette in to.</summary>
    public const int ContinuePaletteList = 0x8370, ContinuePaletteItem = 0x04D2A9;

    public static readonly Screen Continue = new("continue",
        [new("bg1", 0x2000, 0x0000, 32, 4), new("bg2", 0x3000, 0x0400, 32, 4)],
        0x13, ObjWord,
        [new(0x0183A9, 0x3400, "1P and HI ($00:A634; the scores are the game's, $00:A876)"), new(0x0183C0, 0x3000, "GAME OVER ($00:A642)"),
         new(0x0183EA, 0x3400, "$00:A651, with continues left"), new(0x0183F6, 0x3400, "$00:A65B, with continues left (the digit $1E60 + $3460 at word $075D is the game's)")]);

    /// <summary>The continue screen without continues left ($1E60 = 0): the map $09:E27D and only 1P/HI and GAME OVER ($00:A647 skips the rest).</summary>
    public static readonly Screen GameOver = Continue with { Name = "gameover", Texts = Continue.Texts[..2] };

    public static LoadedMemory TitleMemory(SnesRom rom) => Run(rom, TitleLoads);
    public static LoadedMemory SetupMemory(SnesRom rom) => Run(rom, SetupLoads);

    public static LoadedMemory WeaponMemory(SnesRom rom)
    {
        var memory = Run(rom, WeaponLoads);
        Array.Fill(memory.VramWritten, true, 2 * Bg3MapWord, 0x1000);   // BG3's 32 x 64 map: empty until the selection writes it
        return memory;
    }

    public static LoadedMemory ContinueMemory(SnesRom rom, bool continuesLeft = true)
    {
        var memory = new LoadedMemory();
        var w = memory.Wram7F;
        foreach (var (block, at) in new[] { (ContinueBg1Block, 0x8000), (ContinueBg2Block, 0xA000), (ContinueObjBlock, 0xC000),
                     (continuesLeft ? ContinueMapBlock : GameOverMapBlock, 0xE000) })
        {
            var data = Decompress(rom, block);
            Array.Copy(data, 0, w, at, data.Length);
        }
        Array.Clear(w, 0xE800, 0x800);
        Upload(memory, w, 0x8000, 0x4000, 0x2000);
        Array.Clear(w, 0xB000, 0x1000);
        Upload(memory, w, 0xB000, 0x3000, Bg3MapWord);
        Upload(memory, w, 0xE000, 0x1000, 0x0000);
        return memory;
    }

    public static byte[] TitlePalette(SnesRom rom) =>
        [.. Enumerable.Range(0, 512).Select(i => rom.Byte(TitlePaletteAddress >> 16, (TitlePaletteAddress & 0xFFFF) + i))];

    public static byte[] ListPalette(SnesRom rom, int list)
    {
        var palette = new byte[512];
        Palettes.Apply(palette, Palettes.ReadList(rom, list));
        return palette;
    }

    public static byte[] WeaponPalette(SnesRom rom)
    {
        var palette = TitlePalette(rom);
        Palettes.Apply(palette, Palettes.ReadList(rom, WeaponPaletteList));
        return palette;
    }

    public static byte[] ContinuePalette(SnesRom rom)
    {
        var items = Palettes.ReadList(rom, ContinuePaletteList);
        if (items.Count != 1 || items[0].Address != (ContinuePaletteItem & 0xFFFF) || items[0].Destination != 0x2000 || items[0].Bytes.Length != 512)
            throw new InvalidDataException("the continue screen's palette list is not the one item read in the disassembly");
        return items[0].Bytes;
    }

    /// <summary>A screen's video memory with its set-up texts drawn.</summary>
    public static LoadedMemory WithTexts(SnesRom rom, LoadedMemory memory, Screen screen)
    {
        foreach (var t in screen.Texts) MenuText.Draw(MenuText.Read(rom, t.Address), t.Base, memory.Vram, memory.VramWritten);
        foreach (var e in screen.Entries ?? [])
        {
            memory.Vram[2 * e.Word] = (byte)e.Value; memory.Vram[2 * e.Word + 1] = (byte)(e.Value >> 8);
        }
        return memory;
    }

    private static LoadedMemory Run(SnesRom rom, (int Start, int End)[] ranges)
    {
        var memory = new LoadedMemory();
        foreach (var (start, end) in ranges) LoadRoutines.Run(rom, LoadRoutines.Parse(rom, start, end), memory);
        return memory;
    }

    private static byte[] Decompress(SnesRom rom, int block) => Lz.Decompress(rom, block >> 16, block & 0xFFFF).Data;

    private static void Upload(LoadedMemory memory, byte[] source, int from, int bytes, int vramWord)
    {
        Array.Copy(source, from, memory.Vram, 2 * vramWord, bytes);
        Array.Fill(memory.VramWritten, true, 2 * vramWord, bytes);
    }
}
