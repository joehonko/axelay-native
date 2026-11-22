using Axelay.Assets.Pack;
using Axelay.Core.Objects;
using Axelay.Core.Stage;

namespace Axelay.Core.Tests.Replay;

/// <summary>
/// All of stage 2 through StageRun (M5 step 5, docs/stage2-findings.md section 11): <see cref="ShipReplay"/> on
/// <see cref="ShipCapture.Stage2"/>, from the step after the setup to the stage clear, every enemy type a stand-in (the side-view
/// stand-ins are listed in <see cref="ShipReplay"/>). After every step: the game mode, clock, input word, palette request, the
/// per-stage routine's gate, the scroll (positions, trigger, BG2's vertical scroll), the script pointer ($6C), $0600 and the
/// allocators' pointers ($70 pool B, $72 pool A); in play also step 4's comparisons (the ship record and timers, weapon slots,
/// scenery offsets, every player-object record, the ship's and objects' sprites in the capture's buffer), the random state at the
/// ship and at the object loop, and the records made where the original made them. Skips without the capture.
/// </summary>
public class Stage2StageRunReplayTests(Xunit.Abstractions.ITestOutputHelper output)
{
    internal sealed record Result(List<string> Failures, int Steps, int Play, int Live, int SpriteSteps, int SpritesFound, ShipReplay Replay,
        SortedDictionary<int, int> Compared, int BandDumps, int MultiplierRaces, int Matrices, int MapDumps, int BandMapDumps);

    private static int ScriptBase()
    {
        var pack = Pack.Load(ShipCapture.BasePackRoot());
        var stage = pack.Stage("stage2");
        var first = pack.ReadJson<ScriptFile>($"stages/stage2/{stage.Script}").Records[0];
        return Convert.ToInt32(first.Address[4..], 16);   // "$1C:AF16": $6C is the offset of the next record in bank $1C
    }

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

    // the port's ship and object sprites as one run in the capture's buffer, after the bullets' (their number is not known to the
    // port: every start is tried; the buffer index changes how a sprite resolves); the enemies and particles come after them
    // (ported pool-A bullets draw before them, stand-in ones the port does not draw: the run starts at the ship's first sprite)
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

    internal static Result Replay(Action<ShipReplay, int>? mutate = null, bool beam = false, ShipCapture? level = null, string? levelFolder = null)
    {
        var capture = level ?? (beam ? ShipCapture.Stage2Beam() : ShipCapture.Stage2())!;
        var replay = new ShipReplay(capture);
        var run = replay.Run;
        var ship = run.Ship;
        int scriptBase = ScriptBase();
        var failures = new List<string>();
        void Fail(string m) { if (failures.Count < (Environment.GetEnvironmentVariable("AXELAY_FAILS") is { } n ? int.Parse(n) : 15)) failures.Add(m); }
        int steps = 0, play = 0, live = 0, spriteSteps = 0, spritesFound = 0;
        var compared = new SortedDictionary<int, int>();
        int multiplierRaces = 0;
        var bands = new Dictionary<int, ushort[]>();
        var mode7 = new SortedList<int, Enemies.Mode7View>();
        int setup = capture.SetupIndex;
        // the band tilemap ($3800): from the first dump after the set-up (nothing writes it before the stream's copy, 20,684)
        var folder = levelFolder ?? (beam ? ShipCapture.BeamFolder() : ShipCapture.Stage2Folder())!;
        var dumpFrames = Directory.GetFiles(folder, "vram-*.bin").Select(f => int.Parse(Path.GetFileNameWithoutExtension(f)[5..])).Order().ToList();
        int bandFrom = dumpFrames.First(f => f > capture.Steps[setup].Frame);
        run.Band.Load(BandWords(File.ReadAllBytes(Path.Combine(folder, $"vram-{bandFrom}.bin"))));
        var bandMaps = new Dictionary<int, ushort[]>();
        var stale = new Dictionary<int, bool[]>();
        int bandVersion = -1;
        ushort[]? bandMap = null;
        int hudFrame = int.MaxValue;
        for (int i = setup + 1; i < capture.Steps.Count; i++)
        {
            var s = capture.Steps[i];
            mutate?.Invoke(replay, i - setup);
            replay.Step(i);
            steps++;
            var expect = (Mode: s.Word(0x32), Clock: s.Word(0xD6), Word: s.Word(0x0E70), Counter: s.Word(0x0E7C), Request: s.Word(0xD2),
                Gate: s.Word(0x0358), Position: s.Word(0x080C), Bg1: s.Word(0x1E20), Bg2: s.Word(0x1E24), Bg2V: s.Word(0x1E26),
                Trigger: (s.Word(0x081E) & 0x8000) != 0, Script: s.Word(0x6C), Section: s.Word(0x0600));
            var got = (Mode: (ushort)run.Mode, Clock: run.Clock, Word: (ushort)run.Input.Word, Counter: run.Input.AutoFireCounter,
                Request: (ushort)run.Script.PaletteRequest, Gate: (ushort)run.Script.StageRoutine, Position: run.Scroll.Bg1.StagePosition,
                Bg1: run.Scroll.Bg1.Position, Bg2: run.Scroll.Bg2.Position, Bg2V: run.Picture!.Bg2VScroll, Trigger: run.Scroll.Triggered,
                Script: (ushort)(scriptBase + 5 * run.Script.Next), Section: (ushort)run.SectionMode);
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
            if (run.PlayerSpriteCount > run.ShipSpriteStart && s.Sprites.Length >= 544)
            {
                spriteSteps++;
                if (SpritesFound(run.Sprites, run.ShipSpriteStart, run.PlayerSpriteCount, s.Sprites)) spritesFound++;
            }
            // the ported enemy types: every record of pools A and B whose type is ported (all 24 bytes; not on the step it was
            // taken over from the capture), and the score with its hi score and extend threshold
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
                    else if (liveThere && type == 0x85 && !isA && s.Word(0xD2) is SideViewPicture.PlanetRequest or SideViewPicture.Mode2Request
                             && Enumerable.Range(0, 24).All(k => k is >= 6 and <= 9 || bytes[k] == original![k]))
                    {
                        // $85's tentacles multiply through $211B/$211C; the band's IRQ writes BG1's scroll registers twice ($00:90A4),
                        // and on the SNES those share the "previous byte" latch with $211B: an IRQ between the two $211B writes
                        // changes the product. Cycle timing, not ported: X/Y taken from the capture (counted)
                        r.FromBytes(original!);
                        multiplierRaces++;
                    }
                    else if (liveThere && !bytes.AsSpan().SequenceEqual(original))
                        Fail($"frame {s.Frame} {(isA ? "A" : "B")}{slot}:\n  original {Convert.ToHexString(original!)}\n  port     {Convert.ToHexString(bytes)}");
                }
            var expectScore = (ShipReplay.CapturedScore(s), ShipReplay.CapturedHiScore(s), ShipReplay.CapturedExtend(s));
            if (expectScore != (run.Score.Value, run.Score.HiScore, run.Score.NextExtend))
                Fail($"frame {s.Frame}: score/hi/extend original {expectScore}, port {(run.Score.Value, run.Score.HiScore, run.Score.NextExtend)}");
            // the effect list (25 entries of 10 bytes; the log holds 256): the enemies' explosions and the ship's sparks add to it
            var effects = run.Effects.ToBytes();
            if (s.Effects.Length >= effects.Length && !effects.AsSpan().SequenceEqual(s.Effects.AsSpan(0, effects.Length)))
                Fail($"frame {s.Frame}: effect list\n  original {Convert.ToHexString(s.Effects.AsSpan(0, effects.Length))}\n  port     {Convert.ToHexString(effects)}");
            if (run.Mode == StageMode.StageClear) break;
            if (run.Band.Version != bandVersion) (bandMap, bandVersion) = (run.Band.Snapshot(), run.Band.Version);
            bandMaps[s.Frame] = bandMap!;
            if (dumpFrames.Contains(s.Frame + 2)) stale[s.Frame] = Enumerable.Range(0, BandTilemap.Words).Select(run.Band.IsStale).ToArray();
            if (hudFrame == int.MaxValue && run.Picture!.Arena.HasFlag(ArenaSetup.HudMoved)) hudFrame = s.Frame;
            if (run.Picture!.ColumnOffsets is { } columns && run.Script.PaletteRequest == SideViewPicture.Mode2Request) bands[s.Frame] = columns.ToArray();
            if (run.Types2?.Boss.Picture.View() is { } boss) mode7[capture.Steps[i - 1].Frame + 1] = boss;   // by the frame the step started
            if (beam && run.Types2?.Boss.Picture is { } picture) BeamWindows[s.Frame] = (picture.Window.Table(), picture.FixedColour);
        }
        failures.AddRange(replay.RandomMismatches.Select(m => "random state at the object loop, " + m));
        // the mode-2 band's column offsets (type $A5's band table, $03:C71F) against BG3's row $5C20-$5C3F in the capture's
        // video-memory dumps: the dump of frame F holds what the step logged at F - 2 queued. From 29,942 on type $A3's crusher
        // writes it too (all 15 dumps)
        int bandDumps = 0;
        foreach (var dump in Directory.GetFiles(folder, "vram-*.bin"))
        {
            int frame = int.Parse(Path.GetFileNameWithoutExtension(dump)[5..]);
            if (!bands.TryGetValue(frame - 2, out var mine)) continue;
            var vram = File.ReadAllBytes(dump);
            var shown = Enumerable.Range(0, 32).Select(c => (ushort)(vram[2 * (0x5C20 + c)] | vram[2 * (0x5C20 + c) + 1] << 8)).ToArray();
            bandDumps++;
            if (!mine.SequenceEqual(shown))
                failures.Add($"band offsets at frame {frame}:\n  original {string.Join(" ", shown.Select(v => v.ToString("X4")))}\n  port     {string.Join(" ", mine.Select(v => v.ToString("X4")))}");
        }
        // the band tilemap $3800-$3FFF (BandTilemap: the stream's copies while $0600 = $A5, type $A3's shaft) against the dumps,
        // with the same lag; after sub-command $13 the HUD's rows 0-2 of the first screen are left out (not kept by the port)
        int bandMapDumps = 0;
        foreach (int frame in dumpFrames.Where(f => f > bandFrom))
        {
            if (!bandMaps.TryGetValue(frame - 2, out var mine)) continue;
            var shown = BandWords(File.ReadAllBytes(Path.Combine(folder, $"vram-{frame}.bin")));
            bool hud = frame - 2 >= hudFrame;
            var bad = Enumerable.Range(0, BandTilemap.Words).Where(w => mine[w] != shown[w] && !(hud && w < 96) && !stale[frame - 2][w]).ToList();
            bandMapDumps++;
            if (bad.Count > 0)
                failures.Add($"band tilemap at frame {frame}: {bad.Count} words differ, first ${BandTilemap.Address + bad[0]:X4} (column " +
                             $"{(bad[0] >> 5 & 32) | bad[0] & 31}, row {bad[0] >> 5 & 31}): original {shown[bad[0]]:X4}, port {mine[bad[0]]:X4}; columns " +
                             string.Join(",", bad.Select(w => (w >> 5 & 32) | w & 31).Distinct().Order()));
        }
        var (matrices, mapDumps) = CheckMode7(folder, mode7, failures);
        failures.AddRange(replay.ShipRandomMismatches.Select(m => "random state at the ship, " + m));
        failures.AddRange(replay.SpawnMisses);
        failures.AddRange(replay.ScriptSlotMisses);
        failures.AddRange(replay.UnexplainedAdoptions);
        return new Result(failures, steps, play, live, spriteSteps, spritesFound, replay, compared, bandDumps, multiplierRaces, matrices, mapDumps, bandMapDumps);
    }

    /// <summary>VRAM words $3800-$3FFF of a dump (the band tilemap).</summary>
    private static ushort[] BandWords(byte[] vram) =>
        Enumerable.Range(0, BandTilemap.Words).Select(w => (ushort)(vram[2 * (BandTilemap.Address + w)] | vram[2 * (BandTilemap.Address + w) + 1] << 8)).ToArray();

    /// <summary>Lags (frames) from the step that sets the boss's picture to what the capture shows: the matrix registers in the
    /// y rows at the end of frame F hold what the step logged at or before F - MatrixLag set; the dump of frame F holds the map
    /// of the step logged at or before F - MapLag.</summary>
    private const int MatrixLag = 2, MapLag = 2;

    public static string Mode7Lags = "";

    /// <summary>The beam replay's colour window and fixed colour after the step logged at each frame.</summary>
    [ThreadStatic] private static Dictionary<int, (byte[] Table, int Fixed)>? beamWindows;   // per thread (level replays run beside)
    private static Dictionary<int, (byte[] Table, int Fixed)> BeamWindows => beamWindows ??= [];

    /// <summary>Stage 2's boss picture (M5 step 8c, docs/stage2-findings.md section 15): the port's mode-7 matrix against the
    /// capture's registers ($211B-$211E, y rows) and its map against the low bytes of VRAM words 0-$07FF (map rows 0-15) in the
    /// dumps.</summary>
    private static (int Matrices, int MapDumps) CheckMode7(string folder, SortedList<int, Enemies.Mode7View> mode7,
        List<string> failures)
    {
        if (mode7.Count == 0) return (0, 0);
        Enemies.Mode7View? At(int frame)
        {
            int i = mode7.Keys.Count(k => k <= frame) - 1;
            return i < 0 ? null : mode7.Values[i];
        }
        var rows = new List<(int Frame, Enemies.Mode7Matrix Matrix)>();
        for (int n = 6; File.Exists(Path.Combine(folder, $"stage-{n}.csv")) && (n < 7 || !folder.Contains("level-") || File.Exists(Path.Combine(folder, $"stage-state-{n + 1}.txt"))); n++)   // a level capture: finished segments only
            foreach (var line in File.ReadLines(Path.Combine(folder, $"stage-{n}.csv")).Where(l => l.StartsWith("y,")))
            {
                var p = line.Split(',');
                var v = p[2].Split(';');
                if (v[44] != "true") continue;   // largeMap: the boss's set-up ($03:F905)
                rows.Add((int.Parse(p[1]), new Enemies.Mode7Matrix(int.Parse(v[45]), int.Parse(v[46]), int.Parse(v[47]), int.Parse(v[48]))));
            }
        var lags = new List<string>();
        int matrices = 0;
        for (int lag = 0; lag <= 4; lag++)
        {
            int bad = 0, seen = 0;
            foreach (var (frame, matrix) in rows)
                if (At(frame - lag) is { } m && frame - lag <= mode7.Keys[^1])
                {
                    seen++;
                    if (m.Matrix != matrix)
                    {
                        bad++;
                        if (lag == MatrixLag && failures.Count < 30) failures.Add($"mode-7 matrix at frame {frame}: original {matrix}, port {m.Matrix}");
                    }
                }
            lags.Add($"matrix lag {lag}: {bad} of {seen} differ");
            if (lag == MatrixLag) matrices = seen;
        }
        int dumps = 0;
        // a segment's first frame (log-stage.lua's dump right after the save state loads): its dump showed the map one two-frame step
        // earlier than the other dumps do (easy, 32,502: the gun's flash drawn at 32,498, not yet the step after it; Hypothesis), so there
        // the map one step earlier is accepted too
        var segmentStarts = Directory.GetFiles(folder, "stage-*.csv")
            .Select(f => { using var r = new StreamReader(f); return r.ReadLine()?.Split(',') is ["f", var n, ..] && int.TryParse(n, out int v) ? v : -1; })
            .ToHashSet();
        foreach (var dump in Directory.GetFiles(folder, "vram-*.bin"))
        {
            int frame = int.Parse(Path.GetFileNameWithoutExtension(dump)[5..]);
            if (At(frame - MapLag) is not { } m || frame - MapLag > mode7.Keys[^1]) continue;
            var vram = File.ReadAllBytes(dump);
            dumps++;
            var bad = Enumerable.Range(0, 0x800).Where(i => vram[2 * i] != m.Map[i]).ToList();
            if (bad.Count > 0 && segmentStarts.Contains(frame) && At(frame - MapLag - 2) is { } earlier
                && Enumerable.Range(0, 0x800).All(i => vram[2 * i] == earlier.Map[i])) bad.Clear();
            if (bad.Count > 0)
                failures.Add($"mode-7 map at frame {frame}: {bad.Count} entries differ, first at row {bad[0] / 128} column {bad[0] % 128}: " +
                             $"original {vram[2 * bad[0]]:X2}, port {m.Map[bad[0]]:X2}");
        }
        // research hook for the picture check (tools/analysis/stage2-shots.cs, MODE7=<file>): the port's view at each screenshot
        // frame, one line each: frame, matrix, scrolls, dissolved bytes, windows (-1 off), the map in base 64
        if (Environment.GetEnvironmentVariable("AXELAY_MODE7_VIEWS") is { Length: > 0 } viewsFile)
            File.WriteAllLines(viewsFile, Directory.GetFiles(folder, "shot-*.png")
                .Select(s => int.Parse(Path.GetFileNameWithoutExtension(s)[5..])).Order()
                .Where(f => f - MatrixLag <= mode7.Keys[^1] && At(f - MatrixLag) != null)
                .Select(f => (Frame: f, View: At(f - MatrixLag)!))
                .Select(v => $"{v.Frame} {v.View.Matrix.A} {v.View.Matrix.B} {v.View.Matrix.C} {v.View.Matrix.D} {v.View.ScrollX} {v.View.ScrollY} " +
                             $"{v.View.Dissolved} {v.View.Split ?? -1} {Convert.ToBase64String(v.View.Map)}"));
        Mode7Lags = string.Join("; ", lags) + $"; map dumps {dumps}";
        return (rows.Count == 0 ? 0 : matrices, dumps);
    }

    [SkippableFact]
    public void Stage2StageRunFollowsTheCapture()
    {
        Skip.If(ShipCapture.Stage2() == null, "no captures/stage2-*/stage-6.csv");
        var r = Replay();
        var p = r.Replay;
        output.WriteLine($"{r.Steps} steps, {r.Play} play steps, {r.Live} live player records, sprites found on {r.SpritesFound} of {r.SpriteSteps}");
        // (M7 step 3) the sound requests against the stage capture's sound run (captures/pushes-*), where there is one
        if (p.Sounds is { } sounds) { output.WriteLine(sounds.Summary()); Assert.True(sounds.Mismatches.Count == 0, sounds.Summary()); }
        output.WriteLine($"stand-ins {p.StandIns}, adoptions {p.Adoptions}, score adoptions {p.ScoreAdoptions}, bullet collision adoptions " +
                         $"{p.BulletCollisionAdoptions}, script waits {p.Run.Script.Waits}, unhandled script records {p.Run.Script.Unhandled}");
        output.WriteLine($"script objects {p.ScriptObjects}, ship random mismatches {p.ShipRandomMismatches.Count} (excused {p.ShipRandomExcused}), object-loop random mismatches {p.RandomMismatches.Count}");
        output.WriteLine("compared by type: " + string.Join(", ", r.Compared.Select(c => $"{c.Key:X2}: {c.Value}")));
        output.WriteLine($"band offsets checked at {r.BandDumps} video-memory dumps; multiplier races ($85 under the band IRQs) {r.MultiplierRaces}");
        output.WriteLine($"band tilemap checked at {r.BandMapDumps} video-memory dumps");
        output.WriteLine($"boss picture: {r.Matrices} matrix rows, {r.MapDumps} map dumps checked ({Mode7Lags})");
        output.WriteLine("stand-in types: " + string.Join(" ", p.StandInTypes.Select(kv => $"{kv.Key}:{kv.Value}")));
        Assert.True(r.Failures.Count == 0, $"{r.Failures.Count}+ mismatches over {r.Steps} steps:\n" + string.Join("\n", r.Failures.Take(20)));
        Assert.Equal(StageMode.StageClear, p.Run.Mode);
        Assert.True(r.Play > 23000 && r.Live > 50000, $"only {r.Play} play steps, {r.Live} live records");
        Assert.True(r.SpritesFound == r.SpriteSteps && r.SpriteSteps > 20000, $"sprites found on {r.SpritesFound} of {r.SpriteSteps} steps");
        Assert.Equal(0, p.Run.Script.Unhandled);
        Assert.True(r.BandDumps >= 15, $"band offsets checked at {r.BandDumps} dumps");
        Assert.True(r.BandMapDumps >= 40, $"band tilemap checked at {r.BandMapDumps} dumps");
        Assert.True(r.Matrices > 3000 && r.MapDumps >= 20, $"boss picture: {r.Matrices} matrix rows, {r.MapDumps} map dumps");
    }

    /// <summary>The boss's cannon beam (M5 step 10, docs/stage2-findings.md section 18): the same comparisons on
    /// <see cref="ShipCapture.Stage2Beam"/>, where the boss fires the beam twice (cannon states $1E-$23, pool A $1D, sparks).</summary>
    [SkippableFact]
    public void TheBoss2BeamCaptureReplays()
    {
        var capture = ShipCapture.Stage2Beam();
        Skip.If(capture == null, "no captures/boss2beam-*/stage-6.csv");
        // the cannon is pool B slot 6 (row 67): steps the capture spends in the beam's states
        int beamSteps = capture.Steps.Count(s => s.Objects.TryGetValue(67, out var c) && c[0] == 0x71 && c[0x0F] is >= 0x1F and <= 0x23);
        var r = Replay(beam: true);
        output.WriteLine($"{r.Steps} steps, {r.Play} play steps, beam steps in the capture {beamSteps}");
        output.WriteLine("compared by type: " + string.Join(", ", r.Compared.Select(c => $"{c.Key:X2}: {c.Value}")));
        output.WriteLine($"boss picture: {r.Matrices} matrix rows, {r.MapDumps} map dumps checked ({Mode7Lags})");
        Assert.True(beamSteps > 500, $"only {beamSteps} beam steps in the capture");
        Assert.True(r.Failures.Count == 0, $"{r.Failures.Count}+ mismatches over {r.Steps} steps:\n" + string.Join("\n", r.Failures.Take(20)));
        Assert.True(r.Compared.GetValueOrDefault(0x1D) > 1000, $"pool A $1D compared {r.Compared.GetValueOrDefault(0x1D)} times");

        // the second charge's colour window and fixed colour: captures/boss2win-* is segment 14 of the beam capture run again with
        // work RAM $0900-$0CBF dumped after every step from 37,630 to 37,722 (m rows) and the picture state (y rows: fixedColor)
        var win = Directory.GetDirectories(Path.Combine(ShipCapture.RepoRoot(), "captures"), "boss2win-*").Order().LastOrDefault();
        if (win == null) { output.WriteLine("no captures/boss2win-*: window table not checked"); return; }
        var lines = File.ReadLines(Path.Combine(win, "stage-14.csv")).ToList();
        int tables = 0, colours = 0;
        var bad = new List<string>();
        foreach (var m in lines.Where(l => l.StartsWith("m,")).Select(l => l.Split(',')))
        {
            int frame = int.Parse(m[1]);
            var original = Convert.FromHexString(m[3]).AsSpan(0x20, 0x380).ToArray();
            if (!BeamWindows.TryGetValue(frame, out var port)) continue;
            tables++;
            var diff = Enumerable.Range(0, original.Length).Where(k => original[k] != port.Table[k]).ToList();
            if (diff.Count > 0 && bad.Count < 10)
                bad.Add($"window table at frame {frame}: {diff.Count} bytes differ, first line {diff[0] / 4} byte {diff[0] % 4}: original {original[diff[0]]:X2}, port {port.Table[diff[0]]:X2}");
        }
        foreach (var y in lines.Where(l => l.StartsWith("y,")).Select(l => l.Split(',')))
        {
            int frame = int.Parse(y[1]);
            int fixedColour = int.Parse(y[2].Split(';')[15]);   // ppu.fixedColor (key 16 of the Y row)
            if (!BeamWindows.TryGetValue(frame - 1, out var port)) continue;   // the end of frame F shows the step logged at F - 1
            colours++;
            if (port.Fixed != fixedColour && bad.Count < 20) bad.Add($"fixed colour at frame {frame}: original {fixedColour:X4}, port {port.Fixed:X4}");
        }
        output.WriteLine($"window tables checked {tables}, fixed colours {colours}");
        Assert.True(bad.Count == 0, string.Join("\n", bad));
        Assert.True(tables >= 70 && colours >= 50, $"window tables checked {tables}, fixed colours {colours}");
    }

    /// <summary>Mutation check for the beam: a piece of it moved once, or the beam's timer cut short, must show.</summary>
    [SkippableTheory]
    [InlineData("piece")]
    [InlineData("timer")]
    public void AChangedBeamFailsTheBoss2BeamReplay(string mutation)
    {
        Skip.If(ShipCapture.Stage2Beam() == null, "no captures/boss2beam-*/stage-6.csv");
        bool changed = false;
        var r = Replay((replay, step) =>
        {
            if (changed) return;
            var run = replay.Run;
            if (mutation == "piece" && run.Enemies.PoolA.Slots.FirstOrDefault(e => e.Kind == 0x1D) is { } piece) { piece.Y += 0x100; changed = true; }
            var cannon = run.Enemies.PoolB.Slots[6];
            if (mutation == "timer" && cannon.Kind == 0x71 && cannon.A >> 8 == 0x21) { cannon.C = (ushort)(cannon.C & 0xFF | 0x0100); changed = true; }
        }, beam: true);
        Assert.True(changed);
        Assert.NotEmpty(r.Failures);
    }

    /// <summary>Mutation check: each small change to the port must show as mismatches.</summary>
    [SkippableTheory]
    [InlineData("script")]
    [InlineData("pool")]
    [InlineData("ship")]
    [InlineData("section")]
    [InlineData("enemy 83")]
    [InlineData("enemy 7D")]
    [InlineData("enemy 86")]
    [InlineData("enemy 01")]
    [InlineData("enemy 7A")]
    [InlineData("enemy 17")]
    [InlineData("enemy 7B")]
    [InlineData("enemy A5")]
    [InlineData("enemy 0C")]
    [InlineData("enemy 0F")]
    [InlineData("enemy 81")]
    [InlineData("enemy 85")]
    [InlineData("enemy 79")]
    [InlineData("enemy 27")]
    [InlineData("enemy 7C")]
    [InlineData("enemy 45")]
    [InlineData("enemy A3")]
    [InlineData("enemy 75")]
    [InlineData("enemy 3A")]
    [InlineData("enemy 71")]
    [InlineData("enemy 0B")]
    [InlineData("enemy 66")]
    public void AChangedPortFailsTheStage2StageRunReplay(string mutation)
    {
        Skip.If(ShipCapture.Stage2() == null, "no captures/stage2-*/stage-6.csv");
        bool changed = false;
        var r = Replay((replay, step) =>
        {
            var run = replay.Run;
            if (mutation.StartsWith("enemy") && step >= 1000 && !changed && run.Enemies.PoolB.Slots.Concat(run.Enemies.PoolA.Slots).FirstOrDefault(e => e.Kind == Convert.ToInt32(mutation[6..], 16)) is { } enemy)
            { enemy.X += 0x100; changed = true; }                                                 // a ported enemy moved once
            if (mutation == "script" && step == 1500) run.Scroll.SetSpeeds(0x11);                     // one step at 1 px: the script runs ahead
            if (mutation == "pool" && step == 1)   // the allocator starts at record 3 every step: script objects land elsewhere
            {
                var after = run.AfterEnemies;
                run.AfterEnemies = () => { after?.Invoke(); run.Enemies.PoolB.Pointer = 3; };
            }
            if (mutation == "ship" && step == 4000) run.Ship.Hit = 2;                               // the ship destroyed
            if (mutation == "section" && step == 3000) run.SectionMode ^= 1;                            // $0600 changed
        });
        Assert.NotEmpty(r.Failures);
    }
}
