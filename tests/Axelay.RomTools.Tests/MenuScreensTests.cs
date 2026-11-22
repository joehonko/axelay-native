namespace Axelay.RomTools.Tests;

/// <summary>The menu screens (M6 step 2, RomTools MenuScreens/MenuText) against the ROM reading and the dumps of captures/flow-20261116/dumps
/// (log-flow.lua AXELAY_DUMP_AT; docs/flow-findings.md section 5).</summary>
public class MenuScreensTests
{
    [SkippableFact]
    public void TitleLoadsAreTheOnesReadInTheDisassembly()
    {
        var rom = TestFiles.Rom();
        var steps = MenuScreens.TitleLoads.SelectMany(r => LoadRoutines.Parse(rom, r.Start, r.End)).ToList();
        Assert.Equal([0x0AE29D, 0x0696F0, 0x06AA49, 0x06B8FF, 0x06E092, 0x06D666, 0x068000, 0x0BF958, 0x06EFC6, 0x068000],
            steps.OfType<LoadRoutines.Decompress>().Select(d => d.SourceBank << 16 | d.Source));
        Assert.Equal([0x1000, 0x7000, 0x5000, 0x0000, 0x0800, 0x5000], steps.OfType<LoadRoutines.Upload>().Select(u => u.VramWord));
    }

    [SkippableFact]
    public void TextRecordsDecode()
    {
        var rom = TestFiles.Rom();
        var start = MenuText.Read(rom, 0x1FFEA0);   // START / SET UP, the cursor (character $25) on START
        Assert.Equal([0x5A0C, 0x5A4C], start.Select(r => r.Word));
        Assert.Equal([0x25, 0x1D, 0x1E, 0x0B, 0x1C, 0x1E], start[0].Entries);
        Assert.Equal(0x2025, MenuText.Entry(start[0].Entries[0], 0x2000));
        var lines = MenuText.Table(rom, MenuScreens.SetupLines, MenuScreens.SetupLineCount);
        Assert.All(lines, l => Assert.InRange(MenuText.Read(rom, l)[0].Word, 0x5800, 0x5BFF));
    }

    public static TheoryData<string> Screens => ["title", "setup", "weapon", "continue"];

    /// <summary>Every map entry the screen's loads and set-up texts write and every tile its maps use equal the dump, except the entries the game's
    /// logic writes (named per screen) and the colours it changes.</summary>
    [SkippableTheory]
    [MemberData(nameof(Screens))]
    public void ScreenEqualsTheDump(string name)
    {
        var rom = TestFiles.Rom();
        var (screen, dump, memory, palette, gameRows, gameColours) = name switch
        {
            "title" => (MenuScreens.Title, "title/dump-1650", MenuScreens.TitleMemory(rom), MenuScreens.TitlePalette(rom),
                new HashSet<(string, int)> { ("bg3", 26) }, Array.Empty<int>()),   // the credit digit
            "setup" => (MenuScreens.SetupScreen(rom, 0, MenuScreens.PowerOnButtons, MenuScreens.PowerOnValues), "setup/dump-1600", MenuScreens.SetupMemory(rom),
                MenuScreens.ListPalette(rom, MenuScreens.SetupPaletteList), [], []),
            "weapon" => (MenuScreens.Weapon, "start/dump-1500", MenuScreens.WeaponMemory(rom), MenuScreens.WeaponPalette(rom),
                [.. Enumerable.Range(15, 12).Select(r => ("bg1", r)), ("bg3", 6), ("bg3", 7), ("bg3", 16)], MenuScreens.WeaponRunTimeColours),   // the selection
            _ => (MenuScreens.Continue, "gameover/dump-17700", MenuScreens.ContinueMemory(rom), MenuScreens.ContinuePalette(rom),
                [("bg2", 1), ("bg2", 22), ("bg2", 26)], [.. Enumerable.Range(0, 256)]),   // the scores and digits; the palette fades
        };
        var vram = File.ReadAllBytes(TestFiles.Capture($"flow-20261116/dumps/{dump}-vram.bin"));
        var cgram = File.ReadAllBytes(TestFiles.Capture($"flow-20261116/dumps/{dump}-cgram.bin"));
        MenuScreens.WithTexts(rom, memory, screen);
        foreach (var layer in screen.Layers)
        {
            int words = layer.BitsPerPixel == 2 ? 8 : 16;
            for (int e = 0; e < 32 * layer.Rows; e++)
            {
                if (gameRows.Contains((layer.Name, e / 32))) continue;
                int a = 2 * (layer.MapWord + e);
                Assert.True(memory.Vram[a] == vram[a] && memory.Vram[a + 1] == vram[a + 1], $"{name} {layer.Name}: entry {e} differs");
                int t = 2 * (layer.ChrWord + ((vram[a] | vram[a + 1] << 8) & 0x3FF) * words);
                Assert.True(memory.Vram.AsSpan(t, 2 * words).SequenceEqual(vram.AsSpan(t, 2 * words)), $"{name} {layer.Name}: tile of entry {e} differs");
            }
        }
        for (int c = 0; c < 256; c++)
            if (!gameColours.Contains(c)) Assert.Equal(cgram[2 * c] | cgram[2 * c + 1] << 8, Palettes.Colour(palette, c));
    }
}
