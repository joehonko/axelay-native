namespace Axelay.Core.Tests.Replay;

/// <summary>
/// The final boss on screen (M4 sub-step 9f) against the stage capture: its BG1 picture (<see cref="Enemies.EnemySystem.PictureWrites"/>,
/// $03:EB3F) against the video-memory dumps, and its colours (script palette list 9, the glow $03:D710, the flash and destruction
/// blends) against the c rows.
/// </summary>
public class FinalBossPictureTests(Xunit.Abstractions.ITestOutputHelper output)
{
    /// <summary>Every BG1 tilemap word the boss's pieces wrote must hold the same entry in the dumps from 12,000 to 16,200 (the
    /// picture is complete at 12,000; the eye, mouth and halves change it later).</summary>
    [SkippableFact]
    public void PictureMatchesTheVideoMemory()
    {
        var capture = ReplayCaptures.StageUntilPorted();
        var files = ShipCapture.FindStageFiles();
        Skip.If(capture == null || files == null, "no captures/stage-*");
        int[] frames = [12000, 12600, 13200, 13800, 14400, 15000, 15001, 15600, 16200];
        string Dump(int frame) => Path.Combine(Path.GetDirectoryName(files![0])!, $"vram-{frame}.bin");
        Skip.If(frames.Any(f => !File.Exists(Dump(f))) || capture!.Steps[^1].Frame < frames[^1], "no video memory dumps within the replay");
        var replay = new ShipReplay(capture!);

        var written = new Dictionary<int, ushort>();
        var failures = new List<string>();
        int compared = 0, step = 0;
        foreach (int frame in frames)
        {
            int last = capture!.Steps.ToList().FindLastIndex(s => s.Frame < frame - 1);   // a dump shows the pieces of the steps two frames before it
            for (; step <= last; step++)
            {
                replay.Step(step);
                foreach (var (word, entry) in replay.Run.Enemies.PictureWrites) written[word] = entry;
            }
            var bytes = File.ReadAllBytes(Dump(frame));
            foreach (var (word, entry) in written)
            {
                compared++;
                int original = bytes[2 * word] | bytes[2 * word + 1] << 8;
                if (original != entry && failures.Count < 15) failures.Add($"frame {frame} word ${word:X4}: original ${original:X4}, port ${entry:X4}");
            }
        }
        output.WriteLine($"{written.Count} words written, {compared} compared");
        Assert.True(failures.Count == 0, string.Join("\n", failures));
        Assert.True(written.Count >= 150, $"only {written.Count} words written");
    }

    /// <summary>From script palette list 9 (frame 9,888's position) to the stage clear, every entry the port changed since then
    /// must hold the original's colour after every step.</summary>
    [SkippableFact]
    public void ColoursFollowTheCapture()
    {
        var capture = ReplayCaptures.StageUntilPorted();
        Skip.If(capture == null, "no captures/stage-*/stage-0.csv");
        var replay = new ShipReplay(capture!);
        var run = replay.Run;

        var original = new int[256];
        Array.Fill(original, -1);
        var failures = new List<string>();
        var since = new HashSet<int>();
        int compared = 0, glows = 0, firstStep = -1;
        for (int i = 0; i < capture!.Steps.Count; i++)
        {
            var s = capture.Steps[i];
            int version = run.Enemies.Palette.Version;
            replay.Step(i);
            foreach (var (index, colour) in s.PaletteChanges) original[index] = colour;
            if (firstStep < 0 && run.Script.PaletteLists.Contains(9)) firstStep = i;
            if (firstStep < 0) continue;
            if (run.Enemies.PaletteGlows.Count > 0) glows++;
            var changed = run.Enemies.Palette.Changed;
            if (run.Enemies.Palette.Version != version) since.UnionWith(changed.Keys);
            foreach (int index in since)
            {
                if (!changed.TryGetValue(index, out var colour)) continue;
                compared++;
                if (original[index] != colour && failures.Count < 15)
                    failures.Add($"step {i} (frame {s.Frame}) entry {index}: original {original[index]:X4}, port {colour:X4}");
            }
        }
        string summary = $"from step {firstStep}: {compared} entries compared, {glows} glow steps";
        output.WriteLine(summary);
        Assert.True(failures.Count == 0, $"{failures.Count}+ mismatches ({summary}):\n" + string.Join("\n", failures));
        Assert.True(firstStep > 0 && glows > 1000 && compared > 100000, summary);
    }
}
