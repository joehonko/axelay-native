using Axelay.Core.Objects;
using Axelay.Core.Stage;

namespace Axelay.Core.Tests.Replay;

/// <summary>
/// All of stage 3 through StageRun (M5 step 12d, docs/stage3-findings.md sections 4, 5, 9): <see cref="ShipReplay"/> on
/// <see cref="ShipCapture.Stage3"/>, from the step after the setup to the stage clear, every enemy type a stand-in (the stand-ins
/// are listed in <see cref="ShipReplay"/>; none of stage 3's script types is ported before step 12e). After every step: the game
/// mode, clock, input word, palette request, the per-stage routine's gate, the scroll (positions, trigger, BG2), the sideways
/// scroll ($1E20, $1E24), $0602, the script pointer ($6C), $0600; in play also the ship record and timers, weapon slots, scenery
/// offsets, every player-object record, the ported enemy records (the explosions, debris, aimed bullets), the score and the
/// effect list, and the records the script made where the original made them (pool allocation). Skips without the capture.
/// </summary>
public class Stage3StageRunReplayTests(Xunit.Abstractions.ITestOutputHelper output)
{
    /// <summary>The replay is checked up to here (M5 step 12h, the boss): past the stage clear at 60,524, so to the end of stage 3.</summary>
    private const int CoveredUntil = 60600;

    internal sealed record Result(List<string> Failures, int Steps, int Play, int Live, ShipReplay Replay, SortedDictionary<int, int> Compared, int LastFrame);

    private static int ScriptBase()
    {
        var pack = Axelay.Assets.Pack.Pack.Load(ShipCapture.BasePackRoot());
        var stage = pack.Stage("stage3");
        var first = pack.ReadJson<Axelay.Assets.Pack.ScriptFile>($"stages/stage3/{stage.Script}").Records[0];
        return Convert.ToInt32(first.Address[4..], 16);   // "$1C:B466": $6C is the offset of the next record in bank $1C
    }

    /// <summary>Stage 3 ends here for this step: the mid-boss ($92) is a stand-in, but the scroll replay stops at its start because
    /// the stage position falls behind the port's while it slows the scroll (step 12g).</summary>
    internal static Result Replay(Action<ShipReplay, int>? mutate = null, ShipCapture? level = null)
    {
        var capture = level ?? ShipCapture.Stage3()!;
        var replay = new ShipReplay(capture);
        var run = replay.Run;
        var ship = run.Ship;
        var beforeCollisions = run.BeforeCollisions;
        ShipStep? stepNow = null;
        var afterEnemies = run.AfterEnemies;
        // stand-in: pool A's allocator pointer at the ship, as the enemy loop left it (the ship's debris takes the next free record from it)
        run.AfterEnemies = () =>
        {
            afterEnemies?.Invoke();
            if (stepNow!.Hook is { } k && k.EnemyPointer >= 0) run.Enemies.PoolA.Pointer = (k.EnemyPointer - run.Enemies.PoolA.FirstAddress) / ObjectPool.RecordSize;
            if (stepNow!.Hook is { } hk)
                for (int s = 0; s < run.Enemies.PoolA.Count; s++)   // the records that are still taken at the ship (a stand-in bullet the original frees later in the step)
                    if ((hk.EnemyFree >> s & 1) == 0 && run.Enemies.PoolA.Slots[s].IsFree) run.Enemies.PoolA.Slots[s].Kind = 0xFF;
        };
        run.BeforeCollisions = () => { beforeCollisions?.Invoke(); };
        int scriptBase = ScriptBase();
        var failures = new List<string>();
        void Fail(string m) { if (failures.Count < (Environment.GetEnvironmentVariable("AXELAY_FAILS") is { } n ? int.Parse(n) : 15)) failures.Add(m); }
        int steps = 0, play = 0, live = 0, lastFrame = 0;
        var tilemapDumps = new SortedDictionary<int, string>();
        foreach (var (frame, folder) in level != null ? [] : new[] { (44494, "ground3"), (53499, "ground3b") })   // a dump at 53,499 (ground3b) shows tiles the port fetched that the original has not: see docs section 13
            if (File.Exists(Path.Combine(ShipCapture.RepoRoot(), "captures", folder, $"wram-{frame}.txt"))) tilemapDumps[frame] = Path.Combine(ShipCapture.RepoRoot(), "captures", folder, $"wram-{frame}.txt");
        var compared = new SortedDictionary<int, int>();
        int setup = capture.SetupIndex;
        for (int i = setup + 1; i < capture.Steps.Count; i++)
        {
            var s = capture.Steps[i];
            if (level == null && s.Frame >= CoveredUntil) break;
            stepNow = s;
            lastFrame = s.Frame;
            mutate?.Invoke(replay, i - setup);
            // the boss's waits on its second form's art end where the original's did (the decompression's time, not modelled)
            if (run.Types3 is { } t3) t3.Boss.OriginalBody ??= () =>
                stepNow!.Objects.TryGetValue(ShipReplay.RowIndex(run.Enemies.PoolB, 0), out var o) && (o[0] | o[1] << 8) == Enemies.Stage3Boss.Type
                    ? (o[0x0E] | o[0x0F] << 8, o[0x10] | o[0x11] << 8) : null;
            replay.Step(i);
            steps++;
            // stand-in: the shots' hit bytes as $00:E426 left them (the stand-in enemies' boxes are the port's)
            for (int slot = 0; slot < PlayerObjects.Count; slot++)
                if (!run.Objects.Slots[slot].IsFree && s.Objects.TryGetValue(slot + 1, out var shot) && (shot[0] | shot[1] << 8) == run.Objects.Slots[slot].Kind)
                    run.Objects.Slots[slot].Hit = shot[5];
            var expect = (Mode: s.Word(0x32), Clock: s.Word(0xD6), Word: s.Word(0x0E70), Counter: s.Word(0x0E7C), Request: s.Word(0xD2),
                Gate: s.Word(0x0358), Position: s.Word(0x080C), Bg1: s.Word(0x1E22), Bg2: s.Word(0x1E26),
                Trigger: (s.Word(0x081E) & 0x8000) != 0, Script: s.Word(0x6C), Section: s.Word(0x0600),
                Pixels: s.Word(0x1E20), Half: s.Word(0x1E24), Reg0602: s.Word(0x0602));
            var got = (Mode: (ushort)run.Mode, Clock: run.Clock, Word: (ushort)run.Input.Word, Counter: run.Input.AutoFireCounter,
                Request: (ushort)run.Script.PaletteRequest, Gate: (ushort)run.Script.StageRoutine, Position: run.Scroll.Bg1.StagePosition,
                Bg1: run.Scroll.Bg1.Position, Bg2: run.Scroll.Bg2.Position, Trigger: run.Scroll.Triggered,
                Script: (ushort)(scriptBase + 5 * run.Script.Next), Section: (ushort)run.SectionMode,
                Pixels: run.HScroll.Pixels, Half: run.HScroll.Half, Reg0602: run.HScroll.Quarter);
            if (s.Word(0x32) != 6 || s.Word(0x1E24) == 0)   // the centring writes $1E20/$1E24 (at least the base 256) in play steps once the gate is set
                { expect.Pixels = got.Pixels; expect.Half = got.Half; }   // the centring runs in play steps only
            if (expect != got) Fail($"step at frame {s.Frame}:\n  original {expect}\n  port     {got}");
            if (s.Word(0x32) != 6) { if (run.Mode == StageMode.StageClear) break; continue; }
            play++;

            var rec = (Rec: $"{s.Byte(0x1000):X2} {s.Byte(0x1002):X2} {s.Byte(0x1005):X2} {s.Word(0x1006):X4} {s.Word(0x1008):X4} " +
                            $"{s.Word(0x100A):X4} {s.Word(0x100C):X4} {s.Word(0x100E):X4} {s.Byte(0x1010):X2} {s.Byte(0x1011):X2} {s.Word(0x1016):X4}",
                Timers: $"{s.Word(0x0322):X4} {s.Word(0x0324):X4} {s.Word(0x032A):X4} {s.Word(0x60):X4} {s.Word(0x1014):X4} {s.Word(0x0364):X4} {s.Word(0x0328):X4}",
                Slots: string.Join(" ", Enumerable.Range(0, 5).Select(k => s.Word(0x0330 + 2 * k).ToString("X2"))),
                Offsets: $"{s.Word(0x84):X4} {s.Word(0x86):X4} {s.Word(0xB8):X4}");
            var mine = (Rec: $"{ship.Type:X2} {(byte)ship.State:X2} {ship.Hit:X2} {ship.X:X4} {ship.Y:X4} " +
                             $"{ship.Vx:X4} {ship.Vy:X4} {ship.Slot:X4} {ship.ExplosionStep:X2} {ship.ExplosionRound:X2} {ship.Anim:X4}",
                Timers: $"{ship.RecoilTimer:X4} {ship.BlinkTimer:X4} {ship.Tilt:X4} {ship.Frame:X4} {ship.Glow:X4} {ship.LostSlot:X4} {ship.StageEnd:X4}",
                Slots: string.Join(" ", Enumerable.Range(0, 5).Select(k => run.Weapons.Slots[k].ToString("X2"))),
                Offsets: $"{run.Offsets.X:X4} {run.Offsets.Y:X4} {(ushort)(run.Offsets.GroundX | run.Offsets.GroundY << 8):X4}");
            if (rec != mine) Fail($"ship at frame {s.Frame}:\n  original {rec}\n  port     {mine}");

            for (int slot = 0; slot < PlayerObjects.Count; slot++)
            {
                var port = run.Objects.Slots[slot];
                if (s.Objects.TryGetValue(slot + 1, out var original))
                {
                    live++;
                    if (!port.ToBytes().AsSpan().SequenceEqual(original))
                        Fail($"frame {s.Frame} slot {slot}:\n  original {Convert.ToHexString(original)}\n  port     {Convert.ToHexString(port.ToBytes())}");
                }
                else if (!port.IsFree) Fail($"frame {s.Frame} slot {slot}: free in the original, port {Convert.ToHexString(port.ToBytes())}");
            }
            // the pool allocators' pointers ($70 pool B, $72 pool A) as the step ended: the records the script made went where the original's did
            // (the stand-ins' own checks are in ShipReplay: ScriptSlotMisses, SpawnMisses)

            // the ported records of both pools (all 24 bytes; not on the step a record was taken over from the capture)
            foreach (var (pool, isA) in new[] { (run.Enemies.PoolB, false), (run.Enemies.PoolA, true) })
                for (int slot = 0; slot < pool.Count; slot++)
                {
                    if (replay.Adopted.Contains((isA, slot))) continue;
                    var r = pool.Slots[slot];
                    bool liveThere = s.Objects.TryGetValue(ShipReplay.RowIndex(pool, slot), out var original);
                    int type = liveThere ? original![0] | original[1] << 8 : r.Kind;
                    if (!run.Enemies.IsPorted(pool, type, liveThere ? original![0x0F] : r.A >> 8) && (r.IsFree || !run.Enemies.IsPorted(pool, r.Kind, r.A >> 8))) continue;
                    compared[type] = compared.GetValueOrDefault(type) + 1;
                    var bytes = r.ToBytes();
                    if (!liveThere && !r.IsFree) Fail($"frame {s.Frame} {(isA ? "A" : "B")}{slot}: free in the original, port {Convert.ToHexString(bytes)}");
                    else if (liveThere && !bytes.AsSpan().SequenceEqual(original))
                        Fail($"frame {s.Frame} {(isA ? "A" : "B")}{slot}:\n  original {Convert.ToHexString(original!)}\n  port     {Convert.ToHexString(bytes)}");
                }
            foreach (var dump in tilemapDumps.Where(d => s.Frame >= d.Key).ToList()) { tilemapDumps.Remove(dump.Key); CheckTilemap(run, Fail, dump.Key, dump.Value); }
            var expectScore = (ShipReplay.CapturedScore(s), ShipReplay.CapturedHiScore(s), ShipReplay.CapturedExtend(s));
            if (expectScore != (run.Score.Value, run.Score.HiScore, run.Score.NextExtend))
                Fail($"frame {s.Frame}: score/hi/extend original {expectScore}, port {(run.Score.Value, run.Score.HiScore, run.Score.NextExtend)}");
            var effects = run.Effects.ToBytes();
            if (s.Effects.Length >= effects.Length && !effects.AsSpan().SequenceEqual(s.Effects.AsSpan(0, effects.Length)))
                Fail($"frame {s.Frame}: effect list\n  original {Convert.ToHexString(s.Effects.AsSpan(0, effects.Length))}\n  port     {Convert.ToHexString(effects)}");
            if (run.Mode == StageMode.StageClear) break;
        }
        failures.AddRange(replay.RandomMismatches.Select(m => "random state at the object loop, " + m));
        failures.AddRange(replay.ShipRandomMismatches.Select(m => "random state at the ship, " + m));
        // SpawnMisses is left out: a script object the original makes and frees within the step (type $DF) and the placeholders above are freed by the adoption, and no stage 3 type is made by ported code
        failures.AddRange(replay.ScriptSlotMisses);
        failures.AddRange(replay.UnexplainedAdoptions);
        return new Result(failures, steps, play, live, replay, compared, lastFrame);
    }

    [SkippableFact]
    public void Stage3StageRunFollowsTheCapture()
    {
        Skip.If(ShipCapture.Stage3() == null, "no captures/stage3-*/stage-16.csv");
        var r = Replay();
        var p = r.Replay;
        output.WriteLine($"{r.Steps} steps to frame {r.LastFrame}, {r.Play} play steps, {r.Live} live player records");
        // (M7 step 3) the sound requests against the stage capture's sound run (captures/pushes-*), where there is one
        if (p.Sounds is { } sounds) { output.WriteLine(sounds.Summary()); Assert.True(sounds.Mismatches.Count == 0, sounds.Summary()); }
        output.WriteLine($"stand-ins {p.StandIns}, adoptions {p.Adoptions}, score adoptions {p.ScoreAdoptions}, bullet collision adoptions " +
                         $"{p.BulletCollisionAdoptions}, script waits {p.Run.Script.Waits}, unhandled script records {p.Run.Script.Unhandled}");
        output.WriteLine($"script objects {p.ScriptObjects}, ship random mismatches {p.ShipRandomMismatches.Count} (excused {p.ShipRandomExcused}), object-loop random mismatches {p.RandomMismatches.Count}");
        output.WriteLine("compared by type: " + string.Join(", ", r.Compared.Select(c => $"{c.Key:X2}: {c.Value}")));
        output.WriteLine("stand-in types: " + string.Join(" ", p.StandInTypes.Select(kv => $"{kv.Key}:{kv.Value}")));
        Assert.True(r.Failures.Count == 0, $"{r.Failures.Count}+ mismatches over {r.Steps} steps:\n" + string.Join("\n", r.Failures.Take(20)));
        Assert.Equal(0, p.Run.Script.Unhandled);
        Assert.Equal(StageMode.StageClear, p.Run.Mode);   // the replay reached the stage clear
        Assert.True(r.Play > 2400 && r.Live > 2000, $"only {r.Play} play steps, {r.Live} live records");
    }

    /// <summary>The original's BG1 tilemap in work RAM ($7E:4000, dumped at frame 44,494 by tools/mesen/log-stage.lua with AXELAY_DUMP_FRAME;
    /// captures/ground3/wram-44494.txt, git-ignored; skipped without it) against the port's: the tiles $C5 and $D8 wrote and blanked. Cells the original holds that the port has empty (20 at 44,494: a slanted 5 x 4 block of columns 4-11, rows 22-25, tile pictures another type draws, e.g. $4B or $DB, a stand-in for now) are not counted.</summary>
    private static void CheckTilemap(StageRun run, Action<string> fail, int frame, string path)
    {
        if (run.Enemies.Ground == null) return;
        var map = Convert.FromHexString(File.ReadAllLines(path)[1]);
        var bad = new List<string>();
        for (int row = 0; row < 64; row++)
            for (int column = 0; column < 64; column++)
            {
                int original = (map[(row * 64 + column) * 2] | map[(row * 64 + column) * 2 + 1] << 8) & 0x3FF;   // the tile number: ground depends on it only
                int port = run.Enemies.Ground.EntryAt(column, row) & 0x3FF;
                if (port != original && (original == 0 || port != 0)) bad.Add($"({column},{row}) port {port:X4} orig {original:X4}");
            }
        if (bad.Count > 0) fail($"tilemap at frame {frame}: {bad.Count} cells differ from the RAM dump of frame {frame}: {string.Join("; ", bad.Take(int.Parse(Environment.GetEnvironmentVariable("AXELAY_CELLS") ?? "30")))}");
    }

    private static bool _moved;

    /// <summary>Mutation check: each small change to the port must show as mismatches.</summary>
    [SkippableTheory]
    [InlineData("script")]
    [InlineData("debris")]
    [InlineData("ship")]
    [InlineData("section")]
    [InlineData("tiles")]
    [InlineData("building")]
    [InlineData("pod")]
    [InlineData("wing")]
    [InlineData("dd")]
    [InlineData("boss")]
    [InlineData("gun")]
    [InlineData("bar")]
    [InlineData("pod54")]
    [InlineData("wall")]
    [InlineData("line55")]
    [InlineData("boss41")]
    [InlineData("part48")]
    [InlineData("core5D")]
    [InlineData("column1F")]
    [InlineData("shot13")]
    [InlineData("gunE0")]
    public void AChangedPortFailsTheStage3StageRunReplay(string mutation)
    {
        Skip.If(ShipCapture.Stage3() == null, "no captures/stage3-*/stage-16.csv");
        _moved = false;
        var r = Replay((replay, step) =>
        {
            var run = replay.Run;
            if (mutation == "script" && step == 1500) run.Scroll.SetSpeeds(0x11);                     // one step at 1 px: the script runs ahead
            if (mutation == "debris" && step >= 1000 && !_moved && run.Enemies.PoolA.Slots.FirstOrDefault(e => e.Kind == 0x3A) is { } d) { d.X += 0x100; _moved = true; }   // a ported record moved once
            if (mutation == "ship" && step == 2000) run.Ship.Hit = 2;                               // the ship destroyed
            if (mutation == "section" && step == 800) run.SectionMode ^= 1;                            // $0600 changed
            if (mutation == "tiles" && step == 1700 && run.Enemies.PoolB.Slots.FirstOrDefault(e => e.Kind == 0xC5 && !e.IsFree) is { } c) c.D += 0x20;   // a $C5 record's row address
            if (mutation == "building" && step == 1700 && run.Enemies.PoolB.Slots.FirstOrDefault(e => e.Kind == 0xD8 && !e.IsFree) is { } building) building.E ^= 1;   // a $D8 record's parity
            if (mutation == "pod" && step >= 300 && !_moved && run.Enemies.PoolB.Slots.FirstOrDefault(e => e.Kind == 0xDF && e.A == 3) is { } pod) { pod.B += 5; _moved = true; }   // a $DF pod's fire timer, once
            if (mutation == "wing" && step >= 300 && !_moved && run.Enemies.PoolB.Slots.FirstOrDefault(e => e.Kind == 0x38) is { } wing) { wing.Vy += 8; _moved = true; }   // a $38 pod's climb, once
            if (mutation == "boss" && !_moved && run.Enemies.PoolB.Slots[0] is { Kind: 0x92, A: 1 } boss && step > 2300) { boss.Vx += 2; _moved = true; }   // the mid-boss's sway, once
            if (mutation == "gun" && !_moved && run.Enemies.PoolB.Slots[2].Kind == 1 && run.Enemies.PoolB.Slots[0].A == 1) { run.Enemies.PoolB.Slots[2].Size -= 3; _moved = true; }   // a gun's hit points
            if (mutation == "pod54" && !_moved && run.Enemies.PoolB.Slots.FirstOrDefault(e => e.Kind == 0x54 && e.A == 2) is { } p54) { p54.D += 4; _moved = true; }   // a $54 pod's drift angle, once
            if (mutation == "wall" && !_moved && run.Enemies.PoolB.Slots.FirstOrDefault(e => e.Kind == 0xD4 && e.A == 1) is { } wall) { wall.C ^= 0x100; _moved = true; }   // a $D4 wall's picture index, once
            if (mutation == "line55" && !_moved && run.Enemies.PoolB.Slots.FirstOrDefault(e => e.Kind == 0x55) is { } l55) { l55.Y += 0x200; _moved = true; }   // $55's descent, once
            if (mutation == "boss41" && !_moved && run.Enemies.PoolB.Slots[0] is { Kind: 0x41, A: 2 } b41) { b41.X += 0x100; _moved = true; }   // the boss, once (the next step takes its X on from there)
            if (mutation == "part48" && !_moved && run.Enemies.PoolB.Slots.FirstOrDefault(e => e.Kind == 0x48) is { } p48) { p48.Vx += 1; _moved = true; }   // a part's angle, once
            if (mutation == "core5D" && !_moved && run.Enemies.PoolB.Slots.FirstOrDefault(e => e.Kind == 0x5D && e.A == 1) is { } c5d) { c5d.B += 1; _moved = true; }   // the core's timer, once
            if (mutation == "column1F" && !_moved && run.Enemies.PoolA.Slots.FirstOrDefault(e => e.Kind == 0x1F) is { } c1f) { c1f.B += 1; _moved = true; }   // a column's step, once
            if (mutation == "shot13" && !_moved && run.Enemies.PoolA.Slots.FirstOrDefault(e => e.Kind == 0x13) is { } s13) { s13.Vx += 8; _moved = true; }   // a shot's drift, once
            if (mutation == "gunE0" && !_moved && run.Enemies.PoolB.Slots.FirstOrDefault(e => e.Kind == 0xE0) is { } e0) { e0.Vx += 8; _moved = true; }   // a gun shot's drift, once
            if (mutation == "bar" && !_moved && run.Enemies.PoolA.Slots.FirstOrDefault(e => e.Kind == 0x1C) is { } bar && bar.A == 8) { bar.X += 0x80; _moved = true; }   // a falling bar
            if (mutation == "dd" && !_moved && run.Enemies.PoolB.Slots.FirstOrDefault(e => e.Kind == 0xDD && e.A == 2) is { } dd) { dd.Vx += 0x40; _moved = true; }   // a $DD pod's drift, once
        });
        Assert.NotEmpty(r.Failures);
    }
}
