using Axelay.Assets.Pack;
using Axelay.Core.Stage;

namespace Axelay.Core.Tests.Replay;

/// <summary>
/// Stage 4's scroll, camera and water replayed against captures/stage4-* (M5 step 12n, docs/stage4-findings.md section 9):
/// StageScroll, ScriptReader and Stage4Water, fed from the base pack and started at the setup step, step once per logged step and
/// must reproduce the positions, the trigger bits, the camera and BG2's vertical position on every step; the scroll registers
/// ("f" and "s" rows) on every frame; the ripple's HDMA table ("z" rows) wherever it was logged. The ship's height comes from the
/// capture: the routine reads it and the ship moves after it. Skips without the capture.
/// </summary>
public class Stage4ScrollReplayTests
{
    /// <summary>The f/s rows show the registers of the step that started two frames earlier (as on stage 2); HDMA tables are read live.</summary>
    private const int RegisterLag = 2;

    // docs/stage4-findings.md section 3: from this frame channel 6 writes BG1's horizontal scroll per line (table $7E:F400)
    private const int DeathWaveFrom = 80881;

    private sealed record Run(StageScroll Scroll, ScriptReader Reader, Stage4Water Water, PaletteBuffer Palette);

    private static Run NewStage()
    {
        var pack = Pack.Load(ShipCapture.BasePackRoot());
        var stage = pack.Stage("stage4");
        var data = pack.SideScroll("stage4", stage)!;
        var setup = new ScrollSetup(data.Layers[0].StartSpeed, data.Layers[0].SpeedAfterTrigger, data.Layers[1].SpeedAfterTrigger,
            data.TriggerDistance, data.Ramps.Select(r => new SpeedRamp(r.Target, r.Step)).ToList(), data.Brightness, data.FadeStepsPerLevel,
            SideView: true, TriggerOnBg1: true, FetchShift: data.FetchShift, Bg2StopDistance: data.Bg2StopDistance);
        var records = pack.ReadJson<ScriptFile>($"stages/stage4/{stage.Script}").Records
            .Select(r => new ScriptRecord(r.Position, r.LevelFlags, r.Kind == "command", r.Type, r.Argument)).ToList();
        var water = new Stage4Water(data.CameraStart!.Value, pack.Tables()!.SineE129, data.WaterColours!);
        return new Run(new StageScroll(setup), new ScriptReader(records) { Water = water }, water, new PaletteBuffer());
    }

    private static (Dictionary<int, int[]> S, Dictionary<int, byte[]> Z) PictureRows()
    {
        var folder = ShipCapture.Stage4Folder()!;
        var s = new Dictionary<int, int[]>();
        var z = new Dictionary<int, byte[]>();
        for (int n = 23; n <= 31; n++)
            foreach (var line in File.ReadLines(Path.Combine(folder, $"stage-{n}.csv")))
            {
                if (line.StartsWith("s,")) { var f = line.Split(','); s[int.Parse(f[1])] = [int.Parse(f[2]), int.Parse(f[3]), int.Parse(f[4])]; }
                else if (line.StartsWith("z,") && line.Contains(",7E:F600,")) { var f = line.Split(','); z[int.Parse(f[1])] = Convert.FromHexString(f[4]); }
            }
        return (s, z);
    }

    private sealed record Shown(int Bg1, int Bg2, int Camera, int Bg2V, int Line, ushort[] Ripple, ushort Flat, ushort Phase, bool RippleOn, int Request);

    private static SortedDictionary<int, int> surface = new();
    private static SortedDictionary<int, int>? LastSurfaceFrames;

    private static (List<string> Failures, int Steps, int Frames, int Verticals, int Tables, List<int> Adopted) Replay(Action<Run, int>? mutate = null)
    {
        var capture = ShipCapture.Stage4()!;
        var steps = capture.Steps;
        int setup = steps.ToList().FindIndex(s => s.Word(0x080C) == 0 && s.Word(0x081E) == 0);
        var run = NewStage();
        var (sRows, zRows) = PictureRows();
        var failures = new List<string>();
        var adopted = new List<int>();
        int stepsCompared = 0, framesCompared = 0, verticals = 0, tables = 0;
        void Fail(string message) { if (failures.Count < 10) failures.Add(message); else failures.Add(""); }

        var shown = new SortedList<int, Shown>();
        LastSurfaceFrames = surface;
        for (int i = setup + 1; i < steps.Count; i++)
        {
            var step = steps[i];
            mutate?.Invoke(run, i - setup);
            run.Scroll.Step();
            if (run.Reader.StageRoutine != 0)
            {
                ushort y = steps[i - 1].Word(0x1008);
                run.Water.StageRoutine(run.Reader.StageRoutine, ref y, run.Scroll.Bg2.Position, run.Palette);
                surface[step.Frame] = run.Water.SurfaceFrame;
            }
            int requestBefore = run.Reader.PaletteRequest;
            run.Reader.Step(run.Scroll);
            if (run.Reader.StageRoutine == 1)   // the colour cycle (the script's palette list at 7,328, with the routine's gate going to 2, is the boss's)
                foreach (var (index, colour) in step.PaletteChanges)
                    if (index is >= Stage4Water.FirstColourA and < Stage4Water.FirstColourA + Stage4Water.ColourRun or >= Stage4Water.FirstColourB and < Stage4Water.FirstColourB + Stage4Water.ColourRun
                        && run.Palette.Changed.TryGetValue(index, out var mine) && mine != colour)
                        Fail($"step at frame {step.Frame} colour {index}: original {colour:X4}, port {mine:X4}");
            if (run.Reader.PaletteRequest == requestBefore && step.Word(0xD2) != run.Reader.PaletteRequest && step.Word(0xD2) != 0)
            {
                adopted.Add(step.Frame);
                run.Reader.PaletteRequest = step.Word(0xD2);
            }
            if (run.Reader.PaletteRequest == 0x0C)   // the boss writes $1E20 and $1E26 (enemy code, step 12r)
            {
                run.Scroll.Bg1.SetPosition(step.Word(0x1E20));
                run.Water.SetBg2V(step.Word(0x1E26));
            }
            stepsCompared++;
            var expect = (step.Word(0x080C), step.Word(0x1E20), step.Word(0x1E24), step.Word(0x1E22), step.Word(0x1E26),
                (step.Word(0x081E) & 0x8000) != 0, (step.Word(0x081E) & 0x4000) != 0, step.Word(0x0358));
            var got = (run.Scroll.Bg1.StagePosition, run.Scroll.Bg1.Position, run.Scroll.Bg2.Position, run.Water.Bg1V, run.Water.Bg2V,
                run.Scroll.Triggered, run.Scroll.Bg2Reached, (ushort)run.Reader.StageRoutine);
            if (expect != got) Fail($"step at frame {step.Frame}: original {expect}, port {got}");
            shown[step.Frame] = new(run.Scroll.Bg1.Position, run.Scroll.Bg2.Position, run.Water.Bg1V, run.Water.Bg2V, run.Water.WaterLine,
                [.. run.Water.Ripple], run.Water.FlatScroll, run.Water.RipplePhase, run.Water.RippleOn, run.Reader.PaletteRequest);
        }

        var frames = shown.Keys;
        int first = frames[0] + RegisterLag, last = frames[^1];
        int k = 0, kLive = 0;
        for (int g = first; g <= last; g++)
        {
            while (k + 1 < frames.Count && frames[k] <= g - RegisterLag - 1) k++;
            while (kLive + 1 < frames.Count && frames[kLive] <= g - 2) kLive++;
            var p = shown[frames[k]];
            var live = shown[frames[kLive]];
            if (capture.Frames.TryGetValue(g, out var f))
            {
                framesCompared++;
                // BG2: with the ripple's channel on, the logged register is whatever HDMA wrote last when the row was logged, and the table may
                // be rewritten during the frame: within a pixel or two of the ripple's values (the tables are compared exactly below)
                bool ripple = live.RippleOn && live.Line < Stage4Water.ScreenLines;
                int want = ripple ? live.Ripple[(Stage4Water.ScreenLines - 4 - live.Line + 3200) % Stage4Water.RippleLines] : p.Bg2;
                int bg2Difference = ((f.Bg2HScroll - want + 512) & 0x3FF) - 512;
                bool deathWave = g >= DeathWaveFrom;   // HDMA channel 6 writes BG1's horizontal scroll per line (the boss's death, step 12r)
                if (!deathWave && f.Bg1HScroll != (p.Bg1 & 0x3FF) || f.Bg3HScroll != 0 || Math.Abs(bg2Difference) > (live.RippleOn || p.RippleOn ? 2 : 0))
                    Fail($"frame {g} registers: original {f.Bg1HScroll} {f.Bg2HScroll} {f.Bg3HScroll}, port {p.Bg1 & 0x3FF} {want & 0x3FF} 0");
            }
            int kIrq = kLive; while (kIrq > 0 && frames[kIrq] > g - 1) kIrq--;
            var irq = shown[frames[kIrq]];
            if (sRows.TryGetValue(g, out var sv))
            {
                verticals++;
                bool boss = p.Request == 0x0C;   // $00:95D1: BG1's vertical scroll is $0602 (enemy code, step 12r)
                if ((!boss && sv[0] != ((p.Camera - 1) & 0x3FF)) || sv[1] != (p.Bg2V & 0x3FF) || !new[] { kIrq - 1, kIrq, kIrq + 1 }.Any(c => c >= 0 && c < frames.Count && sv[2] == (shown[frames[c]].Camera & 0x3FF))   // BG3: the IRQ at line 24 reads $1E22 as it is: that of the step before, or of this step when its routine has already run
                    )
                    Fail($"frame {g} vertical: original {string.Join(' ', sv)}, port {(p.Camera - 1) & 0x3FF} {p.Bg2V} {irq.Camera}");
            }
            if (zRows.TryGetValue(g, out var z) && live.RippleOn && p.RippleOn)
            {
                tables++;
                if (!TableMatches(z, live, out string why)) Fail($"frame {g} table: {why}");
            }
        }
        return (failures, stepsCompared, framesCompared, verticals, tables, adopted);
    }

    // the HDMA table $7E:F600 as $00:AE7C writes it, and the values $7E:F700-$F741, $F7FE
    private static bool TableMatches(byte[] z, Shown p, out string why)
    {
        why = "";
        int Word(int at) => z[at] | z[at + 1] << 8;
        if (Word(0x1FE) != p.Phase) { why = $"phase {Word(0x1FE):X4}, port {p.Phase:X4}"; return false; }
        if (Word(0x100) != p.Flat) { why = $"flat {Word(0x100):X4}, port {p.Flat:X4}"; return false; }
        for (int i = 0; i < Stage4Water.RippleLines; i++)
            if (Word(0x102 + 2 * i) != p.Ripple[i]) { why = $"ripple {i}: {Word(0x102 + 2 * i):X4}, port {p.Ripple[i]:X4}"; return false; }
        int line = p.Line, at = 0;
        if (line < Stage4Water.ScreenLines)
        {
            if (line >= 0x80) { if (z[0] != 0x7F || Word(1) != 0xF700) { why = "first entry"; return false; } at = 3; line -= 0x7F; }
            if (z[at] != line || Word(at + 1) != 0xF700) { why = $"lines to the water: {z[at]} {Word(at + 1):X4}, port {line}"; return false; }
            at += 3;
            for (int left = (byte)(Stage4Water.ScreenLines - line); ; left -= 0x20, at += 3)   // $00:AEB9: from the reduced count
            {
                if (z[at] != 0xA0 || Word(at + 1) != 0xF702) { why = $"block at {at}: {z[at]:X2} {Word(at + 1):X4}"; return false; }
                if (left < 0x20) { at += 3; break; }
            }
        }
        if (z[at] != 0) { why = $"end at {at}: {z[at]:X2}"; return false; }
        return true;
    }

    [SkippableFact]
    public void Stage4ScrollFollowsTheCapture()
    {
        Skip.If(ShipCapture.Stage4() == null, "no captures/stage4-*/stage-23.csv");
        var (failures, steps, frames, verticals, tables, adopted) = Replay();
        Assert.True(failures.Count == 0, $"{failures.Count} mismatches ({steps} steps, {frames} frames, {verticals} vertical rows, " +
            $"{tables} tables compared; adopted requests at {string.Join(", ", adopted)}):\n" + string.Join("\n", failures.Where(f => f != "")));
        Assert.Equal([61272, 75598], adopted);   // the setup's $D2 = 6, the boss's $0C (enemy code, 12r)
        Assert.True(steps > 15000, $"only {steps} steps");
        Assert.True(frames > 20000 && verticals > 19000 && tables > 200, $"only {frames} frames, {verticals} vertical rows, {tables} tables");
    }

    /// <summary>The surface's animation frame (<see cref="Stage4Water.SurfaceFrame"/>) against BG3's rows 40-41 in the video-memory dumps of play: the
    /// frame of the step in progress or one of the two before it (a new frame every 4 steps; the rows are copied in vertical blank).</summary>
    [SkippableFact]
    public void TheSurfaceFramesFollowTheDumps()
    {
        Skip.If(ShipCapture.Stage4() == null, "no captures/stage4-*/stage-23.csv");
        surface = new SortedDictionary<int, int>();
        var (failures, _, _, _, _, _) = Replay();
        var pack = Pack.Load(ShipCapture.BasePackRoot());
        var bg3 = pack.Bg3("stage4", pack.Stage("stage4"))!;
        var animation = bg3.Animation!;
        var folder = ShipCapture.Stage4Folder()!;
        int checkedDumps = 0;
        foreach (var path in Directory.GetFiles(folder, "vram-*.bin"))
        {
            int frame = int.Parse(Path.GetFileNameWithoutExtension(path)[5..]);
            if (frame < 61800 || frame > 75500) continue;
            var vram = File.ReadAllBytes(path);
            var words = Enumerable.Range(0, 64).Select(i => vram[2 * (0x5800 + 40 * 32 + i)] | vram[2 * (0x5800 + 40 * 32 + i) + 1] << 8).ToList();
            int shown = animation.Frames.FindIndex(f => f.SequenceEqual(words));
            Assert.True(shown >= 0, $"{frame}: rows 40-41 are no animation frame");
            var near = LastSurfaceFrames!.Where(k => k.Key >= frame - 4 && k.Key <= frame).Select(k => k.Value).ToList();
            Assert.Contains(shown, near);
            checkedDumps++;
        }
        Assert.True(checkedDumps > 20, $"only {checkedDumps} dumps");
        _ = failures;
    }

    [SkippableTheory]
    [InlineData("speeds")]
    [InlineData("camera")]
    [InlineData("ripple")]
    public void AChangedPortFailsTheReplay(string mutation)
    {
        Skip.If(ShipCapture.Stage4() == null, "no captures/stage4-*/stage-23.csv");
        var (failures, _, _, _, _, _) = Replay((run, step) =>
        {
            if (mutation == "speeds" && step == 2000) run.Scroll.SetSpeeds(0x11);
            if (mutation == "camera" && step == 3000) { ushort y = 0x8000; run.Water.StageRoutine(1, ref y, run.Scroll.Bg2.Position); }
            if (mutation == "ripple" && step == 3000) run.Water.TurnRippleOn(run.Scroll.Bg2.Position);
        });
        Assert.NotEmpty(failures);
    }
}
