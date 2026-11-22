namespace Axelay.RomTools.Tests;

/// <summary>Stage 6's loaded data against the video-memory dumps and palette rows of captures/stage6-20261113 (docs/stage6-findings.md section 8).</summary>
public class Stage6SetupTests
{
    [SkippableFact]
    public void LoaderAndSetupStepsAreTheOnesReadInTheDisassembly()
    {
        var rom = TestFiles.Rom();
        var loader = LoaderParts().SelectMany(p => LoadRoutines.Parse(rom, p.Start, p.End)).ToList();
        Assert.Equal([0x09DC5B, 0x18F81A, 0x18F81A, 0x1892DB, 0x18A903, 0x18C04C], loader.OfType<LoadRoutines.Decompress>().Select(d => d.SourceBank << 16 | d.Source));
        Assert.Equal([0x7F8000], loader.OfType<LoadRoutines.Upload>().Select(u => u.SourceBank << 16 | u.Source));
        var setup = LoadRoutines.Parse(rom, Stage6Setup.SetupStart, Stage6Setup.SetupEnd);
        Assert.Equal([0x18F8DB, 0x18F90C, 0x19F617, 0x0696E8, Stage6Setup.FixedPageBlock, Stage6Setup.Bg3TilesBlock, Stage6Setup.Bg3MapBlock],
            setup.OfType<LoadRoutines.Decompress>().Select(d => d.SourceBank << 16 | d.Source));
        Assert.Equal([0x7000, 0x5700, 0x5880], setup.OfType<LoadRoutines.Upload>().Select(u => u.VramWord));
    }

    private static (int Start, int End)[] LoaderParts() => Stage6Setup.LoaderParts;

    /// <summary>What the loading code writes to video memory equals the dump at frame 100,018 (stage 6 plays from 98,131), except the sprite
    /// tiles the ship and the enemies stream in and the few BG tiles the stage rewrites.</summary>
    [SkippableFact]
    public void VideoMemoryEqualsTheDump()
    {
        var memory = Stage6Setup.LoadMemory(TestFiles.Rom());
        var vram = File.ReadAllBytes(TestFiles.Capture("stage6-20261113/vram-100018.bin"));
        int compared = 0, differing = 0;
        for (int i = 0; i < 0x10000; i++)
        {
            if (!memory.VramWritten[i] || i >= 0xC000 || i >= 2 * Stage6Setup.BgTileWord + Stage6Setup.LoadedBgTiles * 32 && i < 2 * 0x5000) continue;   // sprite tiles are streamed; BG tiles 635-767 are older $7F contents
            compared++;
            if (memory.Vram[i] != vram[i]) differing++;
        }
        Assert.True(compared >= 0x4F60 + 0x1800, $"only {compared} bytes compared");
        Assert.Equal(0, differing);
    }

    /// <summary>The palette buffer rebuilt from the capture's c rows at frame 100,019 equals the stage's start palette except the colours the
    /// game rewrites by then.</summary>
    [SkippableFact]
    public void PaletteEqualsTheCapture()
    {
        var palette = Stage6Setup.Palette(TestFiles.Rom());
        var captured = new int[256];
        foreach (var line in File.ReadLines(TestFiles.Capture("stage6-20261113/stage-39.csv")))
        {
            if (!line.StartsWith("c,")) continue;
            var parts = line.Split(',');
            if (int.Parse(parts[1]) > 100019) break;
            foreach (var item in parts[2].Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                var kv = item.Split(':');
                captured[int.Parse(kv[0])] = Convert.ToInt32(kv[1], 16);
            }
        }
        var differing = Enumerable.Range(0, 256).Where(c => Palettes.Colour(palette, c) != captured[c]).ToArray();
        Assert.True(differing.All(c => Stage6Setup.RunTimeColours.Contains(c)), "colours differing: " + string.Join(",", differing));
    }

    /// <summary>Every aligned 4-tile column of the 64 x 64 BG1 tilemap (word 0) and BG2's (word $1000) in the dumps 100,018 and 100,200 is a
    /// column of the map, except the few the fetch was writing or enemies changed (at least 240 of the 256 entries equal; all but 3 of 16).</summary>
    [SkippableFact]
    public void MapsMatchTheDumpedTilemaps()
    {
        var (bg1, bg2) = StageMaps.Stage6(Stage6Setup.LoadMemory(TestFiles.Rom()).Wram7E);
        Assert.Equal((96, 96), (bg1.WidthInMetatiles / 1, bg2.WidthInMetatiles / 1));
        foreach (int frame in new[] { 100018, 100200 })
        {
            var vram = File.ReadAllBytes(TestFiles.Capture($"stage6-20261113/vram-{frame}.bin"));
            foreach (var (layer, word, allowed) in new[] { (bg1, 0x0000, 3), (bg2, 0x1000, 3) })
            {
                var columns = Enumerable.Range(0, layer.WidthInMetatiles).Select(c =>
                    Enumerable.Range(0, 256).Select(i => (int)layer.EntryAt(c * 4 + i % 4, i / 4).Value).ToArray()).ToList();
                int missing = 0;
                for (int band = 0; band < 16; band++)
                {
                    var key = Enumerable.Range(0, 256).Select(i =>
                    {
                        int x = band * 4 + i % 4, y = i / 4, a = (word + (x / 32) * 0x400 + (y / 32) * 0x800 + (y % 32) * 32 + x % 32) * 2;
                        return vram[a] | vram[a + 1] << 8;
                    }).ToArray();
                    if (!columns.Any(c => c.Zip(key).Count(p => p.First == p.Second) >= 240)) missing++;   // BG2: a few entries of columns 10-13 differ in every dump (Hypothesis: animated)
                }
                Assert.True(missing <= allowed, $"frame {frame}, {layer.Name}: {missing} of 16 tile columns are not map columns");
            }
        }
    }

    /// <summary>The base part: with the script's loads applied (<see cref="Stage6Setup.LoadBaseMemory"/>) the four BG tile blocks equal the dumps and
    /// every aligned 4-tile column of the 64 x 32 BG1 tilemap (word 0) and BG2's (word $0800) is a column of the map (stage 2's format).</summary>
    [SkippableFact]
    public void BaseMapsMatchTheDumpedTilemaps()
    {
        var memory = Stage6Setup.LoadBaseMemory(TestFiles.Rom());
        var (bg1, bg2) = StageMaps.Stage6Base(memory.Wram7E);
        Assert.Equal((216, 24), (bg1.WidthInMetatiles, bg2.WidthInMetatiles));
        foreach (int frame in new[] { 106200, 109800, 112200 })
        {
            var vram = File.ReadAllBytes(TestFiles.Capture($"stage6-20261113/vram-{frame}.bin"));
            for (int n = 0x1000; n < 0x5000; n += 16)
                Assert.True(vram.AsSpan(2 * n, 32).SequenceEqual(memory.Vram.AsSpan(2 * n, 32)), $"frame {frame}: tile at word ${n:X4}");
            foreach (var (layer, word, allowed) in new[] { (bg1, 0x0000, 1), (bg2, 0x0800, frame == 106200 ? 9 : 0) })
            {
                var columns = Enumerable.Range(0, layer.WidthInMetatiles).Select(c =>
                    Enumerable.Range(0, 128).Select(i => (int)layer.EntryAt(c * 4 + i % 4, i / 4).Value).ToArray()).ToList();
                int missing = 0;
                for (int band = 0; band < 16; band++)
                {
                    var key = Enumerable.Range(0, 128).Select(i =>
                    {
                        int x = band * 4 + i % 4, y = i / 4, a = (word + (x / 32) * 0x400 + y * 32 + x % 32) * 2;
                        return vram[a] | vram[a + 1] << 8;
                    }).ToArray();
                    if (!columns.Any(c => c.SequenceEqual(key))) missing++;
                }
                Assert.True(missing <= allowed, $"frame {frame}, {layer.Name}: {missing} of 16 tile columns are not map columns");
            }
        }
    }
}
