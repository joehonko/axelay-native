using Axelay.Assets.Pack;
using Axelay.Core.Stage;

namespace Axelay.Core.Tests.Replay;

/// <summary>
/// Stage 5's top-view scroll replayed against captures/stage4-*/stage-32.csv and captures/stage5-*/ (M5 step 12x,
/// docs/stage5-findings.md section 9): StageScroll and ScriptReader from the base pack's stages/stage5/scroll.json, one port step per
/// logged step from the setup step to the stage clear. Per step the positions ($080C, $1E22, $1E26) and the trigger flag must match; the
/// per-line vertical table ("z" rows, $7E:F000) and the haze table ($7E:F400) are compared on the frames they were logged.
/// Skips without the captures.
/// </summary>
public class Stage5ScrollReplayTests
{
    private sealed record Run(StageScroll Scroll, ScriptReader Reader, ScrollFile Data, Stage5Lava Lava, PaletteBuffer Palette);

    private static Run NewStage()
    {
        var pack = Pack.Load(ShipCapture.BasePackRoot());
        var stage = pack.Stage("stage5");
        var data = pack.Scroll("stage5", stage)!;
        var setup = new ScrollSetup(data.Layers[0].StartSpeed, data.Layers[0].SpeedAfterTrigger, data.Layers[1].SpeedAfterTrigger,
            data.TriggerDistance, data.Ramps.Select(r => new SpeedRamp(r.Target, r.Step)).ToList(), data.Brightness, data.FadeStepsPerLevel);
        var records = pack.ReadJson<ScriptFile>($"stages/stage5/{stage.Script}").Records
            .Select(r => new ScriptRecord(r.Position, r.LevelFlags, r.Kind == "command", r.Type, r.Argument)).ToList();
        var lava = new Stage5Lava(pack.Tables()!.SineE129, data.Lava!.Pulse, data.Lava.Forward, data.Lava.Reverse, data.Lava.FlatLines, data.Lava.StartPhase, data.Lava.StartPulseClock, data.Lava.StartLavaClock);
        return new Run(new StageScroll(setup), new ScriptReader(records), data, lava, new PaletteBuffer());
    }

    /// <summary>The capture's "z" rows (frame, channel, address, bytes) from segment 32 of the stage 4 folder and the stage 5 folder.</summary>
    private static List<(int Frame, string Address, byte[] Bytes)> TableRows()
    {
        var files = new List<string> { Path.Combine(ShipCapture.Stage4Folder()!, "stage-32.csv") };
        var folder = ShipCapture.Stage5Folder()!;
        for (int n = 33; File.Exists(Path.Combine(folder, $"stage-{n}.csv")); n++) files.Add(Path.Combine(folder, $"stage-{n}.csv"));
        var rows = new List<(int, string, byte[])>();
        foreach (var file in files)
            foreach (var line in File.ReadLines(file))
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

    private static readonly int[] LavaColourEntries = [.. Enumerable.Range(Stage5Lava.FirstLavaColour, Stage5Lava.LavaColours), .. Enumerable.Range(Stage5Lava.FirstLightColour, Stage5Lava.LightColours)];

    private static int _colourChecks, _waveLines;
    private static int _slowdowns, _fromNext;

    private static (List<string> Failures, int Steps, int Tables, int Hazes) Replay(Action<Run, int>? mutate = null)
    {
        var capture = ShipCapture.Stage5()!;
        var steps = capture.Steps;
        int setup = steps.ToList().FindIndex(s => s.Word(0x080C) == 0 && s.Word(0x081E) == 0);
        var run = NewStage();
        var failures = new List<string>();
        void Fail(string message) { if (failures.Count < 10) failures.Add(message); else failures.Add(""); }
        int compared = 0, tables = 0, hazes = 0, slowdowns = 0, fromNext = 0;
        int endFrame = int.MaxValue;
        var waves = new Dictionary<int, ushort[]>();
        var original = new Dictionary<int, ushort>();
        int colourChecks = 0, colourMismatches = 0;
        var shown = new SortedList<int, (ushort Bg1, ushort Bg2, bool Built)>();
        for (int i = setup + 1; i < steps.Count; i++)
        {
            var step = steps[i];
            if (step.Word(0x0600) == 0x5B) { endFrame = step.Frame; break; }   // the boss (not ported) slows the scroll and moves $1E22 itself: step 12ab
            mutate?.Invoke(run, i - setup);
            run.Scroll.Step();
            int gate = run.Reader.StageRoutine;   // $0358 as the stage routine finds it (the script reads after it)
            if (run.Scroll.LastStepWasPlay) run.Lava.StageRoutine(gate, run.Scroll.Bg1.Position, run.Scroll.Bg2.Position, 0, run.Palette);
            run.Reader.Step(run.Scroll);
            waves[step.Frame] = [.. run.Lava.Wave];
            foreach (var (index, colour) in step.PaletteChanges) original[index] = colour;
            if (gate is 0 or 1 or 2 && step.PaletteChanges.Count < 8)   // the script's palette lists (a step with many changes) and the boss's lights (gate 3) are not this routine's
            foreach (int index in LavaColourEntries)
                if (original.TryGetValue(index, out var theirs) && run.Palette.Changed.TryGetValue(index, out var mine) && mine != theirs) { colourMismatches++; Fail($"step at frame {step.Frame} colour {index}: original {theirs:X4}, port {mine:X4}"); }
            if (gate is 0 or 1 or 2 && step.PaletteChanges.Count < 8)
                foreach (int index in LavaColourEntries) if (run.Palette.Changed.ContainsKey(index) && original.ContainsKey(index)) colourChecks++;
            compared++;
            var expect = (step.Word(0x080C), step.Word(0x1E22), step.Word(0x1E26), (step.Word(0x081E) & 0x8000) != 0);
            var got = (run.Scroll.Bg1.StagePosition, run.Scroll.Bg1.Position, run.Scroll.Bg2.Position, run.Scroll.Triggered);
            if (expect != got) Fail($"step at frame {step.Frame}: original {expect}, port {got}");
            shown[step.Frame] = (run.Scroll.Bg1.TablePosition, run.Scroll.Bg2.TablePosition, run.Scroll.TablesBuilt);
        }

        // BG2's horizontal scroll per line ($210F) on frames 86,001-86,004 (captures/regs5, a rerun that logged every register write):
        // the table shown in a frame is the one the step logged one frame earlier built; every line from the wave's start must match
        int waveLines = 0;
        var regsFile = Path.Combine(ShipCapture.RepoRoot(), "captures", "regs5", "stage-33.csv");
        if (File.Exists(regsFile))
        {
            var perLine = new Dictionary<(int Frame, int Line), List<int>>();
            foreach (var text in File.ReadLines(regsFile))
            {
                var f = text.Split(',');
                if (f[0] != "r" || f[2] != "210F") continue;
                var key = (int.Parse(f[1]), int.Parse(f[4]));
                if (!perLine.TryGetValue(key, out var bytes)) perLine[key] = bytes = [];
                bytes.Add(Convert.ToInt32(f[3], 16));
            }
            foreach (var ((frame, line), bytes) in perLine)
            {
                if (line < run.Lava.FlatLines || bytes.Count < 2 || !waves.TryGetValue(frame - 1, out var wave)) continue;
                waveLines++;
                int original5 = bytes[0] | bytes[1] << 8, mine = wave[(line - run.Lava.FlatLines) % Stage5Lava.WaveLines];
                if ((original5 & 0x3FF) != (mine & 0x3FF)) Fail($"frame {frame} line {line}: BG2 scroll original {original5 & 0x3FF}, port {mine & 0x3FF}");
            }
        }
        _waveLines = waveLines;

        // the HDMA tables on the frames they were logged: the port's table position after the latest step that started before
        const int Lag = 1;
        var frames = shown.Keys;
        foreach (var (frame, address, bytes) in TableRows())
        {
            if (frame < frames[0] || frame > frames[^1] || frame >= endFrame - 5) continue;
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
            else if (address == "7E:F000")
            {
                tables++;
                bool Matches(ushort position, int layer)
                {
                    int first = run.Data.SkyLines;
                    for (int line = first; line < 224; line++)
                    {
                        int o = line < 128 ? 4 + 2 * (line - 32) : 0xC5 + 2 * (line - 128);
                        if ((bytes[o] | bytes[o + 1] << 8) != StageScroll.VerticalScroll(run.Data.Layers[layer].Curve, run.Data.SkyLines, run.Data.SkyScroll, position, line)) return false;
                    }
                    return true;
                }
                ushort Position(int index) => shown[frames[index]].Bg1;
                if (Matches(Position(k), 0)) continue;
                if (k > 0 && Matches(Position(k - 1), 0)) { slowdowns++; continue; }
                if (k + 1 < frames.Count && Matches(Position(k + 1), 0)) { fromNext++; continue; }
                Fail($"frame {frame} {address}: original table matches neither position {Position(k)} nor the one before");
            }
        }
        _colourChecks = colourChecks;
        _slowdowns = slowdowns;
        _fromNext = fromNext;
        return (failures, compared, tables, hazes);
    }

    [SkippableFact]
    public void Stage5ScrollFollowsTheCapture()
    {
        Skip.If(ShipCapture.Stage5() == null, "no captures/stage5-*/stage-33.csv");
        var (failures, steps, tables, hazes) = Replay();
        Assert.True(failures.Count == 0, $"{failures.Count} mismatches ({steps} steps, {tables} scroll tables, {hazes} haze tables compared):\n" +
            string.Join("\n", failures.Where(f => f != "")));
        Assert.True(steps > 9000 && _colourChecks > 8000, $"only {steps} steps");
        Assert.True(_waveLines > 600 || !File.Exists(Path.Combine(ShipCapture.RepoRoot(), "captures", "regs5", "stage-33.csv")), $"only {_waveLines} wave lines");
    }

    /// <summary>Mutation check: each small change to the port's state must show as mismatches (the replay compares what it claims).</summary>
    [SkippableTheory]
    [InlineData("speeds")]
    [InlineData("bg2")]
    [InlineData("lava")]
    public void AChangedPortFailsTheReplay(string mutation)
    {
        Skip.If(ShipCapture.Stage5() == null, "no captures/stage5-*/stage-33.csv");
        var (failures, _, _, _) = Replay((run, step) =>
        {
            if (mutation == "speeds" && step == 2000) run.Scroll.StartRamp(run.Scroll.Bg1, 0);
            if (mutation == "bg2" && step == 1500) run.Scroll.StartRamp(run.Scroll.Bg2, 0);
            if (mutation == "lava" && step == 500) run.Lava.StageRoutine(1, 0, 0, 0);   // one extra turn of the wave and the rings
        });
        Assert.NotEmpty(failures);
    }
}
