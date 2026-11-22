using Axelay.Core.Stage;

namespace Axelay.Core.Tests.Replay;

/// <summary>Stage 6's vertical camera and starfield rows (M5 step 12ah3, docs/stage6-findings.md section 11) against the capture. Skips without the captures.</summary>
public class Stage6PictureReplayTests
{
    /// <summary>The camera of gate 1 ($00:D0EE, 98,132-104,307): $58/$5A, $1E22 and $1E26 on every step, from the ship's height word as the step began.</summary>
    [SkippableFact]
    public void TheCameraFollowsTheCapture()
    {
        var capture = ShipCapture.Stage6();
        Skip.If(capture == null, "no stage 6 capture");
        var steps = capture.Steps;
        var camera = new Stage6Camera();
        int compared = 0;
        var failures = new List<string>();
        for (int i = 1; i < steps.Count && failures.Count < 5; i++)
        {
            if (steps[i - 1].Word(0x0358) != 1 || steps[i].Word(0x0358) != 1) { camera.Seed(steps[i].Word(0x58), steps[i].Word(0x5A), steps[i].Word(0x1E22), steps[i].Word(0x1E26)); continue; }
            camera.Step(steps[i - 1].Word(0x1008));
            compared++;
            var expect = (steps[i].Word(0x58), steps[i].Word(0x5A), steps[i].Word(0x1E22), steps[i].Word(0x1E26));
            var got = (camera.Word58, camera.Word5A, camera.Bg1V, camera.Bg2V);
            if (expect != got) failures.Add($"step at frame {steps[i].Frame}: original {expect}, port {got}");
        }
        Assert.True(failures.Count == 0, $"{compared} steps compared: " + string.Join(" | ", failures));
        Assert.True(compared > 5000, $"only {compared} steps");
    }

    /// <summary>BG3's 19 star rows: seeded from the z row at frame 100,020 (the table $7E:F600-$F7FF), advanced by $00:B0AB on every step of the gates 1, 2, 3 and 5 (not 4), equal to the
    /// z rows (one a second) until the table's channel ends at 109,080.</summary>
    [SkippableFact]
    public void TheStarRowsFollowTheTables()
    {
        var capture = ShipCapture.Stage6();
        Skip.If(capture == null, "no stage 6 capture");
        var folder = ShipCapture.Stage6Folder()!;
        var rows = new SortedDictionary<int, byte[]>();
        for (int n = 39; File.Exists(Path.Combine(folder, $"stage-{n}.csv")) && n <= 43; n++)
            foreach (var line in File.ReadLines(Path.Combine(folder, $"stage-{n}.csv")))
                if (line.StartsWith("z,") && line.Contains(",7E:F600,6,") == false && line.Contains(",6,7E:F600,"))
                {
                    var f = line.Split(',');
                    rows[int.Parse(f[1])] = Convert.FromHexString(f[4]);
                }
        Assert.True(rows.Count > 100);
        ushort W(byte[] b, int a) => (ushort)(b[a] | b[a + 1] << 8);
        var first = rows.First();
        var stars = new Stage6Stars();
        stars.Seed(Enumerable.Range(0, 19).Select(i => W(first.Value, 0x102 + 2 * i)).ToList(), Enumerable.Range(0, 19).Select(i => W(first.Value, 0x142 + 2 * i)).ToList(),
            Enumerable.Range(0, 19).Select(i => W(first.Value, 0x182 + 2 * i)).ToList());
        var steps = capture.Steps;
        int start = steps.ToList().FindIndex(s => s.Frame >= first.Key);
        // the model's state after each step; a z row is the state at the end of its frame, within a step of the step that carries its frame number
        // (which of the frame's callbacks logs first varies: the same one-step ambiguity as the f and s rows)
        var after = new List<(int Frame, ushort[] Whole, ushort[] Fraction)> { (steps[start].Frame, [.. stars.Whole], [.. stars.Fraction]) };
        for (int i = start + 1; i < steps.Count && steps[i].Frame <= rows.Keys.Max() + 2; i++)
        {
            int gate = steps[i - 1].Word(0x0358);
            if (gate is >= 1 and <= 3 or 5) stars.Step();
            after.Add((steps[i].Frame, [.. stars.Whole], [.. stars.Fraction]));
        }
        int compared = 0;
        var failures = new List<string>();
        foreach (var row in rows.Skip(1))
        {
            int j = after.FindLastIndex(a => a.Frame <= row.Key);
            if (j < 0 || j + 1 >= after.Count) continue;
            compared++;
            bool Matches(int k) => Enumerable.Range(0, 19).All(r => W(row.Value, 0x102 + 2 * r) == after[k].Whole[r] && W(row.Value, 0x142 + 2 * r) == after[k].Fraction[r]);
            if (!(Matches(j) || Matches(j + 1) || j > 0 && Matches(j - 1)) && failures.Count < 5)
                failures.Add($"z row at frame {row.Key} matches no step near {after[j].Frame}");
        }
        Assert.True(failures.Count == 0, $"{compared} rows compared: " + string.Join(" | ", failures));
        Assert.True(compared > 100, $"only {compared} rows");
    }
}
