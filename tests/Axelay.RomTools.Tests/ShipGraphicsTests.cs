namespace Axelay.RomTools.Tests;

/// <summary>
/// The ship's streamed tiles rebuilt from the ROM ($02:8001, sources $0A:ECBB and $0C:EC88) against VRAM dumps of sprite tiles
/// 0-31 taken every 150 frames by tools/mesen/log-ship.lua, with the frame number $60 of the steps before the dump.
/// </summary>
public class ShipGraphicsTests
{
    private const string Capture = "ship-20261012/ship-20261017-005615.csv";

    [SkippableFact]
    public void StreamedTilesEqualTheCapturedVram()
    {
        var rom = TestFiles.Rom();
        var csv = TestFiles.Capture(Capture);
        var folder = Path.GetDirectoryName(csv)!;
        var stamp = Path.GetFileNameWithoutExtension(csv)["ship-".Length..];
        // frame number $60 after each logged step, by video frame
        var frames = File.ReadLines(csv).Where(l => l.StartsWith("l,")).Select(l => l.Split(','))
            .Select(f => (Frame: int.Parse(f[1]), Ship: Convert.ToInt32(f[14], 16))).ToList();
        var source = ShipGraphics.Stage1Source(rom);
        var offsets = ShipGraphics.FrameOffsets(rom);

        int compared = 0;
        var failures = new List<string>();
        foreach (var file in Directory.GetFiles(folder, $"shipvram-{stamp}-*.bin"))
        {
            int frame = int.Parse(Path.GetFileNameWithoutExtension(file).Split('-')[^1]);
            var vram = File.ReadAllBytes(file);
            // the interrupt streams the frame number the last steps left; accept any of the last six steps (streaming runs on even steps only, after the step)' numbers
            var recent = frames.Where(f => f.Frame <= frame).TakeLast(6).Select(f => f.Ship).Distinct().ToList();
            if (recent.Count == 0 || recent.Contains(ShipGraphics.HalfFrame) || recent.Contains(0)) continue;
            compared++;
            var spawned = ShipGraphics.Tiles(source, offsets, ShipGraphics.HalfFrame);   // tiles 8-15, 24-31 since the last spawn
            if (!recent.Any(n => ShipGraphics.Tiles(source, offsets, n, spawned).AsSpan().SequenceEqual(vram)))
                failures.Add($"frame {frame}: frame numbers {string.Join(",", recent)}");
        }
        Assert.True(failures.Count == 0, string.Join("\n", failures));
        Assert.True(compared >= 20, $"only {compared} dumps compared");
    }

    [SkippableFact]
    public void FrameOffsetsAreTheTableSeenInTheRom()
    {
        var offsets = ShipGraphics.FrameOffsets(TestFiles.Rom());
        Assert.Equal([0x0000, 0x0100, 0x0900, 0x0C00, 0x0500, 0x0800, 0x0000, 0x0400, 0x0D00, 0x1000, 0x1100, 0x1400, 0x1500,
            0x1800, 0x1900, 0x1C00, 0x6000, 0x6100, 0x6400, 0x6900, 0x6500, 0x6800], offsets);
    }
}

/// <summary>Sprite page 0 built from the ROM for stage 1's loadout (weapons 2, 3, 7) against the snapshot and the capture.</summary>
public class SpritePageTests
{
    [SkippableFact]
    public void WeaponAndSparkTilesEqualTheSnapshot()
    {
        var rom = TestFiles.Rom();
        var snapshot = File.ReadAllBytes(TestFiles.Capture(TestFiles.SnapshotPrefix + "-vram.bin"));
        var page = SpritePage.Stage1(rom, [2, 3, 7], shipFrame: 6);
        Assert.Equal(snapshot[(0xC000 + 32 * 32)..(0xC000 + 128 * 32)], page[(32 * 32)..(128 * 32)]);
        foreach (var (_, tile, count) in SpritePage.Stage1Uploads)
        {
            int same = Enumerable.Range(tile, count).Count(t => snapshot.AsSpan(0xC000 + t * 32, 32).SequenceEqual(page.AsSpan(t * 32, 32)));
            Assert.True(same >= count - 2, $"tiles {tile}-{tile + count - 1}: {same} of {count} equal");
        }
    }
}
