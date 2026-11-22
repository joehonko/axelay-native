namespace Axelay.RomTools.Tests;

/// <summary>Stage 2's loaded data against the video-memory dumps and palette rows of captures/stage2-20261025
/// (docs/stage2-findings.md section 8).</summary>
public class Stage2SetupTests
{
    private const string Dir = "stage2-20261025";

    [SkippableFact]
    public void LoaderStepsAreTheOnesReadInTheDisassembly()
    {
        var steps = LoadRoutines.Parse(TestFiles.Rom(), Stage2Setup.LoaderStart, Stage2Setup.LoaderEnd);
        Assert.Equal(9, steps.OfType<LoadRoutines.Decompress>().Count());
        var upload = Assert.Single(steps.OfType<LoadRoutines.Upload>());
        Assert.Equal(new LoadRoutines.Upload(0x00F4ED, 0x7F, 0x8000, 0x8000, 0x0000), upload);
        var setup = LoadRoutines.Parse(TestFiles.Rom(), Stage2Setup.SetupStart, Stage2Setup.SetupEnd);
        Assert.Equal(7, setup.OfType<LoadRoutines.Decompress>().Count());   // four ground quarters, fixed page, stars, BG3 map
        Assert.Equal([0x7000, 0x57B8, 0x5880], setup.OfType<LoadRoutines.Upload>().Select(u => u.VramWord));
    }

    /// <summary>Everything the loading code writes to video memory (BG tiles, HUD font with the star tiles, the BG3 map rows
    /// 4-35, the fixed sprite page) equals the dump at frame 18,600, except the BG3 map's last rows, which belong to the $5C00
    /// map the game rewrites in the mode-2 sections (equal here, before the first one).</summary>
    [SkippableFact]
    public void VideoMemoryEqualsTheDump()
    {
        var memory = Stage2Setup.LoadMemory(TestFiles.Rom());
        var vram = File.ReadAllBytes(TestFiles.Capture($"{Dir}/vram-18600.bin"));
        int written = 0;
        for (int i = 0; i < 0x10000; i++)
        {
            if (!memory.VramWritten[i]) continue;
            written++;
            Assert.True(memory.Vram[i] == vram[i], $"VRAM byte ${i:X4}: loaded {memory.Vram[i]:X2}, dump {vram[i]:X2}");
        }
        Assert.Equal(0x8000 + 0x1000 + 0x800 + 0x2000, written);   // the star tiles land inside the font
    }

    /// <summary>The palette buffer rebuilt from the capture's c rows at frame 18,600 equals the stage's start palette except
    /// the colours the game changes while playing.</summary>
    [SkippableFact]
    public void PaletteEqualsTheCaptureExceptRunTimeColours()
    {
        var palette = Stage2Setup.Palette(TestFiles.Rom());
        var captured = new int[256];
        foreach (var line in File.ReadLines(TestFiles.Capture($"{Dir}/stage-6.csv")))
        {
            if (!line.StartsWith("c,")) continue;
            var parts = line.Split(',');
            if (int.Parse(parts[1]) > 18600) break;
            foreach (var item in parts[2].Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                var kv = item.Split(':');
                captured[int.Parse(kv[0])] = Convert.ToInt32(kv[1], 16);
            }
        }
        var differing = Enumerable.Range(0, 256).Where(c => Palettes.Colour(palette, c) != captured[c]).ToArray();
        Assert.Empty(differing.Except(Stage2Setup.RunTimeColours));
    }

    /// <summary>Every aligned 4-column block of the BG1 ($4800) and BG2 ($4000) tilemaps in the dumps 19,800-28,200 is a column
    /// of the side-view map, except the one being streamed in at the scroll edge (at most one per layer and dump).</summary>
    [SkippableFact]
    public void SideViewMapsMatchTheDumpedTilemaps()
    {
        var (bg1, bg2) = StageMaps.Stage2(Stage2Setup.LoadMemory(TestFiles.Rom()).Wram7E);
        int matched = 0, total = 0;
        foreach (int frame in new[] { 19800, 21000, 24600, 25200, 28200 })
        {
            var vram = File.ReadAllBytes(TestFiles.Capture($"{Dir}/vram-{frame}.bin"));
            foreach (var (layer, word) in new[] { (bg1, 0x4800), (bg2, 0x4000) })
            {
                var columns = Enumerable.Range(0, layer.WidthInMetatiles).Select(c =>
                    string.Join(",", Enumerable.Range(0, 128).Select(i => layer.EntryAt(c * 4 + i % 4, i / 4).Value))).ToHashSet();
                int misses = 0;
                for (int block = 0; block < 16; block++)
                {
                    var key = string.Join(",", Enumerable.Range(0, 128).Select(i =>
                    {
                        int x = block * 4 + i % 4, y = i / 4, a = (word + (x / 32) * 0x400 + y * 32 + x % 32) * 2;
                        return vram[a] | vram[a + 1] << 8;
                    }));
                    total++;
                    if (columns.Contains(key)) matched++; else misses++;
                }
                Assert.True(misses <= 1, $"frame {frame} {layer.Name}: {misses} blocks are no map column");
            }
        }
        Assert.Equal((153, 160), (matched, total));   // measured 2026-10-25
    }

    /// <summary>The boss's mode-7 tiles: $0D:9EC8 through the ring decompressor equals the high bytes of VRAM words 0-$35BF in
    /// the boss capture's dump (M5 step 8b; the dump's words from $35C0 on hold other data).</summary>
    [SkippableFact]
    public void BossTilesEqualTheDump()
    {
        var tiles = RingLz.Decompress(TestFiles.Rom(), Stage2Setup.BossTilesBlock >> 16, Stage2Setup.BossTilesBlock & 0xFFFF);
        Assert.Equal(0x3FC1, tiles.Data.Length);
        Assert.Equal(5056, tiles.CompressedLength);
        var vram = File.ReadAllBytes(TestFiles.Capture($"{Dir}/vram-35400.bin"));
        for (int i = 0; i < Stage2Setup.BossTileBytes; i++)
            Assert.True(vram[2 * i + 1] == tiles.Data[i], $"tile byte {i}: VRAM {vram[2 * i + 1]:X2}, ROM {tiles.Data[i]:X2}");
        Assert.NotEqual(vram[2 * Stage2Setup.BossTileBytes + 1], tiles.Data[Stage2Setup.BossTileBytes]);
    }
}

/// <summary>The side-view ship's streamed tiles (sprite tiles 0-31, VRAM word $6000) rebuilt from the ROM
/// (<see cref="ShipGraphics.Stage2Source"/>) for the frame numbers ($60) of the last steps before each dump of
/// captures/stage2-20261025 (M5 step 4; the stage 1 version: <see cref="ShipGraphicsTests"/>).</summary>
public class Stage2ShipGraphicsTests
{
    [SkippableFact]
    public void StreamedTilesEqualTheCapturedVram()
    {
        var rom = TestFiles.Rom();
        var folder = Path.GetDirectoryName(TestFiles.Capture("stage2-20261025/stage-6.csv"))!;
        var frames = Directory.GetFiles(folder, "stage-*.csv").SelectMany(File.ReadLines).Where(l => l.StartsWith("l,"))
            .Select(l => l.Split(',')).Select(f => (Frame: int.Parse(f[1]), Ship: Convert.ToInt32(f[14], 16))).OrderBy(f => f.Frame).ToList();
        var source = ShipGraphics.Stage2Source(rom);
        var offsets = ShipGraphics.FrameOffsets(rom);
        var spawned = ShipGraphics.Tiles(source, offsets, ShipGraphics.HalfFrame);   // tiles 8-15, 24-31 since the last spawn

        int compared = 0;
        var failures = new List<string>();
        foreach (var file in Directory.GetFiles(folder, "vram-*.bin"))
        {
            int frame = int.Parse(Path.GetFileNameWithoutExtension(file).Split('-')[^1]);
            if (frame < 17800) continue;   // stage 1's ship before stage 2's setup
            var tiles = File.ReadAllBytes(file).AsSpan(2 * 0x6000, 32 * 32).ToArray();
            var recent = frames.Where(f => f.Frame <= frame).TakeLast(6).Select(f => f.Ship).Distinct().ToList();
            if (recent.Count == 0 || recent.Contains(ShipGraphics.HalfFrame) || recent.Contains(0)) continue;
            compared++;
            if (!recent.Any(n => ShipGraphics.Tiles(source, offsets, n, spawned).AsSpan().SequenceEqual(tiles)))
                failures.Add($"frame {frame}: frame numbers {string.Join(",", recent)}");
        }
        Assert.True(failures.Count == 0, string.Join("\n", failures));
        Assert.True(compared >= 30, $"only {compared} dumps compared");
    }
}
