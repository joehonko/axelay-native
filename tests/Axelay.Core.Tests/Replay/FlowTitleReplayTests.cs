using Axelay.Assets.Pack;
using Axelay.Core.Flow;
using Axelay.Core.Objects;
using Axelay.Core.Player;
using Axelay.Core.Stage;

namespace Axelay.Core.Tests.Replay;

/// <summary>
/// M6 step 5: the Konami logo, the title (fly-in, menu, the idle count), the set-up screen and the demo against the flow captures of
/// captures/flow-20261117 (log-flow.lua's s rows with the step-5 fields). Skip without them.
/// </summary>
public partial class FlowReplayTests
{
    private static Pack BasePack() => Pack.Load(ShipCapture.BasePackRoot());

    /// <summary>The title's tables from the base pack.</summary>
    public static TitleTables TitleTables()
    {
        var pack = BasePack();
        var palette = pack.ReadJson<PaletteFile>("palettes/screen-title.json");
        var flyIn = pack.TitleFlyIn()!;
        return new([.. palette.Raw.Select(c => (ushort)c)], [.. flyIn.Sparkles.Select(b => (byte)b)],
            [.. flyIn.Gold.Select(x => new SpritePiece((sbyte)x[0], (sbyte)x[1], (ushort)x[2]))]);
    }

    /// <summary>The six demos from the base pack.</summary>
    public static IReadOnlyList<DemoRecording> DemoTables() =>
        [.. BasePack().Demos()!.Demos.Select(d => new DemoRecording(d.Stage, d.RapidFire, d.Difficulty, (ushort)d.Random, (ushort)d.Clock,
            [.. d.Slots.Select(s => (ushort)s)], [.. d.Input.Select(p => ((Pad)p[0], p[1]))]))];

    /// <summary>The flow at a row with the step-5 tables and the settings the row holds ($1E50-$1E5E).</summary>
    private static GameFlow FlowWithScreens(FlowRow first, Pad lastPad, GameProgress progress)
    {
        var flow = new GameFlow(MakeRun, WeaponTables(), ContinueTables(), sound: SoundCapture.Tables(), at: new FlowState((FlowMode)first.Mode, first.Sub, first.Step,
            first.Clock, first.Random, first.Timer ?? 0, first.Slot ?? 0, first.Fade ?? 0), progress: progress, lastPad: lastPad,
            title: TitleTables(), demos: DemoTables(), logoPalette: LogoPalette(), logoLoads: LogoLoads());
        for (int i = 0; i < 8; i++) flow.Options.Values[i] = first.More![17 + i];
        flow.DemoIndex = first.More![16];
        return flow;
    }

    // the title's, set-up's and logo's own fields
    private static void CheckScreens(FlowRow r, GameFlow flow, Action<string, int?, int> check)
    {
        var m = r.More!;
        for (int i = 0; i < 8; i++) check($"$1E5{2 * i:X}", m[17 + i], flow.Options.Values[i]);
        if (r.Mode == (int)FlowMode.Title && r.Sub == 1 && flow.Mode == FlowMode.Title)
        {
            var t = flow.Title!;
            check("$0E04", m[0], t.FlyIn);
            check("$1E26", m[7], t.Bg2Scroll);
        }
        if (r.Mode == (int)FlowMode.Logo && r.Sub == 1 && flow.Mode == FlowMode.Logo)
        {
            var l = flow.Logo;
            check("$0E60", m[8], l.State);
            check("$1E20", m[4], l.Scroll.Bg1H);
            check("$1E22", m[5], l.Scroll.Bg1V);
            check("$1E24", m[6], l.Scroll.Bg2H);
        }
        if (r.Mode is (int)FlowMode.Logo or (int)FlowMode.Title or (int)FlowMode.Options or (int)FlowMode.DemoEnd) check("$1E00", m[3], flow.Brightness);
    }

    /// <summary>setup2: the title's menu (Select moves the cursor), the set-up screen (A, Y, L, X on the button lines, Left and Right on
    /// the values, wrapping, Up, B on EXIT leaves), the title again from its set-up through the fly-in (Start skips it), Start: a new game
    /// with the changed settings into the weapon select (X is no longer a confirm).</summary>
    [SkippableFact]
    public void SetupScreenChangesTheSettingsAndTheTitleStartsAGame()
    {
        var rows = FlowRun("setup2");
        Skip.If(rows == null || rows[0].More == null, "no captures/flow-*/setup2/flow.csv with the step-5 s rows (log-flow.lua, M6 step 5)");
        int at = rows!.FindIndex(r => r.Mode == (int)FlowMode.Options);
        Assert.True(at > 0, "no set-up screen in the run");
        var first = rows[at];
        var flow = FlowWithScreens(first, rows[at - 1].NextPad, new GameProgress(first.Continues!.Value, first.Stage!.Value));
        var (failures, steps, seen) = Replay(flow, rows.Skip(at).ToList(), more: CheckScreens, soundRun: "setup2");
        Assert.True(failures.Count == 0, $"{failures.Count} differences in {steps} steps:\n{string.Join("\n", failures)}");
        Assert.Contains((1, 1), seen);
        Assert.Contains((4, 4), seen);
        Assert.Equal(Pad.A, flow.Options.Map.Fire);
    }

    /// <summary>setup: the set-up screen (TRIGGER SPEED up twice, LEVEL to HARD), Start back to the title.</summary>
    [SkippableFact]
    public void SetupScreenStartGoesBackToTheTitle()
    {
        var rows = FlowRun("setup");
        Skip.If(rows == null || rows[0].More == null, "no captures/flow-*/setup/flow.csv with the step-5 s rows (log-flow.lua, M6 step 5)");
        int at = rows!.FindIndex(r => r.Mode == (int)FlowMode.Options);
        Assert.True(at > 0, "no set-up screen in the run");
        var first = rows[at];
        var flow = FlowWithScreens(first, rows[at - 1].NextPad, new GameProgress(first.Continues!.Value, first.Stage!.Value));
        var (failures, steps, seen) = Replay(flow, rows.Skip(at).ToList(), more: CheckScreens, soundRun: "setup");
        Assert.True(failures.Count == 0, $"{failures.Count} differences in {steps} steps:\n{string.Join("\n", failures)}");
        Assert.Contains((1, 1), seen);
        Assert.Equal(2, flow.Options.Level);
    }

    /// <summary>(M7 mutation check, SoundQueueTests) the setup replay with the SOUND line's other value: the failures (null without the
    /// captures).</summary>
    internal static List<string>? SetupWithSoundFlipped()
    {
        var rows = FlowRun("setup");
        if (rows == null || rows[0].More == null || SoundCapture.ForFlow("setup") == null) return null;
        int at = rows.FindIndex(r => r.Mode == (int)FlowMode.Options);
        var first = rows[at];
        var flow = FlowWithScreens(first, rows[at - 1].NextPad, new GameProgress(first.Continues!.Value, first.Stage!.Value));
        flow.Options.Values[6] ^= 1;
        return Replay(flow, rows.Skip(at).ToList(), soundRun: "setup").Failures;
    }

    private static IReadOnlyList<ushort> LogoPalette() => FlowDataPalette();
    private static IReadOnlyList<ushort> FlowDataPalette() => [.. BasePack().ReadJson<PaletteFile>("palettes/screen-logo.json").Raw.Select(c => (ushort)c)];
    private static IReadOnlyList<LogoLoad> LogoLoads() =>
        [.. BasePack().Logo()!.RowLoads.Select(r => new LogoLoad(r.Number, r.FirstColour, [.. r.Colours.Select(c => (ushort)c)]))];

    /// <summary>poweron: the logo's 256 colours after each step equal the palette memory dumped at frames 150-620 (the rotations of rows 0-3,
    /// the later colour loads, the rise to white).</summary>
    [SkippableFact]
    public void PowerOnLogoPaletteEqualsTheDumps()
    {
        var rows = FlowRun("poweron");
        Skip.If(rows == null || rows[0].More == null, "no captures/flow-*/poweron/flow.csv with the step-5 s rows (log-flow.lua, M6 step 5)");
        var folder = Directory.GetDirectories(Path.Combine(ShipCapture.RepoRoot(), "captures"), "flow-*").OrderByDescending(Path.GetFileName)
            .Select(f => Path.Combine(f, "poweron")).FirstOrDefault(f => File.Exists(Path.Combine(f, "dump-150-cgram.bin")));
        Skip.If(folder == null, "no poweron dumps (AXELAY_DUMP_AT in log-flow.lua)");
        var first = rows![0];
        var flow = FlowWithScreens(first, Pad.None, new GameProgress(first.Continues!.Value, first.Stage!.Value));
        var report = new List<string>();
        var dumps = new[] { 150, 250, 330, 420, 500, 560, 620 }.ToDictionary(f => f, f => File.ReadAllBytes(Path.Combine(folder!, $"dump-{f}-cgram.bin")));
        for (int k = 1; k < rows.Count && rows[k].Frame <= 620; k++)
        {
            flow.Step(rows[k - 1].NextPad);
            foreach (var (f, cgram) in dumps)
                if (rows[k].Frame == f - 1)
                {
                    var p = flow.Logo.Palette;
                    int bad = Enumerable.Range(0, 256).Count(c => p[c] != (cgram[2 * c] | cgram[2 * c + 1] << 8));
                    report.Add($"dump {f} (state {flow.Logo.State}): {bad} colours differ" + (bad == 0 ? "" : " at " + string.Join(" ", Enumerable.Range(0, 256).Where(c => p[c] != (cgram[2 * c] | cgram[2 * c + 1] << 8)).Select(c => $"{c}:{p[c]:X4}/{(cgram[2 * c] | cgram[2 * c + 1] << 8):X4}"))));
                }
        }
        Assert.True(report.Count == 7 && report.All(r => r.Contains(": 0 colours")), string.Join("\n", report));
    }

    /// <summary>poweron: the Konami logo from the first step to the intro.</summary>
    [SkippableFact]
    public void PowerOnRunsTheLogo()
    {
        var rows = FlowRun("poweron");
        Skip.If(rows == null || rows[0].More == null, "no captures/flow-*/poweron/flow.csv with the step-5 s rows (log-flow.lua, M6 step 5)");
        var first = rows![0];
        var flow = FlowWithScreens(first, Pad.None, new GameProgress(first.Continues!.Value, first.Stage!.Value));
        var (failures, steps, seen) = Replay(flow, rows, until: (int)FlowMode.Intro, more: CheckScreens, soundRun: "poweron");
        Assert.True(failures.Count == 0, $"{failures.Count} differences in {steps} steps:\n{string.Join("\n", failures)}");
        Assert.Equal(FlowMode.Intro, flow.Mode);
        Assert.True(steps > 500, $"only {steps} steps");
    }

    /// <summary>Steps of the first demo's play that replay exactly (the ship's X, Y and lives, the clock and the random state): all of them,
    /// to the ship's loss that ends the demo. Until M15 step 1a this stopped at 600: the M9 step 2 run saw the port miss a kind-2 explosion
    /// at play step 609 (frame 8,580); with the later fixes the port's object pools equal the original's work RAM there
    /// (captures/demo1-20261128 dumps at 8,570-8,582) and the whole demo replays.</summary>
    public const int ExactDemoSteps = 3531;

    /// <summary>poweron: the title from its set-up through the fly-in and 1,024 idle steps, the demo set-up (stage 1), the weapon select's
    /// last sub-states, the stage set-up, the fly-in and the demo's first <see cref="ExactDemoSteps"/> play steps.</summary>
    [SkippableFact]
    public void PowerOnRunsTheTitleIntoTheFirstDemo() => TitleIntoDemo("poweron", 0, ExactDemoSteps);

    /// <summary>demo2: the title of the second cycle into the second demo (stage 2, its explosion bomb: M6 step 6), its first steps of play.
    /// The later demos (stages 3-6) play in the game; these flow replays build stages 1 and 2 only.</summary>
    [SkippableFact]
    public void TitleRunsIntoTheSecondDemo() => TitleIntoDemo("demo2", 1, 4000);

    private static void TitleIntoDemo(string name, int stage, int playSteps)
    {
        var rows = FlowRun(name);
        Skip.If(rows == null || rows[0].More == null, "no captures/flow-*/poweron/flow.csv with the step-5 s rows (log-flow.lua, M6 step 5)");
        int at = rows!.FindIndex(r => r.Mode == (int)FlowMode.Title);
        Assert.True(at > 0, "no title in the run");
        var first = rows[at];
        var flow = FlowWithScreens(first, rows[at - 1].NextPad, new GameProgress(first.Continues!.Value, first.Stage!.Value));
        var (failures, steps, seen) = Replay(flow, rows.Skip(at).ToList(), playSteps: playSteps, more: (r, f, check) =>
        {
            CheckScreens(r, f, check);
            if (r.Mode == (int)FlowMode.Play && f.Run is { } run)
            {
                check("$1006", r.More![25], run.Ship.X);
                check("$1008", r.More[26], run.Ship.Y);
                check("$5E", r.More[27], run.Ship.Lives);
                check("$56 (play)", r.Random, run.Rng.State);
            }
        }, soundRun: name);
        Assert.True(failures.Count == 0, $"{failures.Count} differences in {steps} steps:\n{string.Join("\n", failures)}");
        Assert.Contains((0x0D, 0), seen);
        Assert.Contains((5, 1), seen);
        Assert.True(flow.InDemo);
        Assert.Equal(stage, flow.Run!.StageIndex);
    }

    /// <summary>poweron: the demo's end (mode $0E: the fade, then the counters cleared) back to the logo, from the step the ship's loss ends
    /// the demo.</summary>
    [SkippableFact]
    public void DemoEndFadesBackToTheLogo()
    {
        var rows = FlowRun("poweron");
        Skip.If(rows == null || rows[0].More == null, "no captures/flow-*/poweron/flow.csv with the step-5 s rows (log-flow.lua, M6 step 5)");
        int at = rows!.FindIndex(r => r.Mode == (int)FlowMode.DemoEnd);
        Skip.If(at < 0, "the run ends before the demo's end");
        var first = rows[at];
        var flow = FlowWithScreens(first, rows[at - 1].NextPad, new GameProgress(first.Continues!.Value, first.Stage!.Value));
        var (failures, steps, seen) = Replay(flow, rows.Skip(at).ToList(), until: (int)FlowMode.Intro, more: CheckScreens, soundRun: "poweron");
        Assert.True(failures.Count == 0, $"{failures.Count} differences in {steps} steps:\n{string.Join("\n", failures)}");
        Assert.Contains((0, 1), seen);
        Assert.Equal(FlowMode.Intro, flow.Mode);
    }
}
