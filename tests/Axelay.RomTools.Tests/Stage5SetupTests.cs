namespace Axelay.RomTools.Tests;

/// <summary>Stage 5's loaded data against the video-memory dumps and palette rows of captures/stage5-20261108 and of segment 32 of
/// captures/stage4-20261107 (docs/stage5-findings.md section 8).</summary>
public class Stage5SetupTests
{
    [SkippableFact]
    public void LoaderAndSetupStepsAreTheOnesReadInTheDisassembly()
    {
        var rom = TestFiles.Rom();
        var steps = LoadRoutines.Parse(rom, Stage5Setup.LoaderStart, Stage5Setup.LoaderEnd);
        Assert.Equal([0x169A49, 0x16B6C3, 0x16BDA7, 0x149064, 0x14A5F3, 0x14DF73, 0x16BE8D], steps.OfType<LoadRoutines.Decompress>().Select(d => d.SourceBank << 16 | d.Source));
        var upload = Assert.Single(steps.OfType<LoadRoutines.Upload>());
        Assert.Equal((0x7F, 0x8000, 0x8000, 0x1000), (upload.SourceBank, upload.Source, upload.ByteCount, upload.VramWord));
        var setup = LoadRoutines.Parse(rom, Stage5Setup.SetupStart, Stage5Setup.SetupEnd);
        Assert.Equal([Stage5Setup.FixedPageBlock, Stage5Setup.SpriteTilesBlock], setup.OfType<LoadRoutines.Decompress>().Select(d => d.SourceBank << 16 | d.Source));
        Assert.Equal([0x7000, 0x6A00], setup.OfType<LoadRoutines.Upload>().Select(u => u.VramWord));
    }

    /// <summary>What the loading code writes to video memory equals the dump at frame 82,517 (play starts at 82,547; segment 32 of the
    /// stage 4 folder), except the sprite tiles the ship and the enemy cycle stream in.</summary>
    [SkippableFact]
    public void VideoMemoryEqualsTheDump()
    {
        var memory = Stage5Setup.LoadMemory(TestFiles.Rom());
        var vram = File.ReadAllBytes(TestFiles.Capture("stage4-20261107/vram-82517.bin"));
        int compared = 0;
        for (int i = 0; i < 0x10000; i++)
        {
            if (!memory.VramWritten[i] || i >= 2 * Stage5Setup.BgTileWord + Stage5Setup.LoadedBgTiles * 32 && i < 2 * 0x5000) continue;   // BG tiles 812-1023: older $7F contents
            compared++;
            Assert.True(memory.Vram[i] == vram[i], $"VRAM byte ${i:X4}: loaded {memory.Vram[i]:X2}, dump {vram[i]:X2}");
        }
        Assert.True(compared >= 0x8000 - 0x1000 + 0x2000, $"only {compared} bytes compared");   // the BG tiles, the fixed page, the HUD font...
    }

    /// <summary>The palette buffer rebuilt from the capture's c rows at frame 82,547 equals the stage's start palette except colours
    /// 209-255, which still hold what stage 4 left.</summary>
    [SkippableFact]
    public void PaletteEqualsTheCaptureExceptStage4Leftovers()
    {
        var palette = Stage5Setup.Palette(TestFiles.Rom());
        var captured = new int[256];
        foreach (var line in File.ReadLines(TestFiles.Capture("stage4-20261107/stage-32.csv")))
        {
            if (!line.StartsWith("c,")) continue;
            var parts = line.Split(',');
            if (int.Parse(parts[1]) > 82547) break;
            foreach (var item in parts[2].Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                var kv = item.Split(':');
                captured[int.Parse(kv[0])] = Convert.ToInt32(kv[1], 16);
            }
        }
        var differing = Enumerable.Range(0, 256).Where(c => Palettes.Colour(palette, c) != captured[c]).ToArray();
        Assert.True(differing.All(c => c >= 209));
    }

    /// <summary>Every aligned 4-tile row of the BG1 ($0000) and BG2 ($0800) 32x64 tilemaps in the dumps 85,200, 86,400 and 88,800 is a
    /// row of the map, except the rows an enemy or the fetch was writing.</summary>
    [SkippableFact]
    public void MapsMatchTheDumpedTilemaps()
    {
        var (bg1, bg2) = StageMaps.Stage5(Stage5Setup.LoadMemory(TestFiles.Rom()).Wram7E);
        Assert.Equal((320, 320), (bg1.RowCount, bg2.RowCount));
        int matched = 0;
        foreach (int frame in new[] { 85200, 86400, 88800 })
        {
            var vram = File.ReadAllBytes(TestFiles.Capture($"stage5-20261108/vram-{frame}.bin"));
            foreach (var (layer, word) in new[] { (bg1, 0x0000), (bg2, 0x0800) })
            {
                var rows = Enumerable.Range(0, layer.RowCount).Select(r =>
                    string.Join(",", Enumerable.Range(0, 128).Select(i => layer.EntryAt(i % 32, r * 4 + i / 32).Value))).ToHashSet();
                for (int band = 0; band < 16; band++)
                {
                    var key = string.Join(",", Enumerable.Range(0, 128).Select(i =>
                    {
                        int x = i % 32, y = band * 4 + i / 32, a = (word + (y / 32) * 0x400 + (y % 32) * 32 + x) * 2;
                        return vram[a] | vram[a + 1] << 8;
                    }));
                    if (rows.Contains(key)) matched++;
                }
            }
        }
        Assert.Equal(94, matched);   // of 96 (measured 2026-11-08; the others are being written by enemies or the fetch)
    }
}
