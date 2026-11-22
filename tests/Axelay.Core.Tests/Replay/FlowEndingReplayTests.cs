using Axelay.Core.Flow;
using Axelay.Core.Objects;
using Axelay.Core.Player;
using Axelay.Core.Stage;

namespace Axelay.Core.Tests.Replay;

/// <summary>
/// M6 step 8: the ending against captures/ending-20261117 (log-flow.lua with AXELAY_ENDING_ROWS: s rows and per step the x and e rows, the shown
/// palette (c), the target (t) and the sprite buffer (b) when they change), from stage 6's clear (mode $0B) through the ending (mode $0C) into
/// the next loop's weapon select, at the four levels (normal as captured; easy, hard and beyond hard by AXELAY_ENDING_LEVEL). Skips without
/// the captures.
/// </summary>
public partial class FlowReplayTests
{
    /// <summary>The ending's tables from the base pack.</summary>
    public static EndingTables EndingTables()
    {
        var pack = BasePack();
        var f = pack.Ending()!;
        var t = pack.Tables()!;
        IReadOnlyList<ushort> U(IEnumerable<int> c) => [.. c.Select(x => (ushort)x)];
        IReadOnlyDictionary<int, IReadOnlyList<SpritePiece>> Frames(SortedDictionary<string, List<int[]>> frames) =>
            frames.ToDictionary(p => Convert.ToInt32(p.Key[4..], 16),
                p => (IReadOnlyList<SpritePiece>)[.. p.Value.Select(x => new SpritePiece((sbyte)x[0], (sbyte)x[1], (ushort)x[2]))]);
        return new EndingTables(
            [.. f.Scenes.Select(s => new IntroScene(s.Name, [.. s.PaletteLoads.Select(l => new IntroColours(l.Into == "live", l.FirstColour, U(l.Colours)))],
                s.Mode, s.Main, s.Sub, s.Math))],
            U(f.ShipColours), [.. f.PilotText.Select(e => (e[0], e[1]))], [.. f.StaffPages.Select(p => (IReadOnlyList<int>)p)], f.HardText, f.EasyText,
            U(f.StaffColours), U(f.StaffColours2), U(f.StarColours), U(f.EarthColours), f.MatrixAngles, f.MatrixIndices, f.MatrixTable,
            Frames(f.Frames), Frames(f.SmallFrames), new MotionTables(t.SineE129, t.SineE329, t.SineE529, t.Perspective));
    }

    /// <summary>Each run from stage 6's clear to the next loop's weapon select (beyond hard: to the capture's end, the ending never hands over):
    /// mode, sub-state, $36, $D6, $56, $0E00-$0E10, $1E00, the scrolls, $0E0A, $0E12-$0E20 (centre, angle, scales, matrix), the level and LEVEL,
    /// the shown palette and the target (all 256 colours) and the sprite buffer, every step.</summary>
    [SkippableTheory]
    [InlineData("normal", 0x15)]
    [InlineData("level0", 0x13)]
    [InlineData("level2", 0x11)]
    [InlineData("level3", 0x11)]
    public void StageSixClearRunsTheEnding(string run, int lastSub)
    {
        var file = Path.Combine(ShipCapture.RepoRoot(), "captures", "ending-20261117", run, "flow.csv");
        Skip.IfNot(File.Exists(file), $"no captures/ending-20261117/{run} (M6 step 8, captures/ending-20261117/run.sh)");
        var lines = File.ReadLines(file).Select(l => l.TrimEnd().Split(',')).ToList();
        var rows = lines.Where(f => f[0] == "s").Select(f =>
        {
            ushort H(int i) => Convert.ToUInt16(f[i], 16);
            return new FlowRow(int.Parse(f[1]), H(2), H(3), H(4), H(5), H(6), (Pad)H(7), H(9), H(10), H(11), H(12), H(13))
            { More = [.. Enumerable.Range(15, 28).Select(i => (int)H(i))] };
        }).ToList();
        int Hex(string v) => Convert.ToInt32(v, 16);
        var x = lines.Where(f => f[0] == "x").ToDictionary(f => int.Parse(f[1]), f => f.Skip(2).Select(Hex).ToArray());
        var e = lines.Where(f => f[0] == "e").ToDictionary(f => int.Parse(f[1]), f => f.Skip(2).Select(Hex).ToArray());
        var changes = lines.Where(f => f[0] is "c" or "t" or "b").Select(f => (Kind: f[0], Frame: int.Parse(f[1]), Data: f.Skip(2).ToArray())).ToList();

        int at = rows.FindIndex(r => r.Mode == (int)FlowMode.StageClear);
        Assert.True(at > 0, "no stage clear in the run");
        var first = rows[at];
        var ending = rows.First(r => r.Mode == (int)FlowMode.Ending);
        var flow = new GameFlow(MakeRun, WeaponTables(), ContinueTables(), sound: SoundCapture.Tables(), at: new FlowState((FlowMode)first.Mode, first.Sub, first.Step, first.Clock,
            first.Random, first.Timer ?? 0, first.Slot ?? 0, first.Fade ?? 0), progress: new GameProgress(first.Continues!.Value, first.Stage!.Value),
            lastPad: rows[at - 1].NextPad, ending: EndingTables());
        for (int i = 0; i < 8; i++) flow.Options.Values[i] = ending.More![17 + i];   // as the level runs set LEVEL at the ending's first step
        flow.Difficulty = e[ending.Frame][8];

        int ci = 0, endingSteps = 0;
        bool kept = false;
        string[]? shown = null, target = null, sprites = null;
        var (failures, steps, seen) = Replay(flow, rows.Skip(at).ToList(), until: (int)FlowMode.StageSetup, more: (r, f, check) =>
        {
            while (ci < changes.Count && changes[ci].Frame <= r.Frame)
            {
                var c = changes[ci++];
                if (c.Kind == "c") shown = c.Data; else if (c.Kind == "t") target = c.Data; else sprites = c.Data;
            }
            var er = e[r.Frame];
            if (r.Mode == (int)FlowMode.WeaponSelect)
            {
                check("$1E3A", er[8], f.Difficulty);
                check("$1E5A", er[9], f.Options.Level);
                return;
            }
            if (r.Mode == (int)FlowMode.Ending && r.Sub == 1 && !kept && shown != null && target != null && (kept = true))
                f.EndingLogic!.KeepColours(ColourRow(shown), ColourRow(target));   // the colours stage 6 leaves after the set-up
            if (r.Mode != (int)FlowMode.Ending || f.Mode != FlowMode.Ending || r.Sub == 0) return;   // sub-state 0: the state stage 6 left
            endingSteps++;
            var ending = f.EndingLogic!;
            var view = f.Ending!;
            var m = r.More!;
            var k = ending.Counters;
            check("$0E04", m[0], k.E04);
            check("$0E06", m[1], k.E06);
            check("$0E08", m[2], k.E08);
            check("$1E00", m[3], f.Brightness);
            check("$1E20", m[4], view.Bg1H);
            check("$1E22", m[5], view.Bg1V);
            check("$1E24", m[6], view.Bg2H);
            check("$1E26", m[7], view.Bg2V);
            check("$0E0A", x[r.Frame][0], k.E0A);
            check("$0E12", er[0], view.CentreY);
            check("$0E14", er[1], k.E14);
            check("$0E16", er[2], k.E16);
            check("$0E18", er[3], k.E18);
            check("matrix A", er[4], view.Matrix.A);
            check("matrix B", er[5], view.Matrix.B);
            check("matrix C", er[6], view.Matrix.C);
            check("matrix D", er[7], view.Matrix.D);
            CheckColours("shown colour", shown, view.Palette, check);
            CheckColours("target colour", target, ending.Target, check);
            CheckSprites(sprites, view.Sprites, check);
        }, soundRun: run == "normal" ? "ending" : run);
        Assert.True(failures.Count == 0, $"{failures.Count} differences in {steps} steps:\n{string.Join("\n", failures)}");
        Assert.Contains(((int)FlowMode.Ending, lastSub), seen);
        Assert.True(endingSteps > 9000, $"only {endingSteps} ending steps");
        if (run != "level3") Assert.Equal(FlowMode.WeaponSelect, flow.Mode);
    }

    private static IReadOnlyList<ushort> ColourRow(string[] row) =>
        [.. Enumerable.Range(0, 256).Select(i => (ushort)Convert.ToInt32(row[0].Substring(4 * i + 2, 2) + row[0].Substring(4 * i, 2), 16))];
}
