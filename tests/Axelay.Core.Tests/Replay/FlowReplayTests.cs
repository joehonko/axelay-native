using Axelay.Assets.Pack;
using Axelay.Core.Flow;
using Axelay.Core.Objects;
using Axelay.Core.Player;
using Axelay.Core.Stage;

namespace Axelay.Core.Tests.Replay;

/// <summary>
/// The game flow (M6 step 3, <see cref="GameFlow"/>) against the original step for step: the flow captures' s rows
/// (tools/mesen/log-flow.lua: at each logic step's entry $36, $32, $34, $D6, $56, the pad $F0, $1E60, $1E62, $0E00, $0E02, $0E10) and
/// the death capture's l rows (after each step: $32, $34, $36, $D6, $56, $F0). Outside play the flow's own timers, slot, fade, clock
/// and random state are compared too; in play (the fly-in and mode 6) the stage's run steps, built from the base pack as the game
/// window builds it. Skip without the captures.
/// </summary>
public partial class FlowReplayTests
{
    /// <summary>One state the original logged and the pad the step after it read.</summary>
    private sealed record FlowRow(int Frame, ushort Step, int Mode, int Sub, ushort Clock, ushort Random, Pad NextPad,
        int? Continues = null, int? Stage = null, ushort? Timer = null, ushort? Slot = null, ushort? Fade = null)
    {
        /// <summary>The fields from $0E04 on (log-flow.lua since M6 step 5: $0E04, $0E06, $0E08, $1E00, $1E20-$1E26, $0E60-$0E6A, $1E36, $1E34, $1E64, $1E50-$1E5E, $1006, $1008, $5E), or null.</summary>
        public IReadOnlyList<int>? More { get; init; }
    }

    /// <summary>The s rows of captures/flow-*/&lt;run&gt;/flow.csv (newest folder with them), or null.</summary>
    private static List<FlowRow>? FlowRun(string run)
    {
        var captures = Path.Combine(ShipCapture.RepoRoot(), "captures");
        if (!Directory.Exists(captures)) return null;
        foreach (var folder in Directory.GetDirectories(captures, "flow-*").OrderByDescending(Path.GetFileName))
        {
            var file = Path.Combine(folder, run, "flow.csv");
            if (!File.Exists(file)) continue;
            var rows = File.ReadLines(file).Where(l => l.StartsWith("s,")).Select(l => l.TrimEnd().Split(',')).Select(f =>
            {
                ushort H(int i) => Convert.ToUInt16(f[i], 16);
                return new FlowRow(int.Parse(f[1]), H(2), H(3), H(4), H(5), H(6), (Pad)H(7), H(9), H(10), H(11), H(12), H(13))
                {
                    More = f.Length > 43 ? [.. Enumerable.Range(15, 28).Select(i => (int)H(i))] : null,
                };
            }).ToList();
            if (rows.Count > 0) return rows;
        }
        return null;
    }

    /// <summary>The flow started at <paramref name="first"/>'s state.</summary>
    private static GameFlow FlowAt(FlowRow first, Pad lastPad, GameProgress progress, StageCarry? carry = null) =>
        new(MakeRun, WeaponTables(), ContinueTables(), sound: SoundCapture.Tables(), at: new FlowState((FlowMode)first.Mode, first.Sub, first.Step, first.Clock, first.Random, first.Timer ?? 0,
            first.Slot ?? 0, first.Fade ?? 0), progress: progress, carry: carry, lastPad: lastPad);

    /// <summary>Steps the flow through the rows (rows[0] is where it starts) and lists what differs, up to
    /// <paramref name="playSteps"/> steps into play (mode 6) or the first row in mode <paramref name="until"/>.</summary>
    private static (List<string> Failures, int Steps, HashSet<(int, int)> Seen) Replay(GameFlow flow, IReadOnlyList<FlowRow> rows,
        int playSteps = int.MaxValue, int? until = null, Action<FlowRow, GameFlow, Action<string, int?, int>>? more = null, string? soundRun = null, bool soundInPlay = true)
    {
        var failures = new List<string>();
        // (M7 step 3) the sound requests of each step against the run's sound capture (captures/pushes-*/flow/<run>), where there is one
        var sounds = soundRun != null ? SoundCapture.ForFlow(soundRun) : null;
        SoundSteps = 0;
        var seen = new HashSet<(int, int)>();
        int steps = 0, played = 0;
        for (int k = 1; k < rows.Count && failures.Count < 20; k++)
        {
            flow.Step(rows[k - 1].NextPad);
            steps++;
            var r = rows[k];
            var s = flow.State;
            seen.Add((r.Mode, r.Sub));
            void Check(string what, int? original, int port)
            {
                if (original is { } o && o != port) failures.Add($"frame {r.Frame} step ${r.Step:X4} ({r.Mode:X}/{r.Sub}): {what} original ${o:X4}, port ${port:X4}");
            }
            Check("mode", r.Mode, (int)s.Mode);
            Check("sub-state", r.Sub, s.Sub);
            Check("$36", r.Step, s.StepCount);
            Check("$1E60", r.Continues, flow.Progress.Continues);
            Check("$1E62", r.Stage, flow.Progress.StageIndex);
            if (r.Mode != (int)FlowMode.Play && !(r.Mode == (int)FlowMode.StageSetup && r.Sub == 1))
            {
                Check("$D6", r.Clock, s.Clock);
                Check("$56", r.Random, s.Random);
                Check("$0E00", r.Timer, s.Timer);
                Check("$0E02", r.Slot, s.Slot);
                Check("$0E10", r.Fade, s.Fade);
            }
            else Check("$D6", r.Clock, flow.Clock);
            more?.Invoke(r, flow, Check);
            if (sounds != null && (soundInPlay || !flow.InPlay) && sounds.TryGetValue(r.Frame, out var original))
            {
                SoundSteps++;
                if (!flow.Sound.Requested.SequenceEqual(original))
                    failures.Add($"frame {r.Frame} step ${r.Step:X4} ({r.Mode:X}/{r.Sub}): sound original {SoundCapture.Show(original)}, port {SoundCapture.Show(flow.Sound.Requested)}");
            }
            if (r.Mode == (int)FlowMode.Play && ++played >= playSteps) break;
            if (until is { } u && r.Mode == u) break;
        }
        if (sounds != null && SoundSteps == 0) failures.Add($"no step compared with the sound capture of {soundRun}");
        return (failures, steps, seen);
    }

    /// <summary>(M7) Steps whose sound requests the last <see cref="Replay"/> compared (0 without a sound capture).</summary>
    [ThreadStatic] private static int SoundSteps;

    /// <summary>The clear1 run: stage 1's clear (mode $0B), the weapon select for stage 2 from sub-state 0 (the bot's A, B, A confirm the
    /// three slots), its wait, fade and music, the stage set-up (mode 5), stage 2's fly-in and the first steps of play.</summary>
    [SkippableFact]
    public void StageClearRunsIntoTheWeaponSelectAndTheNextStage()
    {
        var rows = FlowRun("clear1");
        Skip.If(rows == null, "no captures/flow-*/clear1/flow.csv with s rows (tools/mesen/log-flow.lua, M6 step 3)");
        Skip.If(!Directory.Exists(Path.Combine(ShipCapture.RepoRoot(), "assets", "base", "stages", "stage2")), "no stage 2 in the base pack");
        int at = rows!.FindIndex(r => r.Mode == (int)FlowMode.StageClear);
        Assert.True(at > 0, "no stage clear in the run");
        var first = rows[at];
        var flow = FlowAt(first, rows[at - 1].NextPad, new GameProgress(first.Continues!.Value, first.Stage!.Value));
        var (failures, steps, seen) = Replay(flow, rows.Skip(at).ToList(), playSteps: 100, soundRun: "clear1", soundInPlay: false);   // started without stage 1's run: stage 2 starts with the default auto-fire counter (the original has 3), so its shots are a step apart; the stage replays compare play's sounds
        Assert.True(failures.Count == 0, $"{failures.Count} differences in {steps} steps:\n{string.Join("\n", failures)}");
        Assert.Contains((6, 0), seen);
        Assert.Contains((5, 1), seen);
        Assert.Equal(9, seen.Count(m => m.Item1 == 4));   // all nine weapon-select sub-states
        Assert.Equal(1, flow.Progress.StageIndex);
    }

    /// <summary>The gameover run: the ship's last death, the continue screen (fade, set-up, the countdown 9 to 0 with a random draw
    /// per step) and, with no Start, $00:A824: the continues reset, the work RAM's counters cleared, mode 0 (the Konami logo).</summary>
    [SkippableFact]
    public void CountdownRunsOutBackToTheLogo()
    {
        var rows = FlowRun("gameover");
        Skip.If(rows == null, "no captures/flow-*/gameover/flow.csv with s rows (tools/mesen/log-flow.lua, M6 step 3)");
        int at = rows!.FindIndex(r => r.Mode == (int)FlowMode.Continue);
        Assert.True(at > 0, "no game over in the run");
        var first = rows[at];
        var flow = FlowAt(first, rows[at - 1].NextPad, new GameProgress(first.Continues!.Value, first.Stage!.Value));
        var (failures, steps, seen) = Replay(flow, rows.Skip(at).ToList(), until: (int)FlowMode.Logo, soundRun: "gameover");
        Assert.True(failures.Count == 0, $"{failures.Count} differences in {steps} steps:\n{string.Join("\n", failures)}");
        Assert.Equal(FlowMode.Logo, flow.Mode);
        Assert.Equal(Enumerable.Range(1, 8).Select(s => (7, s)), seen.Where(m => m.Item1 == 7).OrderBy(m => m.Item2));   // 0 is the start
        Assert.True(steps > 642, $"only {steps} steps");
    }

    /// <summary>The death capture's first game over and continue (M4 step 11, docs/enemy-findings.md section 14): the continue screen,
    /// Start in the countdown ($00:DB44, mode 3 from sub-state 2), the weapon select (three Starts), the stage set-up and stage 1 again
    /// from its fly-in into play. Its l rows are logged after each step and do not hold $0E00-$0E10.</summary>
    [SkippableFact]
    public void ContinueRunsBackIntoTheStage()
    {
        var all = ShipCapture.Death();
        Skip.If(all == null, "no captures/death-*/stage-0.csv");
        var steps = all!.Steps;
        int at = steps.ToList().FindIndex(s => s.Word(0x32) == 7);
        Assert.True(at > 0, "no game over in the capture");
        var rows = new List<FlowRow>();
        for (int i = at; i < steps.Count - 1; i++)
        {
            var s = steps[i];
            rows.Add(new FlowRow(s.Frame, s.Word(0x36), s.Word(0x32), s.Word(0x34), s.Word(0xD6), s.Word(0x56), (Pad)steps[i + 1].Word(0xF0)));
        }
        var written = all.Writes.Where(w => w.Address == 0x1E60).Select(w => (int)w.Value).ToList();
        Assert.NotEmpty(written);
        // the flow from the game-over step, with the save state's 5 continues (the continue screen takes one: the w rows' first $1E60)
        var before = new GameProgress(5);
        var flow = FlowAt(rows[0], (Pad)steps[at].Word(0xF0), before);
        var (failures, count, seen) = Replay(flow, rows, playSteps: 30);
        Assert.True(failures.Count == 0, $"{failures.Count} differences in {count} steps:\n{string.Join("\n", failures)}");
        Assert.Contains((3, 2), seen);
        Assert.Contains((4, 4), seen);
        Assert.Contains((6, 0), seen);
        Assert.DoesNotContain((4, 0), seen);   // a continue enters the weapon select at sub-state 3
        Assert.Equal(written[0], flow.Progress.Continues);
        Assert.Equal((0u, (ushort)3), (flow.Progress.Score, flow.Progress.Lives));
    }

    /// <summary>Stage 1 (top view) or 2 (side view) from the base pack, as the game window's StageSession builds a run for the flow.</summary>
    private static StageRun MakeRun(StageStart start)
    {
        var pack = Pack.Load(ShipCapture.BasePackRoot());
        var carry = start.Carry;
        var t = pack.Tables()!;
        var tables = new MotionTables(t.SineE129, t.SineE329, t.SineE529, t.Perspective) { WindLaser = t.WindLaser is { } windLaser ? System.Convert.FromHexString(windLaser) : null };
        StageRun run;
        if (start.StageIndex == 0)
        {
            var (setup, records, _, _, bg1, firstRowRead, ground, sprites) = Stage1Pack.Load();
            run = new StageRun(setup, records, tables, sprites, start.Map, start.RapidFire, loadout: start.Loadout, clock: start.Clock, random: start.Random,
                enemies: Stage1Pack.Enemies(), difficulty: start.Difficulty);
            run.SetGround((c, r) => (ushort)bg1.EntryAt(c, r), firstRowRead, bg1.HeightInTiles, ground, Stage1Pack.GroundLoads());
        }
        else if (start.StageIndex == 1)
        {
            var stage = pack.Stage("stage2");
            var data = pack.SideScroll("stage2", stage)!;
            var setup = new ScrollSetup(data.Layers[0].StartSpeed, data.Layers[0].SpeedAfterTrigger, data.Layers[1].SpeedAfterTrigger,
                data.TriggerDistance, data.Ramps.Select(r => new SpeedRamp(r.Target, r.Step)).ToList(), data.Brightness, data.FadeStepsPerLevel,
                SideView: true);
            var records = pack.ReadJson<ScriptFile>($"stages/stage2/{stage.Script}").Records
                .Select(r => new ScriptRecord(r.Position, r.LevelFlags, r.Kind == "command", r.Type, r.Argument)).ToList();
            var bg1 = pack.Layer("stage2", stage.Layers[0]);
            var ground = pack.Ground("stage2", stage)!.Tiles.Select(b => (byte)b).ToArray();
            run = new StageRun(setup, records, tables, Stage1Pack.Sprites(pack), start.Map, start.RapidFire, loadout: start.Loadout, clock: start.Clock,
                random: start.Random, enemies: Stage1Pack.Enemies(), difficulty: start.Difficulty,
                beforeSpawn: carry == null ? null : s => s.LoadLeftovers(carry.ShipAnim, carry.ExplosionStep, carry.ExplosionRound, carry.RecoilTimer));
            run.SetSideViewGround((x, y) => (ushort)bg1.EntryAt(x, y), bg1.WidthInTiles, ground, 8);
        }
        else throw new InvalidOperationException($"the replays need stages 1 and 2, not {start.StageIndex + 1}");
        if (carry != null)
        {
            run.Input.Carry(carry.PadWord, carry.PadHeld, carry.AutoFireCounter);
            run.EnemyTileFrame = carry.EnemyTileFrame;
        }
        start.Progress.Start(run);
        return run;
    }

    /// <summary>The continue screen's countdown data from the base pack.</summary>
    public static ContinueTables ContinueTables()
    {
        var c = Pack.Load(ShipCapture.BasePackRoot()).ContinueCountdown();
        return new([.. c.RingRows.Select(r => (IReadOnlyList<int>)r)], [.. c.Sparks.Select(s => (s[0], s[1], s[2], s[3]))],
            [.. c.SparkFrames.Select(f => (IReadOnlyList<SpritePiece>)[.. f.Select(x => new SpritePiece((sbyte)x[0], (sbyte)x[1], (ushort)x[2]))])]);
    }

    /// <summary>The weapon select's tables from the base pack.</summary>
    public static WeaponSelectTables WeaponTables()
    {
        var s = Pack.Load(ShipCapture.BasePackRoot()).WeaponSelection();
        static IReadOnlyList<SpritePiece> Pieces(List<int[]> p) => [.. p.Select(x => new SpritePiece((sbyte)x[0], (sbyte)x[1], (ushort)x[2]))];
        return new([.. s.Options.Select(stage => (IReadOnlyList<IReadOnlyList<int>>)[.. stage.Select(slot => (IReadOnlyList<int>)slot)])],
            [.. s.Glow.Select(g => (IReadOnlyList<int>)g)], s.SlotColours, s.FirstSlotColour, Pieces(s.Frame), Pieces(s.Ring));
    }
}
