using Axelay.Core.Objects;
using Axelay.Core.Stage;

namespace Axelay.Core.Tests.Replay;

/// <summary>
/// All of stage 4 through StageRun (M5 step 12o, docs/stage4-findings.md section 10): <see cref="ShipReplay"/> on
/// <see cref="ShipCapture.Stage4"/>, from the step after the setup to the stage clear (frame 81,540).
/// After every step: the game mode, clock, input word, palette request, the per-stage routine's gate, the scroll (positions, trigger,
/// sideways and vertical positions), the script pointer ($6C), $0600; in play also the ship record and timers, weapon slots, scenery
/// offsets, every player-object record, the ported enemy records, the score and the effect list, the records the script made where
/// </summary>
public class Stage4StageRunReplayTests(Xunit.Abstractions.ITestOutputHelper output)
{
    internal sealed record Result(List<string> Failures, int Steps, int Play, int Live, ShipReplay Replay, SortedDictionary<int, int> Compared, int LastFrame);



    private const int BossFrom = 75598, ClearFrame = 81540;


    private static int tilemapCells, tilemapBad, bossTiles;

    // BG1's tilemap in the video-memory dumps (word 0, 64x64: four 32x32 screens) against the port's RAM tilemap, the ground checks' data.
    // The tile columns around the scroll's fetch edge are not compared (the RAM copy runs ahead of the video memory).
    private static void CheckTilemap(StageRun run, Dictionary<int, (ushort Entry, int Edge)> written, ref int cells, ref int bad, Action<string> fail, int frame, string path)
    {
        var vram = File.ReadAllBytes(path);
        int edgeNow = FetchEdge(run), edge = edgeNow & 63;
        var first = new List<string>();
        var columnsBad = new HashSet<int>();
        for (int row = 0; row < 64; row++)
            for (int column = 0; column < 64; column++)
            {
                if (((column - edge + 12) & 63) < 20) continue;
                int word = (column & 31) + (row & 31) * 32 + (column >= 32 ? 0x400 : 0) + (row >= 32 ? 0x800 : 0);
                int original = (vram[word * 2] | vram[word * 2 + 1] << 8) & 0x3FF;
                int port = run.SideGround!.EntryAt(column, row) & 0x3FF;
                // $58's tiles: in video memory until the scroll's fetch passes their column again
                if (written.TryGetValue(word, out var w) && ((column - w.Edge) & 63) >= edgeNow - w.Edge) port = w.Entry & 0x3FF;
                cells++;
                if (port != original) { bad++; columnsBad.Add(column); if (first.Count < 12) first.Add($"({column},{row}) port {port:X3} orig {original:X3}"); }
            }
        if (first.Count > 0) fail($"tilemap at frame {frame}: {bad} differ so far, edge {edge}, fetched {run.SideGround!.Fetched}; columns {string.Join(" ", columnsBad.Order())}: {string.Join("; ", first.Take(4))}");
    }

    // the whole of BG1's video memory the picture shows (StageRun.Bg1Video) against a dump, without the columns being streamed in
    private static void CheckVideo(StageRun run, Action<string> fail, int frame, string path)
    {
        var vram = File.ReadAllBytes(path);
        int edge = FetchEdge(run) & 63, bad = 0;
        var first = new List<string>();
        for (int row = 0; row < 64; row++)
            for (int column = 0; column < 64; column++)
            {
                if (frame < BossFrom && ((column - edge + 12) & 63) < 20) continue;
                if (frame is >= BossFrom and < 76000) continue;   // the boss's picture is being loaded (the dump of 75,600, section 14)
                int word = (column & 31) + (row & 31) * 32 + (column >= 32 ? 0x400 : 0) + (row >= 32 ? 0x800 : 0);
                int original = vram[word * 2] | vram[word * 2 + 1] << 8, port = run.Bg1Video!.EntryAt(column, row);
                videoCells++;
                if (original != port && (original & 0x3FF | port & 0x3FF) != 0) { bad++; videoBad++; if (first.Count < 4) first.Add($"({column},{row}) port {port:X4} orig {original:X4}"); }
            }
        if (bad > 0) videoReport.Add($"{frame}: {bad} differ: {string.Join("; ", first)}");
    }

    [ThreadStatic] private static int videoCells, videoBad;   // per thread (level replays run beside)
    [ThreadStatic] private static List<string>? videoReportList;
    private static List<string> videoReport => videoReportList ??= [];

    private static int FetchEdge(StageRun run) => run.SideGround!.Fetched / 16 * 4 + 44;

    private static int ScriptBase()
    {
        var pack = Axelay.Assets.Pack.Pack.Load(ShipCapture.BasePackRoot());
        var stage = pack.Stage("stage4");
        var first = pack.ReadJson<Axelay.Assets.Pack.ScriptFile>($"stages/stage4/{stage.Script}").Records[0];
        return Convert.ToInt32(first.Address[4..], 16);   // $6C is the offset of the next record in the script's bank
    }

    internal static Result Replay(Action<ShipReplay, int>? mutate = null, ShipCapture? level = null)
    {
        var capture = level ?? ShipCapture.Stage4()!;
        var replay = new ShipReplay(capture);
        var run = replay.Run;
        var water = run.Water!;
        var ship = run.Ship;
        int scriptBase = ScriptBase();
        var failures = new List<string>();
        void Fail(string m) { if (failures.Count < (Environment.GetEnvironmentVariable("AXELAY_FAILS") is { } n ? int.Parse(n) : 15)) failures.Add(m); }
        int steps = 0, play = 0, live = 0, lastFrame = 0;
        
        tilemapCells = tilemapBad = 0;
        videoCells = videoBad = 0;
        var videoDumps = new SortedDictionary<int, string>();
        foreach (var file in (level != null ? [] : Directory.GetFiles(ShipCapture.Stage4Folder()!, "vram-*.bin")))
            if (int.Parse(Path.GetFileNameWithoutExtension(file)[5..]) is var videoDump and >= 61800 and <= ClearFrame) videoDumps[videoDump] = file;
        var tilemapDumps = new SortedDictionary<int, string>();
        foreach (var file in (level != null ? [] : Directory.GetFiles(ShipCapture.Stage4Folder()!, "vram-*.bin")))
            if (int.Parse(Path.GetFileNameWithoutExtension(file)[5..]) is var dumpFrame and >= 61800 and < BossFrom) tilemapDumps[dumpFrame] = file;
        var compared = new SortedDictionary<int, int>();
        var written = new Dictionary<int, (ushort Entry, int Edge)>();
        bossTiles = 0;
        var bossDumps = new SortedDictionary<int, string>();
        foreach (var file in (level != null ? [] : Directory.GetFiles(ShipCapture.Stage4Folder()!, "vram-*.bin")))
            if (int.Parse(Path.GetFileNameWithoutExtension(file)[5..]) is var bossDump and >= 76200 and <= ClearFrame) bossDumps[bossDump] = file;
        int setup = capture.SetupIndex;
        for (int i = setup + 1; i < capture.Steps.Count; i++)
        {
            var s = capture.Steps[i];
            if (level == null && s.Frame > ClearFrame) break;
            lastFrame = s.Frame;
            mutate?.Invoke(replay, i - setup);
            if (s.Frame == BossFrom) written.Clear();   // the boss's picture is loaded over BG1: from here only the words it paints are compared
            foreach (var (frame, path) in bossDumps.Where(d => s.Frame + 1 >= d.Key).ToList()) { bossDumps.Remove(frame); var vram = File.ReadAllBytes(path); foreach (var (word, w) in written) { bossTiles++; if ((vram[word * 2] | vram[word * 2 + 1] << 8) != w.Entry) Fail($"boss tile at frame {frame}: word {word:X4} port {w.Entry:X4} orig {vram[word * 2] | vram[word * 2 + 1] << 8:X4}"); } }
            foreach (var (frame, path) in videoDumps.Where(d => s.Frame + 1 >= d.Key).ToList()) { videoDumps.Remove(frame); CheckVideo(run, Fail, frame, path); }
            foreach (var dump in tilemapDumps.Where(d => s.Frame + 1 >= d.Key).ToList()) { tilemapDumps.Remove(dump.Key); CheckTilemap(run, written, ref tilemapCells, ref tilemapBad, Fail, dump.Key, dump.Value); }   // a dump shows the video memory a step behind the RAM (a wall broken at 73,199 is not in the dump of 73,200)
            replay.Step(i);
            foreach (var (word, entry) in run.Enemies.PictureWrites) written[word] = (entry, FetchEdge(run));
            steps++;
            var expect = (Mode: s.Word(0x32), Clock: s.Word(0xD6), Word: s.Word(0x0E70), Counter: s.Word(0x0E7C), Request: s.Word(0xD2),
                Gate: s.Word(0x0358), Position: s.Word(0x080C), Bg1: s.Word(0x1E22), Bg2: s.Word(0x1E26),
                Trigger: (s.Word(0x081E) & 0x8000) != 0, Script: s.Word(0x6C), Section: s.Word(0x0600),
                Pixels: s.Word(0x1E20), Half: s.Word(0x1E24));
            var got = (Mode: (ushort)run.Mode, Clock: run.Clock, Word: (ushort)run.Input.Word, Counter: run.Input.AutoFireCounter,
                Request: (ushort)run.Script.PaletteRequest, Gate: (ushort)run.Script.StageRoutine, Position: run.Scroll.Bg1.StagePosition,
                Bg1: water.Bg1V, Bg2: water.Bg2V, Trigger: run.Scroll.Triggered,
                Script: (ushort)(scriptBase + 5 * run.Script.Next), Section: (ushort)run.SectionMode,
                Pixels: run.Scroll.Bg1.Position, Half: run.Scroll.Bg2.Position);
            if (expect != got) Fail($"step at frame {s.Frame}:\n  original {expect}\n  port     {got}");
            if (s.Word(0x32) != 6) { continue; }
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

            // the ported records of both pools (all 24 bytes; not on the step a record was taken over from the capture)
            foreach (var (pool, isA) in new[] { (run.Enemies.PoolB, false), (run.Enemies.PoolA, true) })
                for (int slot = 0; slot < pool.Count; slot++)
                {
                    if (replay.Adopted.Contains((isA, slot))) continue;
                    var r = pool.Slots[slot];
                    bool liveThere = s.Objects.TryGetValue(ShipReplay.RowIndex(pool, slot), out var original);
                    int type = liveThere ? original![0] | original[1] << 8 : r.Kind;
                    if (!run.Enemies.IsPorted(pool, type, liveThere ? original![0x0F] : r.A >> 8) && (r.IsFree || !run.Enemies.IsPorted(pool, r.Kind, r.A >> 8))) continue;
                    compared[(isA ? 0x100 : 0) + type] = compared.GetValueOrDefault((isA ? 0x100 : 0) + type) + 1;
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
        }
        failures.AddRange(replay.RandomMismatches.Select(m => "random state at the object loop, " + m));
        failures.AddRange(replay.ShipRandomMismatches.Select(m => "random state at the ship, " + m));
        failures.AddRange(replay.ScriptSlotMisses);
        failures.AddRange(replay.UnexplainedAdoptions);
        return new Result(failures, steps, play, live, replay, compared, lastFrame);
    }

    /// <summary>Mutation check: each small change to the port must show as mismatches.</summary>
    [SkippableTheory]
    [InlineData("script")]
    [InlineData("ship")]
    [InlineData("camera")]
    [InlineData("splash")]
    [InlineData("section")]
    [InlineData("wall")]
    [InlineData("A22")]
    [InlineData("A09")]
    [InlineData("A24")]
    [InlineData("B6A")]
    [InlineData("B6E")]
    [InlineData("B6B")]
    [InlineData("B6D")]
    [InlineData("B70")]
    [InlineData("BB0")]
    [InlineData("B18")]
    [InlineData("B19")]
    [InlineData("B6F")]
    [InlineData("B6C")]
    [InlineData("BB4")]
    [InlineData("B57")]
    [InlineData("B69")]
    [InlineData("B68")]
    [InlineData("B72")]
    [InlineData("B58")]
    [InlineData("B01")]
    [InlineData("B7E")]
    [InlineData("B51")]
    [InlineData("B7F")]
    [InlineData("B80")]
    [InlineData("B82")]
    [InlineData("A0E")]
    [InlineData("A0D")]
    public void AChangedPortFailsTheStage4StageRunReplay(string mutation)
    {
        Skip.If(ShipCapture.Stage4() == null, "no captures/stage4-*/stage-23.csv");
        bool moved = false;
        var r = Replay((replay, step) =>
        {
            var run = replay.Run;
            if (mutation == "script" && step == 1500) run.Scroll.SetSpeeds(0x11);                    // one step at 1 px: the script runs ahead
            if (mutation == "ship" && step == 2000) run.Ship.Hit = 2;                                // the ship destroyed
            if (mutation == "camera" && step == 2500) run.Ship.MoveWithCamera((ushort)(run.Ship.Y + 0x400));   // the camera follows the wrong height
            if (mutation == "section" && step == 800) run.SectionMode ^= 1;                          // $0600 changed
            if (mutation == "wall" && step == 1) run.Objects.WallTiles = new int[16];                // the walls' replacement tiles lost
            if (mutation == "splash" && !moved && run.Enemies.PoolA.Slots.FirstOrDefault(e => e.Kind == Enemies.Stage4Types.Splash) is { } splash) { splash.X += 0x100; moved = true; }   // a splash moved once
            if (mutation.Length == 3 && !moved)   // one record of the type moved once (A = pool A, B = pool B, then the type)
            {
                var pool = mutation[0] == 'A' ? run.Enemies.PoolA : run.Enemies.PoolB;
                int type = Convert.ToInt32(mutation[1..], 16);
                if (pool.Slots.FirstOrDefault(e => e.Kind == type) is { } record) { if (type == 0x24) record.Vy += 0x100; else if (type is 1 or 0x51 or 0x82 or 0x7E or 0x0D) record.Size ^= 1; else record.Y += 0x100; moved = true; }   // the beam $24 and $6C's boxes are placed anew each step: change what they keep
            }
        });
        Assert.NotEmpty(r.Failures);
    }

    [SkippableFact]
    public void Stage4StageRunFollowsTheCapture()
    {
        Skip.If(ShipCapture.Stage4() == null, "no captures/stage4-*/stage-23.csv");
        var r = Replay();
        var p = r.Replay;
        output.WriteLine($"{r.Steps} steps to frame {r.LastFrame}, {r.Play} play steps, {r.Live} live player records");
        // (M7 step 3) the sound requests against the stage capture's sound run (captures/pushes-*), where there is one
        if (p.Sounds is { } sounds) { output.WriteLine(sounds.Summary()); Assert.True(sounds.Mismatches.Count == 0, sounds.Summary()); }
        output.WriteLine($"stand-ins {p.StandIns}, adoptions {p.Adoptions}, score adoptions {p.ScoreAdoptions}, bullet collision adoptions " +
                         $"{p.BulletCollisionAdoptions}, script waits {p.Run.Script.Waits}, unhandled script records {p.Run.Script.Unhandled}");
        output.WriteLine($"tilemap cells {tilemapCells}, differing {tilemapBad}, boss tiles {bossTiles}");
        output.WriteLine($"video memory cells {videoCells}, differing {videoBad}"); foreach (var line in videoReport.Take(40)) output.WriteLine(line);
        output.WriteLine($"script objects {p.ScriptObjects}, ship random mismatches {p.ShipRandomMismatches.Count} (excused {p.ShipRandomExcused}), object-loop random mismatches {p.RandomMismatches.Count}");
        output.WriteLine("compared (pool A = 1xx): " + string.Join(", ", r.Compared.Select(c => $"{c.Key:X3}: {c.Value}")));
        output.WriteLine("stand-in types: " + string.Join(" ", p.StandInTypes.Select(kv => $"{kv.Key}:{kv.Value}")));
        Assert.True(r.Failures.Count == 0, $"{r.Failures.Count}+ mismatches over {r.Steps} steps:\n" + string.Join("\n", r.Failures.Take(20)));
        Assert.True(videoCells > 100000 && videoBad <= 1, $"BG1's video memory: {videoBad} of {videoCells} cells differ: " + string.Join(" / ", videoReport.Take(20)));
        Assert.Equal(0, p.Run.Script.Unhandled);
        Assert.True(r.LastFrame == ClearFrame && r.Play > 14000 && r.Live > 2000, $"only {r.Play} play steps, {r.Live} live records");
    }
}
