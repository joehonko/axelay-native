using Axelay.Assets.Pack;
using Axelay.Core.Stage;

namespace Axelay.Core.Tests.Replay;

/// <summary>
/// Stage 2's side-view scroll replayed against captures/stage2-* (M5 step 3, docs/stage2-findings.md section 9): StageScroll,
/// ScriptReader and SideViewPicture, fed from the base pack and started at the stage setup step (the stars' speeds from the
/// generator's state before it), step once per logged step and must reproduce the positions, the trigger, the per-stage routine's
/// gate, BG2's vertical scroll and the stars on every step; the layers' scroll registers ("f" rows), the vertical scrolls ("s" rows)
/// and the star table ("z" rows) on every frame they were logged. Skips without the capture.
/// </summary>
public class Stage2ScrollReplayTests
{
    /// <summary>The f/s rows show the registers of the step that started two frames earlier (the fly-in, one step per frame at
    /// 16 px, shows it plainly; a step starts the frame after the previous one was logged, and in slowdown, a step over two frames,
    /// the scroll is already moved in its first frame). HDMA tables (the stars) are read live: the step that started a frame earlier.</summary>
    private const int RegisterLag = 2;

    private static readonly Rng _unused = new();

    private sealed record Run(StageScroll Scroll, ScriptReader Reader, SideViewPicture Picture);

    private static Run NewStage(ushort rngState)
    {
        var pack = Pack.Load(ShipCapture.BasePackRoot());
        var stage = pack.Stage("stage2");
        var data = pack.SideScroll("stage2", stage)!;
        var setup = new ScrollSetup(data.Layers[0].StartSpeed, data.Layers[0].SpeedAfterTrigger, data.Layers[1].SpeedAfterTrigger,
            data.TriggerDistance, data.Ramps.Select(r => new SpeedRamp(r.Target, r.Step)).ToList(), data.Brightness, data.FadeStepsPerLevel,
            SideView: true);
        var records = pack.ReadJson<ScriptFile>($"stages/stage2/{stage.Script}").Records
            .Select(r => new ScriptRecord(r.Position, r.LevelFlags, r.Kind == "command", r.Type, r.Argument)).ToList();
        var picture = new SideViewPicture();
        picture.SetUp(new Rng(rngState));
        return new Run(new StageScroll(setup), new ScriptReader(records) { Picture = picture }, picture);
    }

    /// <summary>The capture folder's "s" (vertical scrolls) and "z" (HDMA table $7E:F600, 512 bytes) rows by frame.</summary>
    private static (Dictionary<int, int[]> S, Dictionary<int, byte[]> Z) PictureRows()
    {
        var folder = Directory.GetDirectories(Path.Combine(ShipCapture.RepoRoot(), "captures"), "stage2-*")
            .Where(d => File.Exists(Path.Combine(d, "stage-6.csv"))).OrderByDescending(Path.GetFileName).First();
        var s = new Dictionary<int, int[]>();
        var z = new Dictionary<int, byte[]>();
        for (int n = 6; File.Exists(Path.Combine(folder, $"stage-{n}.csv")); n++)
            foreach (var line in File.ReadLines(Path.Combine(folder, $"stage-{n}.csv")))
            {
                if (line.StartsWith("s,")) { var f = line.Split(','); s[int.Parse(f[1])] = [int.Parse(f[2]), int.Parse(f[3]), int.Parse(f[4])]; }
                else if (line.StartsWith("z,") && line.Contains(",7E:F600,")) { var f = line.Split(','); z[int.Parse(f[1])] = Convert.FromHexString(f[4]); }
            }
        return (s, z);
    }

    /// <summary>Runs the stage from its setup step; <paramref name="mutate"/> changes the port before each step (mutation checks).
    /// Returns the mismatches (at most 10 listed) and what was compared.</summary>
    private static (List<string> Failures, int Steps, int Frames, int Verticals, int Tables, List<int> Adopted) Replay(Action<Run, int>? mutate = null)
    {
        var capture = ShipCapture.Stage2()!;
        var steps = capture.Steps;
        // the setup step ($00:DDD7 with $00:B02A): positions back to 0 and the trigger flag cleared, after stage 1's leftovers
        int setup = steps.ToList().FindIndex(s => s.Word(0x080C) == 0 && s.Word(0x081E) == 0);
        var run = NewStage(steps[setup - 1].Word(0x56));
        var (sRows, zRows) = PictureRows();
        var failures = new List<string>();
        var adopted = new List<int>();
        int stepsCompared = 0, framesCompared = 0, verticals = 0, tables = 0;
        void Fail(string message) { if (failures.Count < 10) failures.Add(message); else failures.Add(""); }

        // per frame: the port's state after the latest step logged at or before it
        var shown = new SortedList<int, (int Bg1, int Bg2, int Bg2V, bool Stars, int Request, ushort[] StarX, ushort[] Fractions)>();
        for (int i = setup + 1; i < steps.Count; i++)
        {
            var step = steps[i];
            mutate?.Invoke(run, i - setup);
            run.Scroll.Step();
            if (run.Reader.StageRoutine != 0) run.Picture.StageRoutine(run.Reader.StageRoutine, _unused);   // $00:C9EC (Mode Play: after the fly-in; its random draw is not followed here)
            int requestBefore = run.Reader.PaletteRequest;
            run.Reader.Step(run.Scroll);
            // requests set by enemy code ($0B, and back): taken from the capture when the script did not change it this step
            if (run.Reader.PaletteRequest == requestBefore && step.Word(0xD2) != run.Reader.PaletteRequest
                && (step.Word(0xD2) is SideViewPicture.PlanetRequest or 0x03 || requestBefore == SideViewPicture.PlanetRequest))
            {
                adopted.Add(step.Frame);
                run.Reader.PaletteRequest = step.Word(0xD2);
            }
            stepsCompared++;
            var expect = (step.Word(0x080C), step.Word(0x1E20), step.Word(0x1E24), step.Word(0x1E26), step.Word(0x1E22),
                (step.Word(0x081E) & 0x8000) != 0, step.Word(0x0358), step.Word(0xD2));
            var got = (run.Scroll.Bg1.StagePosition, run.Scroll.Bg1.Position, run.Scroll.Bg2.Position, run.Picture.Bg2VScroll, (ushort)0,
                run.Scroll.Triggered, (ushort)run.Reader.StageRoutine, (ushort)run.Reader.PaletteRequest);
            if (expect != got) Fail($"step at frame {step.Frame}: original {expect}, port {got}");
            shown[step.Frame] = (run.Scroll.Bg1.Position, run.Scroll.Bg2.Position, run.Picture.Bg2VScroll, run.Picture.StarsShown,
                run.Reader.PaletteRequest, [.. run.Picture.StarX], Fractions(run.Picture));
        }

        var frames = shown.Keys;
        int first = frames[0] + RegisterLag, last = frames[^1];
        int k = 0, kLive = 0;
        for (int g = first; g <= last; g++)
        {
            while (k + 1 < frames.Count && frames[k] <= g - RegisterLag - 1) k++;
            while (kLive + 1 < frames.Count && frames[kLive] <= g - 2) kLive++;
            var p = shown[frames[k]];
            // HDMA reads its tables from work RAM while the frame is drawn (the stars); its channels are enabled with the registers
            var live = shown[frames[kLive]];
            if (capture.Frames.TryGetValue(g, out var f))
            {
                framesCompared++;
                // BG3: the star scroll HDMA wrote last while the stars' channel runs (line 224, star line (224 - 24) mod 19 = 10), else 0 ($1E28)
                // (the frame the channel is switched shows the last value written or the next: not compared, one frame of stars)
                bool switching = p.Stars != live.Stars || p.Stars != shown[frames[Math.Max(k - 1, 0)]].Stars;
                int bg3 = p.Stars ? live.StarX[(224 - SideViewPicture.StarsFirstLine) % SideViewPicture.StarLines] & 0x3FF : 0;
                // under request $0B the IRQ at line 184 ($00:90CE) writes BG1's scroll from $1E20 as it is then: the live value
                int bg1 = p.Request == SideViewPicture.PlanetRequest ? live.Bg1 : p.Bg1;
                var e = (f.Bg1HScroll, f.Bg2HScroll, switching ? 0 : f.Bg3HScroll);
                var o = (bg1 & 0x3FF, p.Bg2 & 0x3FF, switching ? 0 : bg3);
                if (e != o) Fail($"frame {g} registers: original {e}, port {o}");
            }
            if (sRows.TryGetValue(g, out var sv))
            {
                verticals++;
                // BG1: $1E22 - 1 outside the mode-2 band; in the band $0604 (enemy code, not ported)
                bool band = p.Request == SideViewPicture.Mode2Request;
                if (sv[1] != (p.Bg2V & 0x3FF) || !band && sv[0] != 0x3FF || sv[2] != 0)
                    Fail($"frame {g} vertical: original {string.Join(' ', sv)}, port {(band ? "band" : "1023")} {p.Bg2V & 0x3FF} 0");
            }
            if (zRows.TryGetValue(g, out var z))
            {
                tables++;
                var q = live;
                for (int line = 0; line < SideViewPicture.StarLines; line++)
                {
                    int x = z[0x102 + 2 * line] | z[0x103 + 2 * line] << 8, fr = z[0x142 + 2 * line] | z[0x143 + 2 * line] << 8;
                    int sp = z[0x182 + 2 * line] | z[0x183 + 2 * line] << 8;
                    if (x != q.StarX[line] || fr != q.Fractions[line] || sp != run.Picture.StarSpeeds[line])
                    { Fail($"frame {g} star line {line}: original x {x} fraction {fr:X4} speed {sp:X4}, port x {q.StarX[line]} fraction {q.Fractions[line]:X4} speed {run.Picture.StarSpeeds[line]:X4}"); break; }
                }
            }
        }
        return (failures, stepsCompared, framesCompared, verticals, tables, adopted);
    }

    private static ushort[] Fractions(SideViewPicture picture) => [.. picture.StarFractions];

    [SkippableFact]
    public void Stage2ScrollFollowsTheCapture()
    {
        Skip.If(ShipCapture.Stage2() == null, "no captures/stage2-*/stage-6.csv");
        var (failures, steps, frames, verticals, tables, adopted) = Replay();
        Assert.True(failures.Count == 0, $"{failures.Count} mismatches ({steps} steps, {frames} frames, {verticals} vertical rows, " +
            $"{tables} star tables compared; adopted requests at {string.Join(", ", adopted)}):\n" + string.Join("\n", failures.Where(f => f != "")));
        Assert.True(steps > 23500, $"only {steps} steps");
        Assert.True(frames > 24000 && verticals > 14000 && tables > 60, $"only {frames} frames, {verticals} vertical rows, {tables} tables");
        Assert.Equal([24727, 26542, 31786], adopted);   // $0B and back (enemy code), $03 (the boss: step 8)
    }

    /// <summary>Mutation check: each small change to the port's state must show as mismatches (the replay compares what it claims).</summary>
    [SkippableTheory]
    [InlineData("speeds")]
    [InlineData("star")]
    [InlineData("request")]
    public void AChangedPortFailsTheReplay(string mutation)
    {
        Skip.If(ShipCapture.Stage2() == null, "no captures/stage2-*/stage-6.csv");
        var (failures, _, _, _, _, _) = Replay((run, step) =>
        {
            if (mutation == "speeds" && step == 2000) run.Scroll.SetSpeeds(0x11);                                   // one step at 1 px
            if (mutation == "star" && step == 1000) run.Picture.StageRoutine(1, _unused);                                  // the stars one step ahead
            if (mutation == "request" && run.Reader.PaletteRequest == SideViewPicture.Mode2Request) run.Reader.PaletteRequest = 0;
        });
        Assert.NotEmpty(failures);
    }
}
