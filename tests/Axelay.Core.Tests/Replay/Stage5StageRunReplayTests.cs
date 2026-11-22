using Axelay.Core.Objects;
using Axelay.Core.Stage;

namespace Axelay.Core.Tests.Replay;

/// <summary>
/// All of stage 5 up to the boss through StageRun (M5 step 12y, docs/stage5-findings.md section 10): <see cref="ShipReplay"/> on
/// <see cref="ShipCapture.Stage5"/>, from the step after the setup to the step before the boss (frame 93,032), every enemy type of the stage but
/// the boss ported (steps 12z, 12aa: no stand-in is left; every record of every type is compared on all 24 bytes). After every step: the game
/// mode, clock, input word, palette request, the per-stage routine's gate, the scroll (positions, trigger, BG2), the sideways
/// scroll ($1E20, $1E24), $0602, the script pointer ($6C), $0600; in play also the ship record and timers, weapon slots, scenery
/// offsets, every player-object record, the ported enemy records (the explosions, debris, aimed bullets), the score and the
/// effect list, and the records the script made where the original made them (pool allocation). Skips without the capture.
/// </summary>
public class Stage5StageRunReplayTests(Xunit.Abstractions.ITestOutputHelper output)
{
    /// <summary>The replay is checked up to here: the stage clear (frame 97,312: the boss $5B is ported, step 12ab).</summary>
    private const int CoveredUntil = 97313;

    internal sealed record Result(List<string> Failures, int Steps, int Play, int Live, ShipReplay Replay, SortedDictionary<int, int> Compared, int LastFrame);

    private static int ScriptBase()
    {
        var pack = Axelay.Assets.Pack.Pack.Load(ShipCapture.BasePackRoot());
        var stage = pack.Stage("stage5");
        var first = pack.ReadJson<Axelay.Assets.Pack.ScriptFile>($"stages/stage5/{stage.Script}").Records[0];
        return Convert.ToInt32(first.Address[4..], 16);   // "$1C:B466": $6C is the offset of the next record in bank $1C
    }

    /// <summary>The replay: one port step per logged step, every non-boss type is ported (12z, 12aa).</summary>
    internal static Result Replay(Action<ShipReplay, int>? mutate = null, ShipCapture? level = null)
    {
        var capture = level ?? ShipCapture.Stage5()!;
        var replay = new ShipReplay(capture);
        var run = replay.Run;
        var ship = run.Ship;
        var beforeCollisions = run.BeforeCollisions;
        ShipStep? stepNow = null;
        var startKinds = new ushort[run.Enemies.PoolA.Count];   // pool A's kinds at the start of the step
        var afterEnemies = run.AfterEnemies;
        // stand-in: pool A's allocator pointer at the ship, as the enemy loop left it (the ship's debris takes the next free record from it)
        run.AfterEnemies = () =>
        {
            afterEnemies?.Invoke();
            if (stepNow!.Hook is { } k && k.EnemyPointer >= 0) run.Enemies.PoolA.Pointer = (k.EnemyPointer - run.Enemies.PoolA.FirstAddress) / ObjectPool.RecordSize;
            if (stepNow!.Hook is { } hk)
                for (int s = 0; s < run.Enemies.PoolA.Count; s++)   // the records that are still taken at the ship (a stand-in bullet the original frees later in the step)
                {
                    var slot = run.Enemies.PoolA.Slots[s];
                    if ((hk.EnemyFree >> s & 1) == 0 && slot.IsFree) slot.Kind = 0xFF;
                    // the other way: a stand-in record the original has already freed at the ship (the capture shows the record as the step ended, e.g. the debris the ship makes in the slot a $44 left: stage 5, frame 83,626); the ship takes it, the end-of-step adoption restores the rest
                    else if ((hk.EnemyFree >> s & 1) != 0 && !slot.IsFree && startKinds[s] != 0 && startKinds[s] != slot.Kind && !run.Enemies.IsPorted(run.Enemies.PoolA, startKinds[s], 0)) slot.Free();
                }
        };
        run.BeforeCollisions = () => { beforeCollisions?.Invoke(); };
        int scriptBase = ScriptBase();
        var failures = new List<string>();
        void Fail(string m) { if (failures.Count < (Environment.GetEnvironmentVariable("AXELAY_FAILS") is { } n ? int.Parse(n) : 15)) failures.Add(m); }
        int steps = 0, play = 0, live = 0, lastFrame = 0;
        var compared = new SortedDictionary<int, int>();
        int setup = capture.SetupIndex;
        for (int i = setup + 1; i < capture.Steps.Count; i++)
        {
            var s = capture.Steps[i];
            if (level == null && s.Frame >= CoveredUntil) break;
            stepNow = s;
            lastFrame = s.Frame;
            mutate?.Invoke(replay, i - setup);
            for (int k = 0; k < startKinds.Length; k++) startKinds[k] = run.Enemies.PoolA.Slots[k].Kind;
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
            if (s.Word(0x32) != 6)   // stage 5 has no centring: $1E20 is the boss's (compared); $1E24 stays 0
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
        // SpawnMisses is left out: a script object the original makes and frees within the step (type $DF) and the placeholders above are freed by the adoption, and no stage 5 type is made by ported code
        failures.AddRange(replay.ScriptSlotMisses);
        failures.AddRange(replay.UnexplainedAdoptions);
        return new Result(failures, steps, play, live, replay, compared, lastFrame);
    }

    [SkippableFact]
    public void Stage5StageRunFollowsTheCapture()
    {
        Skip.If(ShipCapture.Stage5() == null, "no captures/stage5-*/stage-33.csv");
        var r = Replay();
        var p = r.Replay;
        output.WriteLine($"{r.Steps} steps to frame {r.LastFrame}, {r.Play} play steps, {r.Live} live player records");
        // (M7 step 3) the sound requests against the stage capture's sound run (captures/pushes-*), where there is one
        if (p.Sounds is { } sounds) { output.WriteLine(sounds.Summary()); Assert.True(sounds.Mismatches.Count == 0, sounds.Summary()); }
        output.WriteLine($"stand-ins {p.StandIns}, adoptions {p.Adoptions}, score adoptions {p.ScoreAdoptions}, bullet collision adoptions " +
                         $"{p.BulletCollisionAdoptions}, script waits {p.Run.Script.Waits}, unhandled script records {p.Run.Script.Unhandled}");
        output.WriteLine($"script objects {p.ScriptObjects}, ship random mismatches {p.ShipRandomMismatches.Count} (excused {p.ShipRandomExcused}), object-loop random mismatches {p.RandomMismatches.Count}");
        output.WriteLine("compared by type: " + string.Join(", ", r.Compared.Select(c => $"{c.Key:X2}: {c.Value}")));
        output.WriteLine($"reused script slots {p.ReusedScriptSlots}");
        output.WriteLine("stand-in types: " + string.Join(" ", p.StandInTypes.Select(kv => $"{kv.Key}:{kv.Value}")));
        Assert.True(r.Failures.Count == 0, $"{r.Failures.Count}+ mismatches over {r.Steps} steps:\n" + string.Join("\n", r.Failures.Take(int.Parse(Environment.GetEnvironmentVariable("AXELAY_SHOW") ?? "20"))));
        Assert.Equal(0, p.Run.Script.Unhandled);
        Assert.True(r.LastFrame == 97312 && r.Play > 13000 && r.Live > 100000, $"only {r.Play} play steps, {r.Live} live records, last frame {r.LastFrame}");
    }


    private static bool _moved;

    /// <summary>Mutation check: each small change to the port must show as mismatches.</summary>
    [SkippableTheory]
    [InlineData("script")]
    [InlineData("debris")]
    [InlineData("ship")]
    [InlineData("section")]
    [InlineData("request")]
    [InlineData("type9E")]
    [InlineData("type44")]
    [InlineData("typeDC")]
    [InlineData("type3D")]
    [InlineData("type3E")]
    [InlineData("type96")]
    [InlineData("typeA9")]
    [InlineData("type3B")]
    [InlineData("typeA7")]
    [InlineData("typeDE")]
    [InlineData("type01")]
    [InlineData("type40")]
    [InlineData("type38")]
    [InlineData("typeA8")]
    [InlineData("type97")]
    [InlineData("type9C")]
    [InlineData("type37")]
    [InlineData("type56")]
    [InlineData("typeD5")]
    [InlineData("type06")]
    [InlineData("type24")]
    [InlineData("typeE1")]
    [InlineData("type41")]
    [InlineData("type42")]
    [InlineData("type5B")]
    [InlineData("type35")]
    [InlineData("type43")]
    [InlineData("type78")]
    [InlineData("bossSplit")]
    [InlineData("bossPixels")]
    [InlineData("bossRandom")]
    [InlineData("bossScroll")]
    public void AChangedPortFailsTheStage5StageRunReplay(string mutation)
    {
        Skip.If(ShipCapture.Stage5() == null, "no captures/stage5-*/stage-33.csv");
        _moved = false;
        var r = Replay((replay, step) =>
        {
            var run = replay.Run;
            if (mutation == "script" && step == 1500) run.Scroll.StartRamp(run.Scroll.Bg1, 0);          // BG1 slows down: the script runs behind
            if (mutation == "debris" && step >= 1000 && !_moved && run.Enemies.PoolA.Slots.FirstOrDefault(e => e.Kind == 0x3A) is { } d) { d.X += 0x100; _moved = true; }   // a ported record moved once
            if (mutation == "ship" && step == 2000) run.Ship.Hit = 2;                               // the ship destroyed
            if (mutation == "section" && step == 800) run.SectionMode ^= 1;                            // $0600 changed
            if (mutation == "request" && step == 3000) run.Script.PaletteRequest = 7;                  // the palette request
            if (mutation == "bossSplit" && !_moved && run.SectionMode == 0x5B && run.Clock % 7 == 0) { run.HScroll.Quarter ^= 1; _moved = true; }          // the split line ($0602)
            if (mutation == "bossPixels" && !_moved && run.Enemies.PoolB.Slots[0].Kind == 0x5B && run.Enemies.PoolB.Slots[0].A == 2) { run.HScroll.SetPixels((ushort)(run.HScroll.Pixels + 1)); _moved = true; }   // $1E20 off by one in the fight
            if (mutation == "bossRandom" && !_moved && run.Enemies.PoolB.Slots[0].Kind == 0x5B && run.Enemies.PoolB.Slots[0].A == 2) { run.Enemies.Rng.Next(); _moved = true; }   // one random number too many
            if (mutation == "bossScroll" && !_moved && run.Enemies.PoolB.Slots[0].Kind == 0x5B && run.Enemies.PoolB.Slots[0].A == 4) { run.Scroll.Bg1.SetPosition((ushort)(run.Scroll.Bg1.Position + 1)); _moved = true; }   // BG1 off by one while the body sinks
            if (mutation.StartsWith("type") && step >= 100 && !_moved)   // one record of that type, once: a hit point byte flipped (it stays in the record)
            {
                int type = Convert.ToInt32(mutation[4..], 16);
                var pool = type is 0x44 or 0x3D or 0x3E or 0x3B or 0x40 or 0x38 or 0x06 or 0x24 or 0x41 or 0x42 or 0x35 or 0x43 ? run.Enemies.PoolA : run.Enemies.PoolB;
                if (pool.Slots.FirstOrDefault(e => e.Kind == type) is { } victim) { if (type == 0x24) victim.D ^= 1; else victim.Size ^= 0x40; _moved = true; }   // $24 has no hit points (the flame wall resets its box): a spare word instead
            }
        });
        Assert.NotEmpty(r.Failures);
    }
}
