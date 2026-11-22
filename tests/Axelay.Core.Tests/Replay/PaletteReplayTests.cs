using Axelay.Assets.Pack;
using Axelay.Core.Stage;

namespace Axelay.Core.Tests.Replay;

/// <summary>
/// The palette entries the logic changes (<see cref="PaletteBuffer"/>: the colour blend $03:E233, the script's palette lists) against
/// the stage capture's c rows (palette-buffer changes per step): after every step, every entry the port changed must hold the
/// original's colour, and every entry of palette rows 3 and 4 (48-79, the mid-boss's) must too, taking the pack's palette
/// where the port changed nothing.
/// Covers <see cref="ReplayCaptures.StageUntilPorted"/>; background entries (below 128) only: the whole palette is
/// <see cref="FullPaletteReplayTests"/>.
/// </summary>
public class PaletteReplayTests(Xunit.Abstractions.ITestOutputHelper output)
{
    [SkippableFact]
    public void BlendsFollowTheCapture()
    {
        var capture = ReplayCaptures.StageUntilPorted();
        Skip.If(capture == null, "no captures/stage-*/stage-0.csv");
        var pack = Pack.Load(ShipCapture.BasePackRoot());
        var loaded = pack.ReadJson<PaletteFile>(pack.Stage("stage1").Palette).Raw;
        var replay = new ShipReplay(capture!);
        var run = replay.Run;

        var original = new int[256];
        Array.Fill(original, -1);
        var failures = new List<string>();
        int compared = 0, rowsCompared = 0, blendSteps = 0;
        var byList = new SortedDictionary<int, int>();
        for (int i = 0; i < capture!.Steps.Count; i++)
        {
            var s = capture.Steps[i];
            replay.Step(i);
            foreach (var (index, colour) in s.PaletteChanges) original[index] = colour;
            var changed = run.Enemies.Palette.Changed;
            if (run.Enemies.PaletteBlends.Count > 0) blendSteps++;
            foreach (var (list, _) in run.Enemies.PaletteBlends) byList[list] = byList.GetValueOrDefault(list) + 1;
            string Blends() => string.Join(" ", run.Enemies.PaletteBlends.Select(b => $"${b.List:X4}/{b.Weight}"));

            foreach (var (index, colour) in changed.Where(c => c.Key < 128))
            {
                compared++;
                if (original[index] != colour && failures.Count < 15)
                    failures.Add($"step {i} (frame {s.Frame}) entry {index}: original {original[index]:X4}, port {colour:X4} (blends {Blends()})");
            }
            for (int index = 48; index < 80; index++)
            {
                if (original[index] < 0 || changed.ContainsKey(index)) continue;
                rowsCompared++;
                if (original[index] != loaded[index] && failures.Count < 15)
                    failures.Add($"step {i} (frame {s.Frame}) entry {index}: original {original[index]:X4}, port the pack's {loaded[index]:X4} (blends {Blends()})");
            }
        }
        string summary = $"{blendSteps} steps with blends, {compared} changed entries compared, {rowsCompared} pack colours compared; " +
                         "blends by list: " + string.Join(", ", byList.Select(b => $"${b.Key:X4}: {b.Value}"));
        output.WriteLine(summary);
        Assert.True(failures.Count == 0, $"{failures.Count}+ mismatches ({summary}):\n" + string.Join("\n", failures));
        Assert.True(blendSteps > 500 && compared > 10000 && rowsCompared > 10000, summary);
    }
}
