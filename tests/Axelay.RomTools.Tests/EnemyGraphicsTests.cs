namespace Axelay.RomTools.Tests;

/// <summary>
/// The enemies' animated sprite tiles (<see cref="EnemyGraphics"/>) against the whole-VRAM dumps of the stage capture
/// (captures/stage-20261017/vram-&lt;frame&gt;.bin, tools/mesen/log-stage.lua): sprite tiles 192-225 and 240-241 must equal the
/// cycle frame the capture's "e" row logged ($62) one frame before.
/// </summary>
public class EnemyGraphicsTests
{
    [SkippableFact]
    public void CycleFramesMatchTheVramDumps()
    {
        var rom = TestFiles.Rom();
        var folder = TestFiles.Capture("stage-20261017");
        var cycle = EnemyGraphics.Stage1Cycle(rom);
        Assert.Equal([0x2000, 0x2480, 0x2900, 0x2D80, 0x3200, 0x3680, 0x3B00, 0x3F80, 0x4400, 0x4880, 0x4D00, 0x5180, 0x5600],
            EnemyGraphics.FrameAddresses(rom));

        var cycleAt = new Dictionary<int, int>();
        foreach (var file in Directory.GetFiles(folder, "stage-*.csv"))
            foreach (var line in File.ReadLines(file))
                if (line.StartsWith("e,"))
                {
                    var f = line.Split(',');
                    cycleAt[int.Parse(f[1])] = Convert.ToInt32(f[7], 16);
                }

        int compared = 0;
        var failures = new List<string>();
        foreach (var dump in Directory.GetFiles(folder, "vram-*.bin"))
        {
            int frame = int.Parse(Path.GetFileNameWithoutExtension(dump)["vram-".Length..]);
            // the dump is taken at the end of a frame, before that frame's interrupt uploads: it holds the cycle logged a frame earlier
            if (!cycleAt.TryGetValue(frame - 1, out int c) || c >= EnemyGraphics.CycleFrames || frame > 16700) continue;   // stage 1 only
            var vram = File.ReadAllBytes(dump);
            var expected = cycle.AsSpan(c * EnemyGraphics.FrameBytes, EnemyGraphics.FrameBytes);
            bool same = vram.AsSpan(0xC000 + EnemyGraphics.FirstTile * 32, 0x440).SequenceEqual(expected[..0x440])
                        && vram.AsSpan(0xC000 + EnemyGraphics.SecondTile * 32, 0x40).SequenceEqual(expected[0x440..]);
            compared++;
            if (!same) failures.Add($"frame {frame} (cycle {c})");
        }
        Assert.True(failures.Count == 0, $"{failures.Count} of {compared} dumps differ: {string.Join(", ", failures.Take(10))}");
        Assert.True(compared >= 20, $"only {compared} dumps compared");
    }
}
