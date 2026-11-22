using Axelay.Core.Objects;

namespace Axelay.Core.Tests.Replay;

/// <summary>
/// Shots, sparks and the bomb against captures/ship-* (tools/mesen/log-ship.lua): after every logic step, every record of the
/// player-object pool ($1018-$12B7: all 24 bytes of each live record; free records must be free in the port too), the object
/// offsets ($84, $86, $B8/$B9) and the random state before the object loop. Stand-ins: <see cref="ShipReplay"/>.
/// Skips without the capture.
/// </summary>
public class PlayerObjectReplayTests
{
    [SkippableTheory]
    [InlineData("ship")]
    [InlineData("stage")]
    [InlineData("easy1")]
    [InlineData("hard1")]
    [InlineData("beyond1")]
    [InlineData("death")]
    [InlineData("continue")]
    public void PlayerObjectsFollowTheCapture(string which)
    {
        var (loaded, reason) = ReplayCaptures.Get(which);
        Skip.If(loaded == null, reason);
        var capture = loaded!;
        Skip.If(capture.Steps.All(s => s.Hook == null), "capture without hook rows (needs log-ship.lua from M3 step 5b)");
        var replay = new ShipReplay(capture);
        var run = replay.Run;

        var failures = new List<string>();
        int liveCompared = 0;
        var kinds = new SortedSet<int>();
        for (int i = 0; i < capture.Steps.Count; i++)
        {
            var s = capture.Steps[i];
            replay.Step(i);

            var expectOffsets = (s.Word(0x84), s.Word(0x86), s.Word(0xB8));
            var gotOffsets = (run.Offsets.X, run.Offsets.Y, (ushort)(run.Offsets.GroundX | run.Offsets.GroundY << 8));
            if (run.Mode == Stage.StageMode.Play && expectOffsets != gotOffsets && failures.Count < 15)
                failures.Add($"step {i} (frame {s.Frame}): offsets original {expectOffsets}, port {gotOffsets}");

            for (int slot = 0; slot < PlayerObjects.Count; slot++)
            {
                var port = run.Objects.Slots[slot];
                if (s.Objects.TryGetValue(slot + 1, out var original))
                {
                    liveCompared++;
                    kinds.Add(original[0]);
                    var mine = port.ToBytes();
                    if (!mine.AsSpan().SequenceEqual(original) && failures.Count < 15)
                        failures.Add($"step {i} (frame {s.Frame}) slot {slot}:\n  original {Convert.ToHexString(original)}\n  port     {Convert.ToHexString(mine)}");
                }
                else if (!port.IsFree && failures.Count < 15)
                    failures.Add($"step {i} (frame {s.Frame}) slot {slot}: free in the original, port {Convert.ToHexString(port.ToBytes())}");
            }
        }
        failures.AddRange(replay.RandomMismatches.Select(m => "random state before the loop, " + m));
        Assert.True(failures.Count == 0, $"{failures.Count}+ mismatches over {capture.Steps.Count} steps:\n" + string.Join("\n", failures.Take(20)));
        Assert.True(liveCompared > (which == "death" ? 20000 : which == "continue" ? 15000 : 40000), $"only {liveCompared} live records compared");
        Assert.Superset(new SortedSet<int> { 4, 5, 7, 8, 9, 0x0C, 0x12 }, kinds);
    }
}

/// <summary>
/// The ground under objects (<see cref="Stage.StageGround"/>) against the game's RAM tilemap $7E:4000 dumped by the capture
/// at frames 120 and 3000 (rows 0-31, 64 entries each), including the row that is half refilled at frame 3000.
/// </summary>
public class StageGroundTests
{
    [SkippableFact]
    public void GroundMatchesTheRamTilemap()
    {
        var path = ShipCapture.FindFile();
        Skip.If(path == null, "no captures/ship-*/ship-*.csv");
        var capture = ShipCapture.Load(path!);
        string stamp = Path.GetFileNameWithoutExtension(path!)["ship-".Length..];
        var dumps = new[] { 120, 3000 }.Select(f => (Frame: f, File: Path.Combine(Path.GetDirectoryName(path!)!, $"bg1buf-{stamp}-{f}.bin")))
            .Where(d => File.Exists(d.File)).ToList();
        Skip.If(dumps.Count == 0, "capture without bg1buf dumps");
        var replay = new ShipReplay(capture);

        var failures = new List<string>();
        int compared = 0;
        foreach (var (frame, file) in dumps)
        {
            var bytes = File.ReadAllBytes(file);
            int last = capture.Steps.ToList().FindLastIndex(s => s.Frame <= frame);
            while (replay.Run.Steps <= last) replay.Step((int)replay.Run.Steps);
            for (int row = 0; row < bytes.Length / 128; row++)
                for (int column = 0; column < 64; column++)
                {
                    int original = bytes[(row * 64 + column) * 2] | bytes[(row * 64 + column) * 2 + 1] << 8;
                    int port = replay.Run.Ground!.EntryAt(column, row);
                    compared++;
                    if (original != port && failures.Count < 10) failures.Add($"frame {frame} row {row} column {column}: original ${original:X4}, port ${port:X4}");
                }
        }
        Assert.True(failures.Count == 0, string.Join("\n", failures));
        Assert.True(compared >= 2048, $"only {compared} entries compared");
    }

    /// <summary>The stage capture's BG1 tilemap in video memory (word address 0, four 32x32 screens) against the port's ground
    /// where type $8C has drawn its tile pictures ($02:F83F): at frames 9,000, 9,600 and 10,001 every cell showing a written
    /// entry must equal video memory (147, 98 and 44 cells), at 10,200 (no picture shown, no row half sent) the whole map, and
    /// at 10,800 (the rows read from $7E:7000-$77FF before the final boss) the whole map but the two newest fetched rows (the
    /// original's RAM tilemap has the newer one there, its video memory not yet).
    /// Elsewhere the newest fetched row reaches video memory a little later than the RAM tilemap, so other cells may differ.</summary>
    [SkippableFact]
    public void TilePicturesMatchTheStageVideoMemory()
    {
        var capture = ReplayCaptures.StageUntilPorted();
        var files = ShipCapture.FindStageFiles();
        Skip.If(capture == null || files == null, "no captures/stage-*");
        int[] frames = [9000, 9600, 10001, 10200, 10800];
        string Dump(int frame) => Path.Combine(Path.GetDirectoryName(files![0])!, $"vram-{frame}.bin");
        Skip.If(frames.Any(f => !File.Exists(Dump(f))) || capture!.Steps[^1].Frame < frames[^1], "no video memory dumps within the replay");
        var replay = new ShipReplay(capture!);

        var failures = new List<string>();
        int written = 0;
        foreach (int frame in frames)
        {
            var bytes = File.ReadAllBytes(Dump(frame));
            int last = capture!.Steps.ToList().FindLastIndex(s => s.Frame <= frame);
            while (replay.Run.Steps <= last) replay.Step((int)replay.Run.Steps);
            var ground = (Stage.StageGround)replay.Run.Ground!;
            for (int row = 0; row < 64; row++)
                for (int column = 0; column < 64; column++)
                {
                    bool shown = ground.MapTileRow(column, row) is { } m && ground.Written.ContainsKey((column, m));
                    if (shown) written++;
                    else if (frame < 10200) continue;
                    int newest = (replay.Run.Scroll.Bg1Fetched - 1 - (column >> 2)) >> 4;
                    if (frame > 10200 && ((row >> 2) + newest) % 16 >= 14) continue;   // the two newest rows reach video memory later
                    int word = (column & 0x20) << 5 | (row & 0x20) << 6 | (row & 0x1F) << 5 | column & 0x1F;
                    int original = bytes[2 * word] | bytes[2 * word + 1] << 8;
                    int port = ground.EntryAt(column, row);
                    if (original != port && failures.Count < 10) failures.Add($"frame {frame} row {row} column {column}: original ${original:X4}, port ${port:X4}");
                }
        }
        Assert.True(failures.Count == 0, string.Join("\n", failures));
        Assert.True(written >= 280, $"only {written} written cells compared");
    }
}
