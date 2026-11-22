namespace Axelay.RomTools.Tests;

/// <summary>Stage 3's loaded data against the video-memory dumps and palette rows of captures/stage3-20261101
/// (docs/stage3-findings.md section 8).</summary>
public class Stage3SetupTests
{
    private const string Dir = "stage3-20261101";

    [SkippableFact]
    public void LoaderAndSetupStepsAreTheOnesReadInTheDisassembly()
    {
        var rom = TestFiles.Rom();
        var steps = LoadRoutines.Parse(rom, Stage3Setup.LoaderStart, Stage3Setup.LoaderEnd);
        Assert.Equal(10, steps.OfType<LoadRoutines.Decompress>().Count());
        var upload = Assert.Single(steps.OfType<LoadRoutines.Upload>());
        Assert.Equal((0x7F, 0x8000, 0x6000, 0x2000), (upload.SourceBank, upload.Source, upload.ByteCount, upload.VramWord));
        var setup = LoadRoutines.Parse(rom, Stage3Setup.SetupStart, Stage3Setup.SetupEnd);
        Assert.Equal([0x0FB180, 0x0F9DE2], setup.OfType<LoadRoutines.Decompress>().Select(d => d.SourceBank << 16 | d.Source));
        Assert.Equal([0x6880, 0x6980, 0x7000], setup.OfType<LoadRoutines.Upload>().Select(u => u.VramWord));
    }

    /// <summary>What the loading code writes to video memory equals the dump at frame 43,200 (position 812), except the BG tiles the
    /// loader leaves to older $7F contents (256-468, 624-767: <see cref="Stage3Setup.FixedTailFirstTile"/>) and the sprite tiles the
    /// script's tile load $73 (position 512) replaced (VRAM words $7C60-$7FFF).</summary>
    [SkippableFact]
    public void VideoMemoryEqualsTheDump()
    {
        var memory = Stage3Setup.LoadMemory(TestFiles.Rom());
        var vram = File.ReadAllBytes(TestFiles.Capture($"{Dir}/vram-43200.bin"));
        static bool Stale(int b) => b >= 0x4000 + 256 * 32 && b < 0x4000 + 469 * 32 || b >= 0x4000 + 624 * 32 && b < 0xA000 || b >= 2 * 0x7C60;
        int compared = 0;
        for (int i = 0; i < 0x10000; i++)
        {
            if (!memory.VramWritten[i] || Stale(i)) continue;
            compared++;
            Assert.True(memory.Vram[i] == vram[i], $"VRAM byte ${i:X4}: loaded {memory.Vram[i]:X2}, dump {vram[i]:X2}");
        }
        Assert.Equal(0x6000 - (213 + 144) * 32 + 0x1000 + 0x200 + 0x600 + 2 * (0x7C60 - 0x7000), compared);   // BG, HUD font, sparks, $0F:B180, fixed page
    }

    /// <summary>The palette buffer rebuilt from the capture's c rows at frame 42,870 (play started at 42,855) equals the stage's
    /// start palette except the colours the game changes while playing.</summary>
    [SkippableFact]
    public void PaletteEqualsTheCaptureExceptRunTimeColours()
    {
        var palette = Stage3Setup.Palette(TestFiles.Rom());
        var captured = new int[256];
        foreach (var line in File.ReadLines(TestFiles.Capture($"{Dir}/stage-16.csv")))
        {
            if (!line.StartsWith("c,")) continue;
            var parts = line.Split(',');
            if (int.Parse(parts[1]) > 42870) break;
            foreach (var item in parts[2].Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                var kv = item.Split(':');
                captured[int.Parse(kv[0])] = Convert.ToInt32(kv[1], 16);
            }
        }
        var differing = Enumerable.Range(0, 256).Where(c => Palettes.Colour(palette, c) != captured[c]).ToArray();
        Assert.Equal([68, 69, 70, 142], differing);
        Assert.Empty(differing.Except(Stage3Setup.RunTimeColours));
    }

    /// <summary>Every aligned 4-tile row of the BG1 ($0000) and BG2 ($1000) 64x64 tilemaps in the dumps 43,200, 47,400 and 50,400
    /// is a row of the top-view map, except rows not fetched yet (BG2 at 43,200) and the one being streamed in.</summary>
    [SkippableFact]
    public void TopViewMapsMatchTheDumpedTilemaps()
    {
        var (bg1, bg2) = StageMaps.Stage3(Stage3Setup.LoadMemory(TestFiles.Rom()).Wram7E);
        Assert.Equal((280, 160), (bg1.RowCount, bg2.RowCount));
        int matched = 0;
        foreach (int frame in new[] { 43200, 47400, 50400 })
        {
            var vram = File.ReadAllBytes(TestFiles.Capture($"{Dir}/vram-{frame}.bin"));
            foreach (var (layer, word) in new[] { (bg1, 0x0000), (bg2, 0x1000) })
            {
                var rows = Enumerable.Range(0, layer.RowCount).Select(r =>
                    string.Join(",", Enumerable.Range(0, 256).Select(i => layer.EntryAt(i % 64, r * 4 + i / 64).Value))).ToHashSet();
                for (int band = 0; band < 16; band++)
                {
                    var key = string.Join(",", Enumerable.Range(0, 256).Select(i =>
                    {
                        int x = i % 64, y = band * 4 + i / 64, a = (word + (x / 32 + (y / 32) * 2) * 0x400 + (y % 32) * 32 + x % 32) * 2;
                        return vram[a] | vram[a + 1] << 8;
                    }));
                    if (rows.Contains(key)) matched++;
                }
            }
        }
        Assert.Equal(85, matched);   // of 96 (measured 2026-11-01: BG1 15, 16, 15; BG2 9, 15, 15)
    }
}
