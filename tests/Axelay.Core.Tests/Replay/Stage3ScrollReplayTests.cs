using Axelay.Assets.Pack;
using Axelay.Core.Stage;

namespace Axelay.Core.Tests.Replay;

/// <summary>
/// Stage 3's top-view scroll replayed against captures/stage3-* (M5 step 12c, docs/stage3-findings.md section 9): StageScroll,
/// ScriptReader and HorizontalScroll fed from the base pack, started at the setup step, one port step per logged step. Per step the
/// positions ($080C, $1E22, $1E26), the trigger flag and the sideways scroll ($1E20, $1E24, $58-$5A) must match; the per-line
/// vertical tables ("z" rows $7E:F000 and $F200) and the haze table ($7E:F400) are compared on the frames they were logged, up to
/// the boss (which moves the layers itself). Stand-in for the ship: the sideways scroll takes the ship's X from the capture ($1006
/// after the step; the pull is derived from the accumulator's change, or the X itself where the capture shows the clamp). Skips
/// without the capture.
/// </summary>
public class Stage3ScrollReplayTests
{
    private sealed record Run(StageScroll Scroll, ScriptReader Reader, HorizontalScroll HScroll, ScrollFile Data);

    private static Run NewStage()
    {
        var pack = Pack.Load(ShipCapture.BasePackRoot());
        var stage = pack.Stage("stage3");
        var data = pack.Scroll("stage3", stage)!;
        var setup = new ScrollSetup(data.Layers[0].StartSpeed, data.Layers[0].SpeedAfterTrigger, data.Layers[1].SpeedAfterTrigger,
            data.TriggerDistance, data.Ramps.Select(r => new SpeedRamp(r.Target, r.Step)).ToList(), data.Brightness, data.FadeStepsPerLevel,
            Bg2StartSpeed: data.Layers[1].StartSpeed, TriggerOnBg1: data.TriggerLayer == "bg1",
            HorizontalRange: data.HorizontalRange, HorizontalBase: data.HorizontalBase);
        var records = pack.ReadJson<ScriptFile>($"stages/stage3/{stage.Script}").Records
            .Select(r => new ScriptRecord(r.Position, r.LevelFlags, r.Kind == "command", r.Type, r.Argument)).ToList();
        return new Run(new StageScroll(setup), new ScriptReader(records),
            new HorizontalScroll { Range = data.HorizontalRange, Base = data.HorizontalBase }, data);
    }

    /// <summary>The capture folder's "z" rows (frame, address, bytes).</summary>
    private static List<(int Frame, string Address, byte[] Bytes)> TableRows()
    {
        var folder = ShipCapture.Stage3Folder()!;
        var rows = new List<(int, string, byte[])>();
        for (int n = 16; n <= 23; n++)
            foreach (var line in File.ReadLines(Path.Combine(folder, $"stage-{n}.csv")))
                if (line.StartsWith("z,")) { var f = line.Split(','); rows.Add((int.Parse(f[1]), f[3], Convert.FromHexString(f[4]))); }
        return rows;
    }

    /// <summary>An HDMA table in work RAM as the value written on each line (header 0 ends it; repeat mode takes a unit per line).</summary>
    private static int[] Expand(byte[] ram, int unit, int lines = 224)
    {
        var result = new int[lines];
        int a = 0, line = 0, value = 0;
        int Unit() { int v = 0; for (int i = 0; i < unit; i++) v |= ram[a + i] << (8 * i); a += unit; return v; }
        while (line < lines && a < ram.Length && ram[a] != 0)
        {
            int header = ram[a++], count = header == 0x80 ? 128 : header & 0x7F;
            bool repeat = header > 0x80;
            if (!repeat) value = Unit();
            for (int i = 0; i < count && line < lines; i++)
            {
                if (repeat) value = Unit();
                result[line++] = value;
            }
        }
        for (; line < lines; line++) result[line] = value;
        return result;
    }

    private static int _slowdowns, _fromNext;

    private static (List<string> Failures, int Steps, int Horizontals, int Clamps, int Tables, int Hazes) Replay(Action<Run, int>? mutate = null)
    {
        var capture = ShipCapture.Stage3()!;
        var steps = capture.Steps;
        int setup = steps.ToList().FindIndex(s => s.Word(0x080C) == 0 && s.Word(0x081E) == 0);
        var run = NewStage();
        var failures = new List<string>();
        void Fail(string message) { if (failures.Count < 10) failures.Add(message); else failures.Add(""); }
        int slowdowns = 0, fromNext = 0, compared = 0, horizontals = 0, clamps = 0, tables = 0, hazes = 0;
        int endFrame = int.MaxValue;
        var shown = new SortedList<int, (ushort Bg1, ushort Bg2, bool Built)>();
        for (int i = setup + 1; i < steps.Count; i++)
        {
            var step = steps[i];
            if (step.Word(0x0600) == 0x92) { endFrame = step.Frame; break; }   // the mid-boss (not ported) slows the scroll: step 12e continues from here
            mutate?.Invoke(run, i - setup);
            run.Scroll.Step();
            int routine = run.Reader.StageRoutine;   // $0358 as the stage routine finds it (the script reads after it)
            run.Reader.Step(run.Scroll);
            compared++;
            var expect = (step.Word(0x080C), step.Word(0x1E22), step.Word(0x1E26), (step.Word(0x081E) & 0x8000) != 0);
            var got = (run.Scroll.Bg1.StagePosition, run.Scroll.Bg1.Position, run.Scroll.Bg2.Position, run.Scroll.Triggered);
            if (expect != got) Fail($"step at frame {step.Frame}: original {expect}, port {got}");
            shown[step.Frame] = (run.Scroll.Bg1.TablePosition, run.Scroll.Bg2.TablePosition, run.Scroll.TablesBuilt);

            // the sideways scroll, in play steps only ($00:C93E is the stage routine)
            if (!run.Scroll.LastStepWasPlay || routine is 0 or 2) continue;   // routine 2 (the boss) skips the centring ($00:CAA2)
            uint before = run.HScroll.Accumulator;
            uint after = (uint)(step.Word(0x58) | step.Word(0x5A) << 16) & 0xFFFFFF;
            ushort xAfter = step.Word(0x1006);
            int pull = ((int)((after - before) << 8) >> 8) / 2;       // 24-bit signed change, halved
            ushort derived = (ushort)((0x3B << 8) + (pull << 8) / 8);   // X's high byte is $3B + pull / 8
            bool matched = false;
            foreach (ushort x in new[] { derived, xAfter })
            {
                var trial = new HorizontalScroll { Range = run.Data.HorizontalRange, Base = run.Data.HorizontalBase };
                trial.Load(before);
                trial.Centre(x, run.Reader.PaletteRequest);
                if ((trial.Accumulator & 0xFFFFFF) == after && trial.Pixels == step.Word(0x1E20) && trial.Half == step.Word(0x1E24))
                {
                    run.HScroll.Load(trial.Accumulator);
                    matched = true;
                    if (trial.Clamped) clamps++;
                    break;
                }
            }
            horizontals++;
            if (!matched)
            {
                Fail($"step at frame {step.Frame} sideways: original acc {after:X6} pixels {step.Word(0x1E20):X4} half {step.Word(0x1E24):X4}, " +
                     $"port from {before:X6} X {xAfter:X4}");
                run.HScroll.Load(after);
            }
        }

        // the HDMA tables on the frames they were logged: the port's table position after the latest step that started before
        const int Lag = 1;
        var frames = shown.Keys;
        foreach (var (frame, address, bytes) in TableRows())
        {
            if (frame >= endFrame - 5) continue;
            int k = 0;
            while (k + 1 < frames.Count && frames[k + 1] <= frame - Lag) k++;
            if (frames[k] > frame - Lag || !shown[frames[k]].Built) continue;
            if (address == "7E:F400")
            {
                hazes++;
                var haze = Expand(bytes, 1);
                for (int line = 0; line < 224; line++)
                    if (haze[line] != run.Data.Haze[line]) { Fail($"frame {frame} haze line {line}: original {haze[line]:X2}, pack {run.Data.Haze[line]:X2}"); break; }
            }
            else if (address is "7E:F000" or "7E:F200")
            {
                tables++;
                int layer = address == "7E:F000" ? 0 : 1;
                // a slowdown frame (a step spanning two video frames) shows the table of the step before: accept that one too
                bool Matches(ushort position, int first)
                {
                    for (int line = first; line < 224; line++)
                    {
                        int o = line < 128 ? 4 + 2 * (line - 32) : 0xC5 + 2 * (line - 128);
                        if ((bytes[o] | bytes[o + 1] << 8) != StageScroll.VerticalScroll(run.Data.Layers[layer].Curve, run.Data.SkyLines, run.Data.SkyScroll, position, line)) return false;
                    }
                    return true;
                }
                ushort Position(int index) => layer == 0 ? shown[frames[index]].Bg1 : shown[frames[index]].Bg2;
                if (Matches(Position(k), run.Data.SkyLines)) continue;
                if (k > 0 && Matches(Position(k - 1), run.Data.SkyLines)) { slowdowns++; continue; }
                // a frame whose step started before the sample was logged shows the next step's table
                if (k + 1 < frames.Count && Matches(Position(k + 1), run.Data.SkyLines)) { fromNext++; continue; }
                Fail($"frame {frame} {address}: original table matches neither position {Position(k)} nor the one before");
            }
        }
        _slowdowns = slowdowns;
        _fromNext = fromNext;
        return (failures, compared, horizontals, clamps, tables, hazes);
    }

    [SkippableFact]
    public void Stage3ScrollFollowsTheCapture()
    {
        Skip.If(ShipCapture.Stage3() == null, "no captures/stage3-*/stage-16.csv");
        var (failures, steps, horizontals, clamps, tables, hazes) = Replay();
        Assert.True(failures.Count == 0, $"{failures.Count} mismatches ({steps} steps, {horizontals} sideways steps, {clamps} clamped, " +
            $"{tables} scroll tables, {hazes} haze tables compared):\n" + string.Join("\n", failures.Where(f => f != "")));
        Assert.True(steps > 5000 && horizontals > 5000, $"only {steps} steps, {horizontals} sideways");
        Assert.True(_slowdowns < 12 && _fromNext < 12, $"{_slowdowns} tables from the step before, {_fromNext} from the next step");
        Assert.True(tables > 100 && hazes > 50, $"only {tables} scroll tables, {hazes} haze tables");
    }

    /// <summary>Mutation check: each small change to the port's state must show as mismatches (the replay compares what it claims).</summary>
    [SkippableTheory]
    [InlineData("speeds")]
    [InlineData("bg2")]
    public void AChangedPortFailsTheReplay(string mutation)
    {
        Skip.If(ShipCapture.Stage3() == null, "no captures/stage3-*/stage-16.csv");
        var (failures, _, _, _, _, _) = Replay((run, step) =>
        {
            if (mutation == "speeds" && step == 2000) run.Scroll.SetSpeeds(0x11);
            if (mutation == "bg2" && step == 1500) run.Scroll.StartRamp(run.Scroll.Bg2, 0);
        });
        Assert.NotEmpty(failures);
    }
}
