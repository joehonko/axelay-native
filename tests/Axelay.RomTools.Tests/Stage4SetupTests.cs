namespace Axelay.RomTools.Tests;

/// <summary>Stage 4's loaded data against the video-memory dumps and palette rows of captures/stage4-20261107
/// (docs/stage4-findings.md section 8).</summary>
public class Stage4SetupTests
{
    private const string Dir = "stage4-20261107";

    [SkippableFact]
    public void LoaderAndSetupStepsAreTheOnesReadInTheDisassembly()
    {
        var rom = TestFiles.Rom();
        var steps = LoadRoutines.Parse(rom, Stage4Setup.LoaderStart, Stage4Setup.LoaderEnd);
        Assert.Equal([0x13A1AC, 0x13B948, 0x13BDDA, 0x13C596, 0x11B8E1, 0x11D6A1, 0x0FDC57, 0x12F3AC],
            steps.OfType<LoadRoutines.Decompress>().Select(d => d.SourceBank << 16 | d.Source));
        var upload = Assert.Single(steps.OfType<LoadRoutines.Upload>());
        Assert.Equal((0x7F, 0x8000, 0x8000, 0x1000), (upload.SourceBank, upload.Source, upload.ByteCount, upload.VramWord));
        var setup = LoadRoutines.Parse(rom, Stage4Setup.SetupStart, Stage4Setup.SetupEnd);
        Assert.Equal([0x13C64C, 0x13C663, 0x13C69F, 0x13C6E6, 0x068000, 0x12CF7B, 0x12EF32],
            setup.OfType<LoadRoutines.Decompress>().Select(d => d.SourceBank << 16 | d.Source));
        Assert.Equal([0x57B8, 0x7000, 0x6880, 0x6980], setup.OfType<LoadRoutines.Upload>().Select(u => u.VramWord));
    }

    /// <summary>What the loading code writes to video memory equals the dump at frame 61,800 (position about 250, before any script
    /// tile load), except the BG tiles 811-1023 (older $7F contents past the loader's last block, and BG2's tilemap from tile 896).</summary>
    [SkippableFact]
    public void VideoMemoryEqualsTheDump()
    {
        var memory = Stage4Setup.LoadMemory(TestFiles.Rom());
        var vram = File.ReadAllBytes(TestFiles.Capture($"{Dir}/vram-61800.bin"));
        static bool Stale(int b) => b >= 2 * Stage4Setup.BgTileWord + Stage4Setup.LoadedBgTiles * 32 && b < 0xA000;
        int compared = 0;
        for (int i = 0; i < 0x10000; i++)
        {
            if (!memory.VramWritten[i] || Stale(i)) continue;
            compared++;
            Assert.True(memory.Vram[i] == vram[i], $"VRAM byte ${i:X4}: loaded {memory.Vram[i]:X2}, dump {vram[i]:X2}");
        }
        Assert.Equal(Stage4Setup.LoadedBgTiles * 32 + 0x1000 + 0x200 + 0x2000 + 0x600, compared);   // BG, HUD font, sparks, fixed page, $12:EF32
    }

    /// <summary>The palette buffer rebuilt from the capture's c rows at frame 61,400 (play started at 61,296) equals the stage's start
    /// palette except the colours the game changes every step (81-86, 113-118: a colour cycle; 142: the ship's pulse).</summary>
    [SkippableFact]
    public void PaletteEqualsTheCaptureExceptRunTimeColours()
    {
        var palette = Stage4Setup.Palette(TestFiles.Rom());
        var captured = new int[256];
        foreach (var line in File.ReadLines(TestFiles.Capture($"{Dir}/stage-23.csv")))
        {
            if (!line.StartsWith("c,")) continue;
            var parts = line.Split(',');
            if (int.Parse(parts[1]) > 61400) break;
            foreach (var item in parts[2].Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                var kv = item.Split(':');
                captured[int.Parse(kv[0])] = Convert.ToInt32(kv[1], 16);
            }
        }
        var differing = Enumerable.Range(0, 256).Where(c => Palettes.Colour(palette, c) != captured[c]).ToArray();
        Assert.Equal([81, 82, 83, 84, 85, 86, 113, 114, 115, 116, 117, 118, 142], differing);
        Assert.Empty(differing.Except(Stage4Setup.RunTimeColours));
    }

    /// <summary>Every aligned 4-tile column of the BG1 (word $0000, 64x64) and BG2 ($4800, 32x64) tilemaps in the dumps 61,800, 63,000
    /// and 66,000 is a column of the side-view map, except the one being streamed in.</summary>
    [SkippableFact]
    public void SideViewMapsMatchTheDumpedTilemaps()
    {
        var (bg1, bg2) = StageMaps.Stage4(Stage4Setup.LoadMemory(TestFiles.Rom()).Wram7E);
        Assert.Equal((248, 16, 40, 16), (bg1.WidthInMetatiles, bg1.RowCount, bg2.WidthInMetatiles, bg2.RowCount));
        int matched = 0;
        foreach (int frame in new[] { 61800, 63000, 66000 })
        {
            var vram = File.ReadAllBytes(TestFiles.Capture($"{Dir}/vram-{frame}.bin"));
            foreach (var (layer, word, width) in new[] { (bg1, 0x0000, 64), (bg2, 0x4800, 32) })
            {
                var columns = Enumerable.Range(0, layer.WidthInMetatiles).Select(c =>
                    string.Join(",", Enumerable.Range(0, 256).Select(i => layer.EntryAt(c * 4 + i % 4, i / 4).Value))).ToHashSet();
                for (int band = 0; band < width / 4; band++)
                {
                    var key = string.Join(",", Enumerable.Range(0, 256).Select(i =>
                    {
                        int x = band * 4 + i % 4, y = i / 4, a = (word + (x / 32 + (y / 32) * (width / 32)) * 0x400 + (y % 32) * 32 + x % 32) * 2;
                        return vram[a] | vram[a + 1] << 8;
                    }));
                    if (columns.Contains(key)) matched++;
                }
            }
        }
        Assert.Equal(70, matched);   // of 72 (measured 2026-11-08: BG1 16, 15, 15; BG2 8, 8, 8)
    }

    /// <summary>BG3 below the HUD is the water: rows 3-39 empty, rows 40-41 one of the four surface frames, rows 42-63 the water body
    /// entry; its tiles 247-255 are the HUD font block's.</summary>
    [SkippableFact]
    public void Bg3HoldsTheWater()
    {
        var rom = TestFiles.Rom();
        var surface = Stage4Setup.WaterSurfaceFrameEntries(rom);
        var tiles = Stage4Setup.WaterTiles(rom);
        foreach (int frame in new[] { 61800, 63000, 66000, 70200, 74400 })
        {
            var vram = File.ReadAllBytes(TestFiles.Capture($"{Dir}/vram-{frame}.bin"));
            int Entry(int row, int x) => vram[(0x5800 + row * 32 + x) * 2] | vram[(0x5800 + row * 32 + x) * 2 + 1] << 8;
            for (int row = 3; row < Stage4Setup.WaterSurfaceRow; row++) Assert.All(Enumerable.Range(0, 32), x => Assert.Equal(0, Entry(row, x)));
            var rows = Enumerable.Range(0, 64).Select(i => (ushort)Entry(Stage4Setup.WaterSurfaceRow + i / 32, i % 32)).ToArray();
            Assert.Contains(Enumerable.Range(0, Stage4Setup.WaterSurfaceFrames), f => surface.AsSpan(f * 64, 64).SequenceEqual(rows));
            for (int row = Stage4Setup.WaterBodyFirstRow; row < Stage4Setup.WaterRows; row++)
                Assert.All(Enumerable.Range(0, 32), x => Assert.Equal(Stage4Setup.WaterBodyEntry, Entry(row, x)));
            Assert.Equal(tiles, vram.AsSpan(0xA000 + Stage4Setup.WaterFirstTile * 16, tiles.Length).ToArray());
        }
    }
}
