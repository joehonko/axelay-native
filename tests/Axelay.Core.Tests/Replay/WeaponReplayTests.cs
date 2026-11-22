using Axelay.Core.Objects;
using Axelay.Core.Stage;

namespace Axelay.Core.Tests.Replay;

/// <summary>
/// The unlockable weapons (M6 step 6) against captures/weapons-* (log-stage.lua with AXELAY_LOADOUT and AXELAY_WEAPON_TEST: the
/// loadout written when the stage start loads the weapons' graphics; fire in pulses, the second fire every 40 frames, the next weapon
/// every 800): s2a/s2b stage 2 (side view) with weapons 5, 10, 9 and 11, 3, 6; s3a/s3b stage 3 (top view) with the same; s2c/s3c weapon 6 alone (no weapon changes: its bombs reach something and explode). Through
/// <see cref="ShipReplay"/> from the stage's setup: after every play step the mode, clock and input word, the ship record, timers and
/// slots, every player-object record (all 24 bytes; free ones free), the ship's and objects' sprites as one run in the capture's
/// buffer, every pool A/B record of a ported type, the score, and the random state at the ship and at the object loop. Skips
/// without the capture.
/// </summary>
public class WeaponReplayTests(Xunit.Abstractions.ITestOutputHelper output)
{
    private static List<OamEntry> Decode(byte[] bytes)
    {
        var list = new List<OamEntry>();
        for (int k = 0; k < 128; k++)
        {
            int high = bytes[512 + k / 4] >> (2 * (k % 4));
            list.Add(new OamEntry(bytes[k * 4] | (high & 1) << 8, bytes[k * 4 + 1], (ushort)(bytes[k * 4 + 2] | bytes[k * 4 + 3] << 8), (high & 2) != 0));
        }
        return list;
    }

    private static bool SpritesFound(SpriteList sprites, int shipStart, int end, byte[] buffer)
    {
        var original = Decode(buffer);
        int count = end - shipStart;
        for (int start = 0; start + count <= 128; start++)
        {
            var port = sprites.Resolve(start - shipStart).Skip(shipStart).Take(count);
            if (port.Select((e, j) => e == original[start + j]).All(b => b)) return true;
        }
        return false;
    }

    public sealed record Result(List<string> Failures, int Play, SortedDictionary<int, int> Kinds, int SpriteSteps, int SpritesFound);

    public static Result Replay(ShipCapture capture, Action<ShipReplay, int>? mutate = null)
    {
        var replay = new ShipReplay(capture);
        var run = replay.Run;
        var ship = run.Ship;
        var failures = new List<string>();
        void Fail(string m) { if (failures.Count < 15) failures.Add(m); }
        var kinds = new SortedDictionary<int, int>();
        int play = 0, spriteSteps = 0, spritesFound = 0;
        int setup = capture.SetupIndex;
        for (int i = setup + 1; i < capture.Steps.Count; i++)
        {
            var s = capture.Steps[i];
            mutate?.Invoke(replay, i - setup);
            replay.Step(i);
            var expect = (Mode: s.Word(0x32), Clock: s.Word(0xD6), Word: s.Word(0x0E70));
            var got = (Mode: (ushort)run.Mode, Clock: run.Clock, Word: (ushort)run.Input.Word);
            if (expect != got) Fail($"step at frame {s.Frame}:\n  original {expect}\n  port     {got}");
            if (s.Word(0x32) != 6) continue;
            play++;

            var rec = (Rec: $"{s.Byte(0x1000):X2} {s.Byte(0x1002):X2} {s.Byte(0x1005):X2} {s.Word(0x1006):X4} {s.Word(0x1008):X4} " +
                            $"{s.Word(0x100A):X4} {s.Word(0x100C):X4} {s.Word(0x100E):X4}",
                Slots: string.Join(" ", Enumerable.Range(0, 5).Select(k => s.Word(0x0330 + 2 * k).ToString("X2"))));
            var mine = (Rec: $"{ship.Type:X2} {(byte)ship.State:X2} {ship.Hit:X2} {ship.X:X4} {ship.Y:X4} {ship.Vx:X4} {ship.Vy:X4} {ship.Slot:X4}",
                Slots: string.Join(" ", Enumerable.Range(0, 5).Select(k => run.Weapons.Slots[k].ToString("X2"))));
            if (rec != mine) Fail($"ship at frame {s.Frame}:\n  original {rec}\n  port     {mine}");

            for (int slot = 0; slot < PlayerObjects.Count; slot++)
            {
                var port = run.Objects.Slots[slot];
                if (s.Objects.TryGetValue(slot + 1, out var original))
                {
                    int kind = original[0] | original[1] << 8;
                    kinds[kind] = kinds.GetValueOrDefault(kind) + 1;
                    if (!port.ToBytes().AsSpan().SequenceEqual(original))
                        Fail($"frame {s.Frame} slot {slot}:\n  original {Convert.ToHexString(original)}\n  port     {Convert.ToHexString(port.ToBytes())}");
                }
                else if (!port.IsFree) Fail($"frame {s.Frame} slot {slot}: free in the original, port {Convert.ToHexString(port.ToBytes())}");
            }
            if (run.PlayerSpriteCount > run.ShipSpriteStart && s.Sprites.Length >= 544)
            {
                spriteSteps++;
                if (SpritesFound(run.Sprites, run.ShipSpriteStart, run.PlayerSpriteCount, s.Sprites)) spritesFound++;
                else Fail($"frame {s.Frame}: the ship's and objects' sprites are not in the capture's buffer");
            }
            foreach (var (pool, isA) in new[] { (run.Enemies.PoolB, false), (run.Enemies.PoolA, true) })
                for (int slot = 0; slot < pool.Count; slot++)
                {
                    if (replay.Adopted.Contains((isA, slot))) continue;
                    var r = pool.Slots[slot];
                    bool live = s.Objects.TryGetValue(ShipReplay.RowIndex(pool, slot), out var original);
                    int type = live ? original![0] | original[1] << 8 : r.Kind;
                    if (!run.Enemies.IsPorted(pool, type, live ? original![0x0F] : r.A >> 8) && (r.IsFree || !run.Enemies.IsPorted(pool, r.Kind, r.A >> 8))) continue;
                    var bytes = r.ToBytes();
                    if (!live && !r.IsFree) Fail($"frame {s.Frame} {(isA ? "A" : "B")}{slot}: free in the original, port {Convert.ToHexString(bytes)}");
                    else if (live && !bytes.AsSpan().SequenceEqual(original))
                        Fail($"frame {s.Frame} {(isA ? "A" : "B")}{slot}:\n  original {Convert.ToHexString(original!)}\n  port     {Convert.ToHexString(bytes)}");
                }
            var expectScore = ShipReplay.CapturedScore(s);
            if (expectScore != run.Score.Value) Fail($"frame {s.Frame}: score original {expectScore}, port {run.Score.Value}");
        }
        failures.AddRange(replay.RandomMismatches.Take(5).Select(m => "random state at the object loop, " + m));
        failures.AddRange(replay.ShipRandomMismatches.Take(5).Select(m => "random state at the ship, " + m));
        return new Result(failures, play, kinds, spriteSteps, spritesFound);
    }

    /// <summary>The replay catches a changed field of a new weapon's object (mutation check): one step's first live record of the kind
    /// gets one field changed by one.</summary>
    [SkippableTheory]
    [InlineData("s2a", PlayerObjects.WindBeam)]
    [InlineData("s2a", PlayerObjects.Orb)]
    [InlineData("s3a", PlayerObjects.ClusterBomb)]
    [InlineData("s3b", PlayerObjects.Needle)]
    public void AChangedRecordIsCaught(string run, int kind)
    {
        var capture = ShipCapture.Weapons(run);
        Skip.If(capture == null, $"no captures/weapons-*/{run}");
        bool done = false;
        var r = Replay(capture!, (replay, step) =>
        {
            if (done || step < 1500) return;
            var record = replay.Run.Objects.Slots.FirstOrDefault(o => o.Kind == kind && (kind != PlayerObjects.Orb || (o.A == 0 && o.B >= 0x0C)));   // an orb that has circled a while (a new one may meet a wall at once)
            if (record == null) return;
            output.WriteLine($"step {step} slot {Array.IndexOf(replay.Run.Objects.Slots, record)} before {Convert.ToHexString(record.ToBytes())}");
            record.Vx++;
            done = true;
        });
        Assert.True(done, $"no ${kind:X2} record after step 1500");
        Assert.NotEmpty(r.Failures);
    }

    [SkippableTheory]
    [InlineData("s2a")]
    [InlineData("s2b")]
    [InlineData("s3a")]
    [InlineData("s3b")]
    [InlineData("s2c")]
    [InlineData("s3c")]
    public void TheWeaponsFollowTheCapture(string run)
    {
        var capture = ShipCapture.Weapons(run);
        Skip.If(capture == null, $"no captures/weapons-*/{run} (log-stage.lua with AXELAY_LOADOUT; see captures/weapons-20261117/run-all.sh)");
        var r = Replay(capture!);
        output.WriteLine($"{run}: {r.Play} play steps; sprites found on {r.SpritesFound} of {r.SpriteSteps}; player-object records by type: " +
                         string.Join(", ", r.Kinds.Where(k => k.Key < 0x20).Select(k => $"${k.Key:X2} {k.Value}")));
        Assert.True(r.Failures.Count == 0, string.Join("\n", r.Failures));
        Assert.True(r.Play > 4000, $"only {r.Play} play steps");
    }
}
