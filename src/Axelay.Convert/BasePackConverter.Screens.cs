using Axelay.Assets.Pack;
using Axelay.RomTools;

namespace Axelay.Convert;

public static partial class BasePackConverter
{
    /// <summary>
    /// M6 step 2: the menu screens (title, set-up, weapon select, continue) as screens/&lt;name&gt;/screen.json with their palettes and
    /// tile sheets, and texts.json (RomTools MenuScreens, MenuText; docs/flow-findings.md section 5). Checked against the video-memory
    /// and palette dumps of captures/flow-20261116/dumps with tools/analysis/menu-screens.cs.
    /// </summary>
    private static void WriteMenuScreens(SnesRom rom, PackWriter w)
    {
        var font = new ChrSheetInfo("chr/hud.png", 2, 256, "VRAM word $5000 (BG3 tile 0): $06:8000 ($00:E1F5), the same font as the HUD's");
        var textKeys = new SortedSet<string>(StringComparer.Ordinal);

        ChrSheetInfo Sheet(string file, LoadedMemory memory, int word, int tiles, string source)
        {
            var path = $"chr/{file}.png";
            w.WritePng(path, TileSheet(memory.Vram, 2 * word, tiles, 4));
            return new ChrSheetInfo(path, 4, tiles, source);
        }

        void Palette(string name, byte[] palette, IEnumerable<int> runTime, string note) =>
            w.WriteJson($"palettes/screen-{name}.json", new PaletteFile($"screen-{name}",
                Enumerable.Range(0, 256).Select(c => Bgr555.ToHex(Palettes.Colour(palette, c))).ToList(),
                Enumerable.Range(0, 256).Select(c => Palettes.Colour(palette, c)).ToList(), [.. runTime], note));

        void Screen(MenuScreens.Screen screen, LoadedMemory memory, SortedDictionary<string, ChrSheetInfo> chr, Dictionary<string, int> tileOffsets,
            Dictionary<string, string> layerNotes, string note)
        {
            var layers = screen.Layers.Select(l => new ScreenLayerInfo(l.Name, l.BitsPerPixel == 2 ? "font" : "bg",
                tileOffsets.GetValueOrDefault(l.Name), l.MapWord, 32, l.Rows,
                [.. Enumerable.Range(0, 32 * l.Rows).Select(i => memory.Vram[2 * (l.MapWord + i)] | memory.Vram[2 * (l.MapWord + i) + 1] << 8)],
                layerNotes[l.Name])).ToList();
            var texts = screen.Texts.Select(t => new ScreenTextUse(Key(t.Address), t.Base, t.Use)).ToList();
            foreach (var t in screen.Texts) textKeys.Add(Key(t.Address));
            var entries = (screen.Entries ?? []).Select(e => new ScreenEntryInfo(e.Word, e.Value, e.Use)).ToList();
            w.WriteJson($"screens/{screen.Name}/screen.json", new ScreenFile(screen.Name, note, $"palettes/screen-{screen.Name}.json", chr, layers,
                screen.MainLayers, texts, entries));
        }

        // title
        var title = MenuScreens.TitleMemory(rom);
        Palette("title", MenuScreens.TitlePalette(rom), Enumerable.Range(32, 16).Concat(Enumerable.Range(144, 16)),
            "The whole palette $04:C409 ($00:B69A). runTimeColours: rows 2 and 9, blanked during the logo's fly-in and set again at its end " +
            "($00:B866; the fly-in's sparkles write row 2, $00:B7C3). Verified: equal to the dump at 1,650 (the menu shown).");
        Screen(MenuScreens.Title, title, new(StringComparer.Ordinal)
        {
            ["bg"] = Sheet("title-bg", title, MenuScreens.MenuTileWord, 1024, "VRAM word $1000 (BG1/BG2 tile 0): $06:96F0, $06:AA49, $06:B8FF, $06:E092 via $7F:8000 ($00:B6C4-$B70F); tiles 480-511 are stale work RAM in the original (unused, blank)"),
            ["font"] = font,
            ["obj-page1"] = Sheet("title-obj", title, MenuScreens.ObjSecondPageWord, 256, "VRAM word $7000 (sprite tiles 256-511): $06:D666 ($00:B715), then the rest of $06:96F0 in $7F:8000"),
        }, [], new()
        {
            ["bg1"] = "The logo: $0B:F958 ($00:B75D) at word 0. The fly-in moves it (step 5).",
            ["bg2"] = "The space background: $06:EFC6 ($00:B781) at word $0800.",
            ["bg3"] = "Empty until the texts: the menu, the copyright lines, CREDIT.",
        }, "The title (mode 1) as its fly-in ends: the loads of $00:B6B3-$B7A3 and the font, the texts of fly-in state 4 ($00:B866). Not here: the credit " +
           "digit ($1E60 + 1, word $5B5D) and the sprites of the fly-in. Verified: every map entry equals the dump at 1,650 (captures/flow-20261116/dumps/title) but that digit.");

        // set-up
        var setup = MenuScreens.SetupMemory(rom);
        Palette("setup", MenuScreens.ListPalette(rom, MenuScreens.SetupPaletteList), [],
            "The list $01:8429 ($00:D6E5). Verified: equal to the dump at 1,600.");
        Screen(MenuScreens.SetupScreen(rom, 0, MenuScreens.PowerOnButtons, MenuScreens.PowerOnValues), setup, new(StringComparer.Ordinal)
        {
            ["bg"] = Sheet("setup-bg", setup, MenuScreens.MenuTileWord, 768, "VRAM word $1000: $06:96F0, $06:AA49, $06:B8FF ($00:D6FD-$D739; tiles 768-1023 keep the title's, unused)"),
            ["font"] = font,
        }, [], new()
        {
            ["bg1"] = "The space background: $06:EFC6 ($00:D73F) at word $0800.",
            ["bg3"] = "The frames and labels: $0B:F7E5 ($00:D763) at word $5800.",
        }, "The set-up screen (mode $0A) as its set-up draws it, with the settings at power-on (buttons 1, 0, 4, 5; trigger speed 2, level 1, sound 1, " +
           "brightness 2; the cursor on line 0): which records and pictures a setting draws is texts.json's tables. No sprites (video memory is cleared). " +
           "Verified: every map entry equals the dump at 1,600 (captures/flow-20261116/dumps/setup).");

        // weapon select
        var weapon = MenuScreens.WeaponMemory(rom);
        Palette("weapon", MenuScreens.WeaponPalette(rom), MenuScreens.WeaponRunTimeColours,
            "The title's palette, then the list $01:EC88 ($02:F2A0): a new game comes from the title, and the list leaves colours 208-255 as they were " +
            "(after a stage clear they are the stage's: Hypothesis, M6 step 4). runTimeColours: 119 and 120 differ in the dump (the selection; Hypothesis). " +
            "Verified: the other 254 colours equal the dump at 1,500.");
        Screen(MenuScreens.Weapon, weapon, new(StringComparer.Ordinal)
        {
            ["bg"] = Sheet("weapon-bg", weapon, MenuScreens.MenuTileWord, 1024, "VRAM word $1000: $06:96F0, $06:AA49, $06:B8FF, $06:CAE0 ($02:F2B8-$F303; tiles 480-511 and from 907 are stale work RAM in the original, unused, blank)"),
            ["font"] = font,
            ["obj-page1"] = Sheet("weapon-obj", weapon, MenuScreens.ObjSecondPageWord, 256, "VRAM word $7000 (sprite tiles 256-511): $06:D48E ($02:F309), then the rest of $06:96F0 in $7F:8000"),
        }, [], new()
        {
            ["bg1"] = "WEAPON SELECT, the ship's outline and the slots' panel: $06:F430 ($02:F351) at word 0 (rows 0-31; rows 32-63 empty). The selection rewrites rows 15-26 (step 4).",
            ["bg2"] = "The space background: $06:EFC6 ($02:F32D) at word $0800 (rows 0-31).",
            ["bg3"] = "Empty: the selection writes the weapon's name and the stage number (step 4).",
        }, "The weapon select (modes 3/4) as $02:F2A0 loads it. Not here: what the selection draws (the panel's highlights, the weapon's name, the stage " +
           "number, the sprites) and $06:F731, which $05:9831 decompresses to $7F:8000 as data for the selection. Verified: the loaded maps and every tile " +
           "the maps use equal the dump at 1,500 (captures/flow-20261116/dumps/start) outside those parts.");

        // the weapon select's tables (M6 step 4)
        w.WriteJson("screens/weapon/selection.json", new WeaponSelectionFile(
            "The weapon select's tables (bank $05, $05:97CE-$9C88; RomTools WeaponSelect, docs/flow-findings.md section 7): options $05:9CD5, " +
            "names $05:9D36, places $05:9DF6, pictures $05:9E0E, highs $05:9E32-$9E41, small pictures $01:DD31, preview types $05:9E26 and " +
            "previews $06:F731 (to $7F:8000, $05:9831; 7 rows of 8 from word $0276), labels $1B:F726 ($03:EB3F at word $0238; ground: the mask " +
            "$0F80 shifted by the id, $05:99A3), STAGE $05:9CD0 (word $5A17, base $2000), glow by $05:99CD ($99DD, $99D3, $99E7; $03:E228) over the colours " +
            "$04:C30F (entries 117-122, copied each step), sprite definitions $05:9E42 (frame) and $05:9E4A (ring).",
            WeaponSelect.Options(rom), WeaponSelect.Names(rom), WeaponSelect.Places(rom), WeaponSelect.Pictures(rom), WeaponSelect.Highs(rom),
            WeaponSelect.SmallPictures(rom), WeaponSelect.Previews(rom), 0x0276, WeaponSelect.PreviewPictures(rom), 0x0238,
            WeaponSelect.Labels(rom), [.. Enumerable.Range(0, WeaponSelect.Weapons).Select(WeaponSelect.Ground)], 0x5A17,
            WeaponSelect.StageCharacters(rom), [.. WeaponSelect.GlowLists(rom).Select(l => WeaponSelect.Glow(rom, l))], 117,
            WeaponSelect.Colours(rom), WeaponSelect.Definition(rom, WeaponSelect.FrameDefinition),
            WeaponSelect.Definition(rom, WeaponSelect.RingDefinition), WeaponSelect.Window(rom)));

        // continue
        var cont = MenuScreens.ContinueMemory(rom);
        Palette("continue", MenuScreens.ContinuePalette(rom), Enumerable.Range(16, 16),
            "The fade's target $04:D2A9 (the list $01:8370, $00:A5BE). Sub-state 7 fades the palette in towards it; the dump at 17,700 (the countdown) " +
            "shows most colours $0421 brighter and row 1 different (runTimeColours; Hypothesis: the countdown's own colour changes, M6 step 4).");
        Screen(MenuScreens.Continue, cont, new(StringComparer.Ordinal)
        {
            ["bg"] = Sheet("continue-bg", cont, 0x2000, 512, "VRAM word $2000 (BG1 tile 0): $07:AAE1, then $08:B830 at tile 256 (BG2's tile 0) ($00:A4F7-$A5BC); the rest of each block's range is stale work RAM in the original (unused, blank)"),
            ["obj-page0"] = Sheet("continue-obj", cont, MenuScreens.ObjWord, 256, "VRAM word $6000 (sprite tiles 0-255): $13:DD8C (sub-state 5); tiles 190-255 stale (blank)"),
        }, new() { ["bg2"] = 256 }, new()
        {
            ["bg1"] = "The ring: $09:E4F3 (continues left; $09:E27D without) at word 0.",
            ["bg2"] = "The texts' layer: cleared, then the texts at word $0400 (tiles from word $3000: sheet tile + 256).",
        }, "The continue screen (mode 7 sub-states 4-6, $00:A4F7-$A6CF) with continues left. Not here: the scores ($00:A876), the countdown and credit " +
           "digits and the ring's sprites. Verified: every map entry equals the dump at 17,700 (captures/flow-20261116/dumps/gameover) but those digits.");

        // the game over: the continue screen without continues left (M6 step 4)
        var over = MenuScreens.ContinueMemory(rom, continuesLeft: false);
        Palette("gameover", MenuScreens.ContinuePalette(rom), Enumerable.Range(16, 16),
            "The continue screen's palette (the fade's target $04:D2A9); runTimeColours: row 1, the ring's colour cycle ($04:D6AF).");
        Screen(MenuScreens.GameOver, over, new(StringComparer.Ordinal)
        {
            ["bg"] = new ChrSheetInfo("chr/continue-bg.png", 4, 512, "the continue screen's (the same loads; only the map differs)"),
            ["obj-page0"] = new ChrSheetInfo("chr/continue-obj.png", 4, 256, "the continue screen's (no sparks without continues)"),
        }, new() { ["bg2"] = 256 }, new()
        {
            ["bg1"] = "The ring: $09:E27D (no continues left) at word 0.",
            ["bg2"] = "The texts' layer: 1P / HI and GAME OVER only.",
        }, "The continue screen without continues left (mode 7 with $1E60 = 0): the map $09:E27D, the texts 1P/HI and GAME OVER; the countdown " +
           "($0300: 192 steps) draws no digit and no sparks, the ring's colours cycle. Not here: the scores ($00:A876).");

        // the continue screen's countdown (M6 step 4)
        w.WriteJson("screens/continue/countdown.json", new ContinueCountdownFile(
            "The countdown's data (RomTools ContinueScreen; mode 7 sub-state 8, $00:A73E): ringRows $04:D6AF (row (step & $F8) / 8 to entries " +
            "16-31 each step), sparks $05:8882 ([x, y, set, variant]; started by the countdown's random draw below 6, $00:A773; run by $05:8F4C: " +
            "60 steps, frame (count & $3C) / 4 of set s), sparkFrames $04:EB37 (sprite definitions, drawn as defined, mirrored left-right, upside " +
            "down or both by the variant: $05:91E7, $02:B661, $02:B6CE, $02:B738).",
            ContinueScreen.RingRows(rom), ContinueScreen.SparkPlaces(rom), ContinueScreen.Frames(rom)));

        // the Konami logo (M6 step 5c)
        var logo = LogoScreen.Memory(rom);
        Palette("logo", LogoScreen.Palette(rom), Enumerable.Range(0, 64),
            "The set-up's palette program $01:ECE5 ($02:FE2B by $00:8A2A; the screen list $01:ECD7 loads no colours). runTimeColours: rows 0-3, " +
            "loaded again by the later programs (logo.json) and rotated by the animation (Core LogoScreen); colours 0 and 1 rise to white. " +
            "Verified: equal to the CGRAM dump at 150 (captures/flow-20261117/poweron).");
        List<int> Map(int word) => [.. Enumerable.Range(0, 1024).Select(i => logo.Vram[2 * (word + i)] | logo.Vram[2 * (word + i) + 1] << 8)];
        w.WriteJson("screens/logo/screen.json", new ScreenFile("logo",
            "The Konami logo (mode 0, $02:FDA5): mode 1 with BG1 in 16 x 16 tiles ($2105 = $19), both layers on 64 x 64 maps of which only the " +
            "first 32 x 32 screen is written (the other three are empty in the dumps). Scrolls, the beam's head and the colours come from the " +
            "logic (Core LogoView, logo.json). No sprites, no colour maths, no windows. Verified: tiles and maps equal the VRAM dumps of " +
            "captures/flow-20261117/poweron (tools/analysis/logo-screen.cs) but the beam's head entry, which the animation writes.",
            "palettes/screen-logo.json", new(StringComparer.Ordinal)
            {
                ["bg"] = Sheet("logo-bg", logo, LogoScreen.TileWord, 256, "VRAM word $2000 (BG1/BG2 tile 0): $1C:CC21 via $7F:8000 ($02:FDC4-$FDED)"),
            },
            [
                new ScreenLayerInfo("bg1", "bg", 0, LogoScreen.Bg1MapWord, 32, 32, Map(LogoScreen.Bg1MapWord),
                    "The beam and the dark cover below it, 16 x 16 tiles: the screen list $01:ECD7 ($02:FE20 by $00:8137): RingLz $06:F954 to word 0, " +
                    "$06:F99B to word $0100. Scrolled right, then down by the logic.", 16),
                new ScreenLayerInfo("bg2", "bg", 0, LogoScreen.Bg2MapWord, 32, 32, Map(LogoScreen.Bg2MapWord),
                    "The logo: $1C:D6C8 via $7F:8000 at word $1000 ($02:FDF3-$FE1C). Shown once its horizontal scroll is 0 ($1E24)."),
            ], 1 | 2 | 4 | 16, [], []));
        w.WriteJson("screens/logo/logo.json", new LogoFile(
            "What the logo's animation writes (RomTools LogoScreen): frames = the beam's head, drawn every other step of state 1 ($02:FE57: the " +
            "records of $01:ECA7 with the base $2C00, entries from frameWord); rowLoads = the palette programs started later by $00:8A2A, by the " +
            "view's number (1 $01:ED03 at state 5, 2 $01:ED0C at state 6's first step, 3 $01:ECFA after its pause).",
            MenuText.Read(rom, rom.Word(0x01, (LogoScreen.FrameTable & 0xFFFF)) | 0x010000)[0].Word,
            [.. Enumerable.Range(0, LogoScreen.FrameCount).Select(f =>
            {
                var runs = MenuText.Read(rom, rom.Word(0x01, (LogoScreen.FrameTable & 0xFFFF) + 2 * f) | 0x010000);
                if (runs.Count != 1 || runs[0].Word != 0x0030) throw new InvalidDataException($"logo frame {f}: {runs.Count} runs, one at word $0030 expected");
                return runs[0].Entries.Select(c => MenuText.Entry(c, LogoScreen.FrameBase)).ToList();
            })],
            [.. LogoScreen.RowPrograms.Select(p =>
            {
                var (first, colours) = LogoScreen.RowLoad(rom, p.Program);
                return new LogoRowLoad(p.Number, Key(p.Program), first, [.. colours]);
            })]));

        // the title's fly-in and the demos (M6 step 5)
        w.WriteJson("screens/title/flyin.json", new TitleFlyInFile(
            "The title fly-in's data ($00:B618; docs/flow-findings.md section 8): sparkles $01:8409 (states 1 and 2: entry 32 + sparkles[random & 31] " +
            "white), gold: the sprite definition $04:F577 (states 2-5, $00:B94F: object X $4000, Y $1F00, drawn by $05:91E7; [dy, dx, word]).",
            [.. Enumerable.Range(0, 32).Select(i => rom.Byte(0x01, 0x8409 + i))], WeaponSelect.Definition(rom, 0x04F577)));
        w.WriteJson("screens/demo/demos.json", new DemosFile(
            "The six demos by stage (RomTools Demos; mode $0D $00:A9CB, the stage set-up $00:A16A, play $00:A211): the header's $1E38 (rapidFire), " +
            "$1E3A (difficulty), $56, $D6 (the clock, set again when the fly-in ends), $0330-$0351 (slots), then the (pad, steps) pairs from $7F:7030 " +
            "(the first pair's steps one more at the set-up, $00:AB0B). The demo ends when its ship loses a life ($00:C10B). The blocks' zero tail is " +
            "cut to one (0, 0) pair.",
            [.. Enumerable.Range(0, 6).Select(s =>
            {
                var d = Demos.Read(rom, s);
                int last = d.Input.FindLastIndex(p => p.Steps != 0);
                return new DemoInfo(s, Key(Demos.Blocks[s]), d.RapidFire, d.Difficulty, d.Random, d.Clock, [.. d.Slots],
                    [.. d.Input.Take(last + 1).Select(p => new[] { p.Pad, p.Steps }), [0, 0]]);
            })]));

        // texts.json
        var tables = new List<TextTableInfo>();
        void Table(string name, int address, int count, string note)
        {
            var records = MenuText.Table(rom, address, count);
            foreach (var r in records) textKeys.Add(Key(r));
            tables.Add(new TextTableInfo(name, Key(address), [.. records.Select(Key)], note));
        }
        Table("titleMenu", 0x1FFE9C, 2, "START / SET UP with the cursor on START, on SET UP (the title's menu; the reader is step 5's: Hypothesis).");
        Table("titleStageSelect", 0x1FFEC6, 5, "STAGE 2-5 / SET UP with the cursor on each line (Hypothesis: a stage select; its reader is not read yet).");
        Table("setupLines", MenuScreens.SetupLines, MenuScreens.SetupLineCount, "The set-up's lines 0-9 ($00:D98C): base $3C00, the cursor's line $2000 with the cursor $2025 at its first word.");
        foreach (var (name, table, count, setting) in MenuScreens.SetupValues)
            Table("setup-" + name, table, count, $"The set-up's {name} values by ${setting:X4} ($00:DA09), drawn with the line's base.");
        tables.Add(new TextTableInfo("setupButtonPictures", Key(MenuScreens.ButtonPictures), [],
            "Three map entries per button value 0-5 ($00:DA90: $1E:FA48 + 8 x value), at words $5915, $5935, $5955, $5975 for the button lines.",
            [.. Enumerable.Range(0, MenuScreens.ButtonPictureCount).Select(b => Enumerable.Range(0, 3)
                .Select(i => rom.Word(MenuScreens.ButtonPictures >> 16, (MenuScreens.ButtonPictures & 0xFFFF) + 8 * b + 2 * i)).ToList())]));
        tables.Add(new TextTableInfo("demoPushStart", "$01:8379", [],
            "The demo's PUSH START ($00:A224, by $00:8047 after the HUD's DMA to its map word + $4B: row 2, column 11; characters with $2000), drawn while the clock's bit 5 is set; $01:8384 (blanks) otherwise.",
            [[.. Enumerable.Range(0, 10).Select(i => rom.Byte(0x01, 0x8379 + i))]]));
        var recordsOut = new SortedDictionary<string, List<TextRunInfo>>(StringComparer.Ordinal);
        foreach (var key in textKeys)
            recordsOut[key] = [.. MenuText.Read(rom, FromKey(key)).Select(r => new TextRunInfo(r.Word, [.. r.Entries]))];
        w.WriteJson("texts.json", new TextsFile(
            "Menu text records (RomTools MenuText; drawn by $00:8031/$8040): runs of characters from a VRAM word; a character below 256 is written as " +
            "character | the caller's base (e.g. $2000), 65536 and up is a whole entry. tables: the records the menus choose from.", recordsOut, tables));
    }

    private static string Key(int address) => $"${address >> 16:X2}:{address & 0xFFFF:X4}";
    private static int FromKey(string key) => System.Convert.ToInt32(key[1..3], 16) << 16 | System.Convert.ToInt32(key[4..], 16);
}
