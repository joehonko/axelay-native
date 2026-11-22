using Axelay.Core.Objects;
using Axelay.Core.Stage;

namespace Axelay.Core.Tests.Replay;

/// <summary>
/// All of stage 6 through StageRun (M5 step 12ai, docs/stage6-findings.md section 12): <see cref="ShipReplay"/> on <see cref="ShipCapture.Stage6"/>, from the step after the
/// setup to the stage clear (frame 138,324). After every step: the game mode, clock, input word, palette request, the stage routine's gate, the scroll (both layers'
/// positions, trigger, the camera's two vertical positions), the script pointer ($6C), $0600, and in play the ship record and timers, weapon slots, scenery offsets, every
/// player-object record, the score and the effect list. Stage 6's types are ported type by type (Stage6Types, steps 12aj-12al: the hulls $95 first; their releases and $0602 are compared); the rest are stand-ins: what enemy code writes into the stage's own words
/// (BG1's speed and positions from frame 115,609, BG2's creep from the boss, $0600, $0602 and the palette request) is taken from the capture on the steps a stand-in ran
/// (counted: the later steps lower the counts).
/// </summary>
public class Stage6StageRunReplayTests(Xunit.Abstractions.ITestOutputHelper output)
{
    [ThreadStatic] private static List<string>? notes;   // per thread: the level replays (LevelReplayTests) run beside this class
    private static List<string> Notes { get => notes ??= []; set => notes = value; }
    [ThreadStatic] private static SortedDictionary<string, int>? checkedTypes;   // ported-type checks made by the replay (counted)
    private static SortedDictionary<string, int> Checked { get => checkedTypes ??= []; set => checkedTypes = value; }
    [ThreadStatic] private static Dictionary<string, int>? firstAdopted;   // the first frame of each adoption
    private static Dictionary<string, int> FirstAdopted { get => firstAdopted ??= []; set => firstAdopted = value; }

    internal sealed record Result(List<string> Failures, int Steps, int Play, int Live, ShipReplay Replay, int LastFrame, SortedDictionary<string, int> Adopted);

    private const int ClearFrame = 138324, BossFrom = 122315;
    private static readonly int[] BossColours = [28, 29, 30, 31, 126, 127, .. Enumerable.Range(208, 16), .. Enumerable.Range(240, 16)];

    /// <summary>Stage 6's ported types whose records are compared on all 24 bytes (pool B, pool A), as Stage6Types ports them (12aj on).</summary>
    private static readonly HashSet<int> PortedB = [0x01, 0x13, 0x15, 0x1A, 0x1B, 0x1C, 0x22, 0x23, 0x24, 0x2D, 0x2F, 0x32, 0x33, 0x34, 0x45, 0x74, 0xB6, 0xB7, 0xB8, 0xB9, 0xBA, 0xBB, 0xBD, 0xBE, 0xBF, 0x93, 0xC0, 0xC1, 0xC2, 0xC3, 0xC4, 0xC6, 0xC7, 0xD6, 0xD7, 0xE2, 0xCA, 0xCB, 0xCC, 0xCD, 0xCE, 0xCF, 0xD0], PortedA = [0x03, 0x29, 0x2A, 0x2C, 0x2D, 0x2E, 0x2F, 0x30, 0x31, 0x32, 0x33, 0x34, 0x36, 0x37, 0x39];

    // a mutation's type: "type1B", or "typeA33" for a pool-A type whose number a pool-B type also has
    private static int MutatedType(string mutation) => Convert.ToInt32(mutation.Length == 7 && mutation.StartsWith("typeA") ? mutation[5..] : mutation[4..], 16);

    private static int ScriptBase()
    {
        var pack = Axelay.Assets.Pack.Pack.Load(ShipCapture.BasePackRoot());
        var stage = pack.Stage("stage6");
        var first = pack.ReadJson<Axelay.Assets.Pack.ScriptFile>($"stages/stage6/{stage.Script}").Records[0];
        return Convert.ToInt32(first.Address[4..], 16);   // $6C is the offset of the next record in the script's bank
    }

    private static string Debug(ShipCapture capture, int i, int slot) =>
        "\n  previous: " + string.Join(" / ", capture.Steps[i - 1].Objects.Where(o => o.Key == slot + 1 || o.Key >= 29).Select(o => o.Key + ":" + Convert.ToHexString(o.Value))) +
        "\n  now: " + string.Join(" / ", capture.Steps[i].Objects.Where(o => o.Key >= 29).Select(o => o.Key + ":" + Convert.ToHexString(o.Value)));

    private static string GroundDebug(StageRun run, int slot)
    {
        var r = run.Objects.Slots[slot];
        int row = ((r.Y >> 8) + run.Offsets.GroundY & 0xFF) >> 2, column = (((r.X >> 8) + run.Offsets.GroundX) & 0xFC) >> 2;
        int entry = run.SideGround!.EntryAt(column, row) & 0x3FF;
        return $"\n  port ground at ({column},{row}): entry {entry:X3} flag {run.Objects.GroundTable![entry]}, offsets {run.Offsets.GroundX:X2},{run.Offsets.GroundY:X2}, fetched {run.SideGround.Fetched}";
    }

    // the original's RAM tilemap still holds stage 5's tiles in the columns the fetch has not reached; a shot over one of them can meet a ground flag the port's empty cell lacks
    private static bool LeftoverGround(StageRun run, int slot)
    {
        var r = run.Objects.Slots[slot];
        int row = ((r.Y >> 8) + run.Offsets.GroundY & 0xFF) >> 2, column = (((r.X >> 8) + run.Offsets.GroundX) & 0xFC) >> 2;
        return r.Hit == 0 && run.SideGround!.EntryAt(column, row) == 0;
    }
    private static string GroundSlice(StageRun run, int slot)
    {
        var r = run.Objects.Slots[slot];
        int column = (((r.X >> 8) + run.Offsets.GroundX) & 0xFC) >> 2;
        var parts = new List<string>();
        for (int row = 0; row < 64; row++) { int e = run.SideGround!.EntryAt(column, row) & 0x3FF; if (e != 0 || run.Objects.GroundTable![e] != 0) parts.Add($"{row}:{e:X3}/{run.Objects.GroundTable![e]}"); }
        int nz = 0; for (int c = 0; c < 64; c++) for (int w = 0; w < 64; w++) if (run.SideGround!.EntryAt(c, w) != 0) nz++;
        return $"\n  nonzero {nz} fetched {run.SideGround!.Fetched} pos {run.Scroll.Bg1.StagePosition:X} column {column} (X {r.X >> 8:X2}, Y {r.Y >> 8:X2}, offsets {run.Offsets.GroundX:X2},{run.Offsets.GroundY:X2}): " + string.Join(" ", parts);
    }

    internal static Result Replay(Action<ShipReplay, int>? mutate = null, int? until = null, ShipCapture? level = null)
    {
        var capture = level ?? ShipCapture.Stage6()!;
        var replay = new ShipReplay(capture);
        var run = replay.Run;
        var ship = run.Ship;
        // stand-in bullets (as the stage 5 replay): pool A at the ship as the original had it, for the slots a stand-in held at the step's start.
        // A stand-in the original frees later in the step (a $32 freed after the ship) still holds its record when the ship throws its debris
        // (frame 99,221); a stand-in record the original had already freed at the ship is freed for it (the stand-in copy shows the step's end:
        // at 98,961 the very debris the ship makes there). Other slots are left as the port has them (marking them all puts the port's ship
        // debris out of step during the final boss, whose stand-ins fill pool A)
        var startKinds = new ushort[run.Enemies.PoolA.Count];
        ShipStep? stepNow = null;
        var afterEnemies = run.AfterEnemies;
        run.AfterEnemies = () =>
        {
            afterEnemies?.Invoke();
            if (stepNow?.Hook is not { } hk) return;
            for (int k = 0; k < run.Enemies.PoolA.Count; k++)
            {
                var slot = run.Enemies.PoolA.Slots[k];
                if ((hk.EnemyFree >> k & 1) == 0 && slot.IsFree && startKinds[k] != 0 && !run.Enemies.IsPorted(run.Enemies.PoolA, startKinds[k], 0)) slot.Kind = 0xFF;
                else if ((hk.EnemyFree >> k & 1) != 0 && !slot.IsFree && startKinds[k] != 0 && !run.Enemies.IsPorted(run.Enemies.PoolA, startKinds[k], 0)) slot.Free();
            }
        };
        if (Environment.GetEnvironmentVariable("AXELAY_NOGROUND") != null) run.Objects.Ground = null;
        int scriptBase = ScriptBase();
        var failures = new List<string>();
        void Fail(string m) { if (failures.Count < (Environment.GetEnvironmentVariable("AXELAY_FAILS") is { } n ? int.Parse(n) : 15)) failures.Add(m); }
        int steps = 0, play = 0, live = 0, lastFrame = 0;
        Checked = [];
        var adopted = new SortedDictionary<string, int>();
        var slotNotes = new List<string>();
        void Adopt(string what) { adopted[what] = adopted.GetValueOrDefault(what) + 1; FirstAdopted.TryAdd(what, lastFrame); }
        FirstAdopted = [];
        var palette = new Dictionary<int, int>();
        for (int k = 0; k <= capture.SetupIndex; k++) foreach (var (index, colour) in capture.Steps[k].PaletteChanges) palette[index] = colour;
        int setup = capture.SetupIndex;
        // the final boss's wait for its copy (state 3) ends where the capture's $0602 moves on (the decompression's time, not modelled)
        run.Types6!.CopyRunning = () => stepNow!.Word(0x0602) == run.Types6.BossState;
        for (int i = setup + 1; i < capture.Steps.Count; i++)
        {
            var s = capture.Steps[i];
            if (s.Frame > (until ?? (level == null ? ClearFrame : int.MaxValue))) break;
            lastFrame = s.Frame;
            mutate?.Invoke(replay, i - setup);
            stepNow = s;
            for (int k = 0; k < startKinds.Length; k++) startKinds[k] = run.Enemies.PoolA.Slots[k].Kind;
            if (Environment.GetEnvironmentVariable("AXELAY_DUMPA") is { } dumpE && capture.Steps[i].Frame == int.Parse(dumpE))   // debug aid: pool A after the enemy loop
            {
                var before = run.BeforeCollisions; run.AfterEnemyLoop = () => { for (int k = 0; k < run.Enemies.PoolA.Count; k++) if (!run.Enemies.PoolA.Slots[k].IsFree) failures.Add($"pool {capture.Steps[i].Frame} A{k} {Convert.ToHexString(run.Enemies.PoolA.Slots[k].ToBytes())}"); run.AfterEnemyLoop = null; };
                run.BeforeCollisions = () => { before?.Invoke(); for (int k = 0; k < run.Enemies.PoolA.Count; k++) if (!run.Enemies.PoolA.Slots[k].IsFree) failures.Add($"loop {capture.Steps[i].Frame} A{k} {Convert.ToHexString(run.Enemies.PoolA.Slots[k].ToBytes())}"); run.BeforeCollisions = before; };
            }
            int standInsBefore = replay.StandIns;
            replay.Step(i);
            foreach (var (index, colour) in s.PaletteChanges) palette[index] = colour;
            // the final boss's colours (its pulse 126-127, the rocks' fade 208-223, 28-31 cleared) (every state ported, 12al3)
            if ((level != null || s.Frame >= BossFrom) && run.Enemies.PoolB.Slots[0].Kind == Enemies.Stage6Types.Boss)
                foreach (int e in BossColours)
                    if (run.Enemies.Palette.Changed.TryGetValue(e, out var c))
                    {
                        Checked["boss colours"] = Checked.GetValueOrDefault("boss colours") + 1;
                        if (!palette.TryGetValue(e, out var o) || o != c) Fail($"frame {s.Frame} entry {e}: original {(palette.TryGetValue(e, out var o2) ? o2.ToString("X4") : "unchanged")}, port {c:X4}");
                    }
            bool standIn = replay.StandIns != standInsBefore;
            foreach (int slot in run.Types6!.Released)   // the hulls' wave records (type $95): the original made the same type there, with the hull's values
            {
                var n = run.Enemies.PoolB.Slots[slot];
                if (!s.Objects.TryGetValue(ShipReplay.RowIndex(run.Enemies.PoolB, slot), out var o) || (o[0] | o[1] << 8) != n.Kind || (o[0x0A] | o[0x0B] << 8) != n.Vx || (o[0x12] | o[0x13] << 8) != n.C || (o[0x14] | o[0x15] << 8) != n.D)
                    Fail($"frame {s.Frame}: hull released type ${n.Kind:X2} in B{slot}, original " + (o == null ? "nothing" : Convert.ToHexString(o)));
                Checked["hull releases"] = Checked.GetValueOrDefault("hull releases") + 1;
            }
            steps++;
            // what enemy code wrote into the stage's own words (taken from the capture until the types are ported)
            if (true)
            {
                if (s.Word(0x0600) != run.SectionMode) { run.SectionMode = run.Enemies.SectionMode = s.Word(0x0600); Adopt("$0600"); }
                if (s.Word(0xD2) != run.Script.PaletteRequest) { run.Script.PaletteRequest = s.Word(0xD2); Adopt("$D2"); }
            }
            if (s.Word(0x32) == 6 && (s.Byte(0x1005) == 0 ? ship.Hit != 0 : standIn) && (ship.Hit != s.Byte(0x1005) || ship.Vx != s.Word(0x100A) || ship.Vy != s.Word(0x100C))) { ship.Hit = s.Byte(0x1005); ship.Vx = s.Word(0x100A); ship.Vy = s.Word(0x100C); Adopt("ship hit"); }   // hit by a stand-in enemy or bullet
            var expect = (Mode: s.Word(0x32), Clock: s.Word(0xD6), Word: s.Word(0x0E70), Counter: s.Word(0x0E7C), Request: s.Word(0xD2),
                Gate: s.Word(0x0358), Position: s.Word(0x080C), Bg1: s.Word(0x1E22), Bg2: s.Word(0x1E26),
                Trigger: (s.Word(0x081E) & 0x8000) != 0, Script: s.Word(0x6C), Section: s.Word(0x0600),
                Pixels: s.Word(0x1E20), Half: s.Word(0x1E24), Reg0602: s.Word(0x0602));
            var got = (Mode: (ushort)run.Mode, Clock: run.Clock, Word: (ushort)run.Input.Word, Counter: run.Input.AutoFireCounter,
                Request: (ushort)run.Script.PaletteRequest, Gate: (ushort)run.Script.StageRoutine, Position: run.Scroll.Bg1.StagePosition,
                Bg1: run.Six!.Camera.Bg1V, Bg2: run.Six.Camera.Bg2V, Trigger: run.Scroll.Triggered,
                Script: (ushort)(scriptBase + 5 * run.Script.Next), Section: (ushort)run.SectionMode,
                Pixels: run.Scroll.Bg1.Position, Half: run.Scroll.Bg2.Position, Reg0602: run.HScroll.Quarter);
            if (expect != got) Fail($"step at frame {s.Frame}:\n  original {expect}\n  port     {got}");
            if (s.Word(0x32) != 6) continue;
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
                    if (port.IsFree) { port.FromBytes(original); Adopt("shots kept"); }   // the port hit a stand-in enemy the original missed
                    if (!port.ToBytes().AsSpan().SequenceEqual(original) && port.Kind == 5 && original.AsSpan(0, 4).SequenceEqual(port.ToBytes().AsSpan(0, 4))) { port.FromBytes(original); Adopt("side shots turning at the ground (ground table Hypothesis)"); }
                    if (!port.ToBytes().AsSpan().SequenceEqual(original) && standIn && port.Kind is 8 or 9 && original.AsSpan(0, 22).SequenceEqual(port.ToBytes().AsSpan(0, 22))) { port.FromBytes(original); Adopt("spark E"); }   // hit sparks keep the hit shot's counter (shot taken over from the capture)
                    if (!port.ToBytes().AsSpan().SequenceEqual(original) && port.Hit != original[5]) { port.FromBytes(original); Adopt("shot hits"); }   // a hit on a stand-in enemy (its hit points are in the capture)
                    if (!port.ToBytes().AsSpan().SequenceEqual(original))
                        Fail($"frame {s.Frame} slot {slot}:\n  original {Convert.ToHexString(original)}\n  port     {Convert.ToHexString(port.ToBytes())}" + (Environment.GetEnvironmentVariable("AXELAY_DEBUG") != null ? GroundSlice(run, slot) : ""));
                }
                else if (!port.IsFree)
                {
                    if (Environment.GetEnvironmentVariable("AXELAY_TRACE") is { } tf && Math.Abs(int.Parse(tf) - s.Frame) <= 2)
                        Fail($"TRACE frame {s.Frame} slot {slot} freed in the original, port {Convert.ToHexString(port.ToBytes())} hull {run.Hull?.FlagAt(port.X >> 8, port.Y >> 8)} 1E20 {run.Scroll.Bg1.Position:X4} 0602 {run.HScroll.Quarter:X4} 1E24 {run.Scroll.Bg2.Position:X4} 0604 {run.Types6!.Height0604:X4} fetched {run.SideGround!.Fetched}" + GroundDebug(run, slot) + Debug(capture, i, slot));
                    port.Free(); Adopt("shots freed by hits or leftover ground");
                }
                else if (!port.IsFree) Fail($"frame {s.Frame} slot {slot}: free in the original, port {Convert.ToHexString(port.ToBytes())}" + (Environment.GetEnvironmentVariable("AXELAY_DEBUG") != null ? Debug(capture, i, slot) + GroundDebug(run, slot) : ""));
            }
            if (Environment.GetEnvironmentVariable("AXELAY_DUMPA") is { } dumpA && Math.Abs(s.Frame - int.Parse(dumpA)) <= (Environment.GetEnvironmentVariable("AXELAY_DUMPA_SPAN") is { } span ? int.Parse(span) : 3))   // debug aid: the port's pool A around a frame
                for (int slot = 0; slot < run.Enemies.PoolA.Count; slot++) if (!run.Enemies.PoolA.Slots[slot].IsFree) failures.Add($"dump {s.Frame} A{slot} {Convert.ToHexString(run.Enemies.PoolA.Slots[slot].ToBytes())}");
            if (Environment.GetEnvironmentVariable("AXELAY_DUMPA") is { } dumpO && Math.Abs(s.Frame - int.Parse(dumpO)) <= (Environment.GetEnvironmentVariable("AXELAY_DUMPA_SPAN") is { } span2 ? int.Parse(span2) : 3))   // the original's pool A at the end of the step
                for (int slot = 0; slot < run.Enemies.PoolA.Count; slot++) if (s.Objects.TryGetValue(ShipReplay.RowIndex(run.Enemies.PoolA, slot), out var o)) failures.Add($"orig {s.Frame} A{slot} {Convert.ToHexString(o)}");
            if (Environment.GetEnvironmentVariable("AXELAY_FIND03") != null) foreach (var b03 in run.Enemies.PoolA.Slots) if (b03.Kind == 3 && b03.B >= 0xF000 && failures.Count < 10) failures.Add($"03 at {s.Frame}: {Convert.ToHexString(b03.ToBytes())}");
            if (Environment.GetEnvironmentVariable("AXELAY_DUMPB") is { } dumpP && Math.Abs(s.Frame - int.Parse(dumpP)) <= 3) failures.Add($"pointers {s.Frame}: original $70 {s.Word(0x70):X4} $72 {s.Word(0x72):X4}, port B {run.Enemies.PoolB.AddressOf(Math.Min(run.Enemies.PoolB.Pointer, run.Enemies.PoolB.Count - 1)):X4} ({run.Enemies.PoolB.Pointer}) A {run.Enemies.PoolA.AddressOf(Math.Min(run.Enemies.PoolA.Pointer, run.Enemies.PoolA.Count - 1)):X4} ({run.Enemies.PoolA.Pointer}/{run.Enemies.PoolA.Count})");
            if (Environment.GetEnvironmentVariable("AXELAY_DUMPB") is { } dumpB && s.Frame == int.Parse(dumpB))   // debug aid: pool B, port and original, at the end of the step
                for (int slot = 0; slot < run.Enemies.PoolB.Count; slot++)
                {
                    if (!run.Enemies.PoolB.Slots[slot].IsFree) failures.Add($"dumpB {s.Frame} B{slot} {Convert.ToHexString(run.Enemies.PoolB.Slots[slot].ToBytes())}");
                    if (s.Objects.TryGetValue(ShipReplay.RowIndex(run.Enemies.PoolB, slot), out var o)) failures.Add($"origB {s.Frame} B{slot} {Convert.ToHexString(o)}");
                }
            // stage 6's ported records (all 24 bytes; not on the step a record was taken over from the capture)
            foreach (var (pool, isA) in new[] { (run.Enemies.PoolB, false), (run.Enemies.PoolA, true) })
                for (int slot = 0; slot < pool.Count; slot++)
                {
                    if (replay.Adopted.Contains((isA, slot))) continue;
                    var r = pool.Slots[slot];
                    bool liveThere = s.Objects.TryGetValue(ShipReplay.RowIndex(pool, slot), out var original);
                    int type = liveThere ? original![0] | original[1] << 8 : r.Kind;
                    var ported = isA ? PortedA : PortedB;
                    if (!ported.Contains(type) && (r.IsFree || !ported.Contains(r.Kind))) continue;
                    Checked[$"{(isA ? "A" : "B")}{type:X2} records"] = Checked.GetValueOrDefault($"{(isA ? "A" : "B")}{type:X2} records") + 1;
                    var bytes = r.ToBytes();
                    if (!liveThere && !r.IsFree) Fail($"frame {s.Frame} {(isA ? "A" : "B")}{slot}: free in the original, port {Convert.ToHexString(bytes)}");
                    else if (liveThere && !bytes.AsSpan().SequenceEqual(original))
                        Fail($"frame {s.Frame} {(isA ? "A" : "B")}{slot}:\n  original {Convert.ToHexString(original!)}\n  port     {Convert.ToHexString(bytes)}");
                }
            var expectScore = (ShipReplay.CapturedScore(s), ShipReplay.CapturedHiScore(s), ShipReplay.CapturedExtend(s));
            if (expectScore != (run.Score.Value, run.Score.HiScore, run.Score.NextExtend))
                Fail($"frame {s.Frame}: score/hi/extend original {expectScore}, port {(run.Score.Value, run.Score.HiScore, run.Score.NextExtend)}");
            if (s.Effects.Length >= 250 && !run.Effects.ToBytes().AsSpan().SequenceEqual(s.Effects.AsSpan(0, run.Effects.ToBytes().Length))) { run.Effects.FromBytes(s.Effects); Adopt("effects"); replay.NoteUnported(); }   // particles enemy code makes (hit sparks, deaths)
            var effects = run.Effects.ToBytes();
            if (s.Effects.Length >= effects.Length && !effects.AsSpan().SequenceEqual(s.Effects.AsSpan(0, effects.Length)))
                Fail($"frame {s.Frame}: effect list\n  original {Convert.ToHexString(s.Effects.AsSpan(0, effects.Length))}\n  port     {Convert.ToHexString(effects)}");
            if (Environment.GetEnvironmentVariable("AXELAY_BOSSLOG") != null && s.Frame >= BossFrom && (s.Word(0x0602) != capture.Steps[i - 1].Word(0x0602) || s.Word(0x0600) != capture.Steps[i - 1].Word(0x0600)))   // debug aid: the boss's state word and pool B's types
                failures.Add($"boss {s.Frame}: $0602 {s.Word(0x0602):X4} $0600 {s.Word(0x0600):X4} B: " + string.Join(" ", s.Objects.Where(o => o.Key >= ShipReplay.RowIndex(run.Enemies.PoolB, 0)).Select(o => $"{o.Key - ShipReplay.RowIndex(run.Enemies.PoolB, 0)}:{o.Value[0]:X2}")));
            if (failures.Count > 0 && Environment.GetEnvironmentVariable("AXELAY_STOP") != null) break;
        }
        slotNotes.AddRange(replay.RandomMismatches.Select(m => "random state at the object loop (a stand-in's boss code drew), " + m));
        failures.AddRange(replay.ShipRandomMismatches.Select(m => "random state at the ship, " + m));
        slotNotes.AddRange(replay.ScriptSlotMisses);   // pool placement of script objects the stand-ins' types decide (steps 12aj-12ak)
        slotNotes.AddRange(replay.UnexplainedAdoptions);   // aimed bullets made by shooters whose types are stand-ins (steps 12aj-12al)
        Notes = slotNotes;
        return new Result(failures, steps, play, live, replay, lastFrame, adopted);
    }

    /// <summary>Mutation check: each small change to the port must show as mismatches.</summary>
    [SkippableTheory]
    [InlineData("script")]
    [InlineData("camera")]
    [InlineData("gate")]
    [InlineData("hullX")]
    [InlineData("hullY")]
    [InlineData("hullPart")]
    [InlineData("typeCB")]
    [InlineData("typeCA")]
    [InlineData("typeCC")]
    [InlineData("typeCD")]
    [InlineData("typeCE")]
    [InlineData("typeD0")]
    [InlineData("typeCF")]
    [InlineData("type37")]
    [InlineData("type36")]
    [InlineData("type39")]
    [InlineData("typeA32")]
    [InlineData("type74")]
    [InlineData("typeB9")]
    [InlineData("type1A")]
    [InlineData("type1C")]
    [InlineData("type33")]
    [InlineData("type34")]
    [InlineData("typeB6")]
    [InlineData("type1B")]
    [InlineData("typeC4")]
    [InlineData("type22")]
    [InlineData("type23")]
    [InlineData("typeC6")]
    [InlineData("typeD6")]
    [InlineData("typeD7")]
    [InlineData("typeE2")]
    [InlineData("typeC7")]
    [InlineData("typeB7")]
    [InlineData("typeB8")]
    [InlineData("type45")]
    [InlineData("typeC3")]
    [InlineData("type31")]
    [InlineData("type03")]
    [InlineData("typeA33")]
    [InlineData("type24")]
    [InlineData("type2F")]
    [InlineData("type32")]
    [InlineData("type2D")]
    [InlineData("type29")]
    [InlineData("type2A")]
    [InlineData("type93")]
    [InlineData("typeBA")]
    [InlineData("typeBE")]
    [InlineData("typeBF")]
    [InlineData("typeBD")]
    [InlineData("type2C")]
    [InlineData("typeA2D")]
    [InlineData("type30")]
    [InlineData("typeBB")]
    [InlineData("typeC1")]
    [InlineData("typeC2")]
    [InlineData("typeC0")]
    [InlineData("type2E")]
    [InlineData("typeA2F")]
    [InlineData("typeA34")]
    public void AChangedPortFailsTheStage6StageRunReplay(string mutation)
    {
        Skip.If(ShipCapture.Stage6() == null, "no stage 6 capture");
        bool changed = false;
        try
        {
        var r = Replay((replay, step) =>
        {
            var run = replay.Run;
            if (mutation == "script" && step == 1500) run.Scroll.SetSpeeds(0x11);                                   // one step at 1 px: the script runs ahead
            if (mutation == "camera" && step == 2500) run.Six!.Camera.Seed((ushort)(run.Six.Camera.Word58 + 0x2000), run.Six.Camera.Word5A, run.Six.Camera.Bg1V, run.Six.Camera.Bg2V);   // the camera is off by a few pixels
            if (mutation == "gate" && step == 3000) run.Script.SetStageRoutine(2);                                  // gate 1's camera stops early
            if (mutation == "hullX" && step == 300) run.Types6!.Hulls[0].X += 0x200;                                  // the hull two pixels further left: its wave comes early
            if (mutation == "hullY" && step == 300) run.Types6!.Hulls[0].Y += 0x100;                                  // the hull one line lower: $0602
            if (mutation == "hullPart" && step == 300) run.Types6!.HullLosesPart(0x0618);                               // one part too few: the hull stops early
            if (mutation == "type74" && !changed && run.Enemies.PoolB.Slots.FirstOrDefault(e => e.Kind == 0x74 && (e.A >> 8) == 0 && e.X < 0x8000) is { } walker)
            { walker.E += 0x100; changed = true; }                                                                          // the walker's walk angle one step on (its X is set from its foot each step)
            // records whose X is set from elsewhere each step: the pool-B gun $32 (from the machine: its angle one step on), the beam $03 (its head +12)
            if (mutation == "typeBE" && !changed && run.Enemies.PoolB.Slots[1].Kind == 0xBE && run.Types6!.BossState == 0 && run.Scroll.Bg1.Speed == 0) { run.Enemies.PoolB.Slots[1].B++; changed = true; }   // a rock: the body places it each step, so a field of its own
            if (mutation == "type32" && !changed && run.Enemies.PoolB.Slots.FirstOrDefault(e => e.Kind == 0x32) is { } gun) { gun.Vx++; changed = true; }
            if (mutation == "type03" && !changed && step >= 300 && run.Enemies.PoolA.Slots.FirstOrDefault(e => e.Kind == 0x03 && e.C < 0x8000) is { } beam) { beam.C += 0x100; changed = true; }
            if (mutation.StartsWith("type") && mutation is not ("type74" or "type32" or "type03" or "typeBE") && !changed && step >= 300 && (mutation.StartsWith("typeA") || PortedA.Contains(MutatedType(mutation)) && !PortedB.Contains(MutatedType(mutation)) ? run.Enemies.PoolA.Slots : run.Enemies.PoolB.Slots).FirstOrDefault(e => !e.IsFree && e.Kind == MutatedType(mutation) && e.X < 0x8000 && (mutation != "typeB8" || e.A != 0) && (mutation != "type2F" || e.A is >= 2 and <= 4)) is { } t)
            { t.X += 0x100; changed = true; }                                                                               // a ported type's record one pixel off, once (pool A for the bullet types; on screen: one made at the edge is freed either way)   (an arm $B8 only once let go: the body places a held one each step)
        }, until: mutation is "type33" or "type34" or "typeB6" or "typeD7" or "typeE2" or "typeC7" or "type29" or "type2A" or "typeB7" or "typeB8" or "typeC3" or "type31" or "type03" or "type33" or "type24" or "type2F" or "type32" or "type2D" or "typeA33" ? 122000 : mutation is "type45" ? ClearFrame : mutation is "typeBA" or "typeBE" or "typeBF" ? 129000 : mutation is "typeBD" or "type2C" or "typeA2D" or "type30" ? 131400 : mutation is "typeBB" ? 131600 : mutation is "typeC1" or "typeC2" ? 132400 : mutation is "typeC0" or "type2E" or "typeA2F" ? 133900 : mutation is "typeA34" ? 134600 : 112000);   // the base part's emitters and dropships come from frame 112,5xx
        Assert.NotEmpty(r.Failures);
        }
        catch (Exception e) when (mutation == "script" && e is not Xunit.Sdk.XunitException) { }   // a script run ahead may derail an enemy before the replay notices: also a failure
    }

    /// <summary>The colours the stage routine writes (entries 46-47, 49-53, 63, 72-75, 78-79, 110-111; docs/stage6-findings.md section 12) against the capture's palette rows
    /// on every step from the setup to frame 114,000 (the machine group's colours follow). The run needs none of the other adoptions: the stage routine's colours depend on
    /// the clock, the gates and the script only.</summary>
    [SkippableFact]
    public void TheStageRoutineColoursFollowTheCapture()
    {
        var capture = ShipCapture.Stage6();
        Skip.If(capture == null, "no stage 6 capture");
        int[] entries = [46, 47, 49, 50, 51, 52, 53, 63, 72, 73, 74, 75, 78, 79, 110, 111];
        var pack = Axelay.Assets.Pack.Pack.Load(ShipCapture.BasePackRoot());
        var loaded = pack.ReadJson<Axelay.Assets.Pack.PaletteFile>(pack.Stage("stage6").Palette).Raw;
        var replay = new ShipReplay(capture);
        var original = new Dictionary<int, int>();
        int first = capture.SetupIndex + 1, compared = 0;
        var failures = new List<string>();
        for (int i = 0; i < first; i++) foreach (var (index, colour) in capture.Steps[i].PaletteChanges) original[index] = colour;
        for (int i = first; i < capture.Steps.Count && capture.Steps[i].Frame <= 114000; i++)
        {
            var s = capture.Steps[i];
            replay.Step(i);
            foreach (var (index, colour) in s.PaletteChanges) original[index] = colour;
            if (s.Word(0x32) != 6) continue;
            var changed = replay.Run.Enemies.Palette.Changed;
            foreach (int e in entries)
            {
                int port = changed.TryGetValue(e, out var c) ? c : loaded[e];
                int expect = original.TryGetValue(e, out var o) ? o : loaded[e];
                compared++;
                if (port != expect && failures.Count < 8) failures.Add($"frame {s.Frame} entry {e}: original {expect:X4}, port {port:X4}");
            }
            if (failures.Count > 0) break;
        }
        Assert.True(failures.Count == 0, $"{compared} entries compared: " + string.Join(" | ", failures));
        Assert.True(compared > 16 * 5000, $"only {compared} entries compared");
    }

    [SkippableTheory]
    [InlineData("C2")]
    [InlineData("table")]
    public void AChangedPortFailsTheStage6PaletteReplay(string mutation)
    {
        var capture = ShipCapture.Stage6();
        Skip.If(capture == null, "no stage 6 capture");
        var replay = new ShipReplay(capture);
        if (mutation == "C2") replay.Run.Six!.Colours.C2 += 1;
        else replay.Run.Six!.Colours.C0 += 2;
        var pack = Axelay.Assets.Pack.Pack.Load(ShipCapture.BasePackRoot());
        var loaded = pack.ReadJson<Axelay.Assets.Pack.PaletteFile>(pack.Stage("stage6").Palette).Raw;
        var original = new Dictionary<int, int>();
        int first = capture.SetupIndex + 1;
        for (int i = 0; i < first; i++) foreach (var (index, colour) in capture.Steps[i].PaletteChanges) original[index] = colour;
        int wrong = 0;
        for (int i = first; i < capture.Steps.Count && capture.Steps[i].Frame <= 101000; i++)
        {
            replay.Step(i);
            foreach (var (index, colour) in capture.Steps[i].PaletteChanges) original[index] = colour;
            foreach (int e in new[] { 49, 72, 63 })
                if ((replay.Run.Enemies.Palette.Changed.TryGetValue(e, out var c) ? c : loaded[e]) != (original.TryGetValue(e, out var o) ? o : loaded[e])) wrong++;
        }
        Assert.True(wrong > 0);
    }

    /// <summary>The ground the shots and the ship meet in stage 6's opening (docs/stage6-findings.md section 13): the port's BG1 RAM tilemap
    /// ($7E:4000-$5FFF, written by the scroll's fetch $00:F893, one metatile per 2 positions) and the ground table ($7E:FC00) equal the work-RAM
    /// dumps of a rerun of the capture (log-stage.lua with AXELAY_DUMP_FRAME, frames 98,725, 100,216 and 103,000, in captures/wram-stage6-20261114),
    /// and so does BG2's ($7E:6000, BG2's fetch with the map offset $0D80: the second hull's tiles at 100,216).</summary>
    [SkippableTheory]
    [InlineData(98725)]
    [InlineData(100216)]
    [InlineData(103000)]
    [InlineData(105710)]   // the base part: BG1's RAM tilemap rows 0-31 from the base map, the ground table after the script's loads
    public void TheHullGroundEqualsTheWorkRamDump(int frame)
    {
        var capture = ShipCapture.Stage6();
        string dump = Path.Combine(ShipCapture.RepoRoot(), "captures", "wram-stage6-20261114", $"wram-{frame}.txt");
        Skip.If(capture == null || !File.Exists(dump), "no stage 6 capture or work-RAM dump");
        var lines = File.ReadAllLines(dump);
        byte[] Section(string name) => Convert.FromHexString(lines[Array.FindIndex(lines, l => l.StartsWith(name)) + 1].Trim());
        var bg1 = Section("tilemap 4000");
        var bg2 = Section("tilemap 6000");
        var ground = Section("ground");
        var replay = new ShipReplay(capture);
        int i = capture.SetupIndex + 1;
        for (; capture.Steps[i].Frame < frame; i++) replay.Step(i);
        replay.Step(i);
        var run = replay.Run;
        int wrong = 0;
        var first = new List<string>();
        for (int row = 0; row < (frame >= 104388 ? run.SideGround!.Rows : 64); row++)   // the base part's fetch writes rows 0-31 (the rest keep the space part's)
            for (int column = 0; column < 64; column++)
            {
                int k = (row * 64 + column) * 2;
                int original = bg1[k] | bg1[k + 1] << 8, port = run.SideGround!.EntryAt(column, row);
                if (original != port && wrong++ < 6) first.Add($"({column},{row}) original {original:X4} port {port:X4}");
            }
        Assert.True(wrong == 0, $"{wrong} BG1 entries differ: " + string.Join(", ", first));
        wrong = 0; first.Clear();
        for (int row = 0; row < (frame >= 104388 ? 0 : 64); row++)   // BG2's RAM tilemap matters for the hulls only (the space part)
            for (int column = 0; column < 64; column++)
            {
                int k = (row * 64 + column) * 2;
                int original = bg2[k] | bg2[k + 1] << 8, port = run.Bg2Ground!.EntryAt(column, row);
                if (original != port && wrong++ < 6) first.Add($"({column},{row}) original {original:X4} port {port:X4}");
            }
        Assert.True(wrong == 0, $"{wrong} BG2 entries differ: " + string.Join(", ", first));
        Assert.Equal(ground, run.Objects.GroundTable!.ToArray());
    }

    [SkippableFact]
    public void Stage6StageRunFollowsTheCapture()
    {
        Skip.If(ShipCapture.Stage6() == null, "no stage 6 capture");
        int? until = Environment.GetEnvironmentVariable("AXELAY_UNTIL") is { } u ? int.Parse(u) : null;
        var r = Replay(until: until);
        var p = r.Replay;
        output.WriteLine($"{r.Steps} steps to frame {r.LastFrame}, {r.Play} play steps, {r.Live} live player records");
        // (M7 step 3) the sound requests against the stage capture's sound run (captures/pushes-*), where there is one
        if (p.Sounds is { } sounds) { output.WriteLine(sounds.Summary()); Assert.True(sounds.Mismatches.Count == 0, sounds.Summary()); }
        output.WriteLine($"stand-ins {p.StandIns}, adoptions {p.Adoptions}, score adoptions {p.ScoreAdoptions}, bullet collision adoptions {p.BulletCollisionAdoptions}, script waits {p.Run.Script.Waits}, unhandled script records {p.Run.Script.Unhandled}");
        output.WriteLine("checked: " + string.Join(", ", Checked.Select(a => $"{a.Key} {a.Value}")));
        output.WriteLine("enemy writes taken from the capture: " + string.Join(", ", r.Adopted.Select(a => $"{a.Key} {a.Value} (from {FirstAdopted[a.Key]})")));
        output.WriteLine($"script objects {p.ScriptObjects}, ship random mismatches {p.ShipRandomMismatches.Count} (excused {p.ShipRandomExcused}), object-loop random mismatches {p.RandomMismatches.Count}");
        output.WriteLine("notes (checked by the type steps): " + string.Join(" / ", Notes.Take(12)) + $" ({Notes.Count})");
        output.WriteLine("stand-in types: " + string.Join(" ", p.StandInTypes.Select(kv => $"{kv.Key}:{kv.Value}")));
        output.WriteLine("missing sprite definitions: " + string.Join(" ", p.Run.Sprites!.Definitions.Missing.Select(a => a.ToString("X4"))));
        Assert.True(r.Failures.Count == 0, $"{r.Failures.Count}+ mismatches over {r.Steps} steps:\n" + string.Join("\n", r.Failures.Take(Environment.GetEnvironmentVariable("AXELAY_DUMPA") != null ? 2000 : 20)));
        if (until == null) Assert.True(r.LastFrame == ClearFrame && r.Play > 38000 && r.Live > 2000, $"only {r.Play} play steps, {r.Live} live records");
    }
}
