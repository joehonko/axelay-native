using Axelay.Assets.Pack;
using Axelay.Core.Enemies;
using Axelay.Core.Objects;
using Axelay.Core.Player;
using Axelay.Core.Stage;

namespace Axelay.Core.Tests.Replay;

/// <summary>
/// Drives stage 2's side-view ship, weapons and player objects through captures/stage2-* (M5 step 4, docs/ship-findings.md
/// section 9) without a stage 2 StageRun (step 5): the scroll, script and picture as in <see cref="Stage2ScrollReplayTests"/>, the
/// scenery offsets, BG1's RAM tilemap (<see cref="SideViewGround"/>), the input word, the ship ($00:BEEA), the weapons ($02:8F44),
/// the player-object loop ($02:9944), the ship's ground check ($00:E5F3) and the automatic weapon switch, in the original's order.
/// Stand-ins for code not ported yet (all enemy code), each with the routine it replaces:
/// - the random state at the ship ($00:BB1A, after the enemies' bullets) from the "k" row; the port's state at the object loop is
///   compared with the original's ("k" row), then set;
/// - pool A's free records at the ship ("k" row), where the explosion throws its debris;
/// - the shots' hit bytes as the loop found them ("k" row: set by last step's collisions $00:E426) and as $00:E426 left them after
///   the loop ("o" rows);
/// - the ship's hit byte and knock-back from bullets and enemies ($00:E278, $00:E360); the ground's hits ($00:E5F3) are the port's;
/// - $0600 (enemy code) as the previous step left it; the dying boss's hold on the ship's blink ($03:F03A) and the stage end
///   ($00:B9C1, called by the boss) on the step the capture shows them;
/// - the planet band's protected tilemap rows ($0830/$0832 = $200/$C00 while request $0B is set: enemy code at $02:D835);
/// - the effect list as the previous step left it ("e" row; enemies' explosions add to it);
/// - lives held at 3 (the capture script does that).
/// </summary>
public sealed class Stage2ShipReplay
{
    public ShipCapture Capture { get; }
    public StageScroll Scroll { get; }
    public ScriptReader Reader { get; }
    public SideViewPicture Picture { get; }
    public SceneryOffsets Offsets { get; } = new();
    public Rng Rng { get; } = new();
    public PadInput Input { get; } = new(new ButtonMap(), rapidFire: 2);   // the save state's map and setting (no "h" row)
    public PlayerObjects Objects { get; }
    public EffectList Effects { get; }
    public SpriteList Sprites { get; }
    public Weapons Weapons { get; }
    public Ship Ship { get; } = new() { SideView = true };
    public SideViewGround Ground { get; }
    public byte[] GroundTable { get; }
    public ObjectPool PoolA { get; } = new(0x12B8, 32);
    public ushort Clock { get; private set; }
    public int SetupIndex { get; }

    /// <summary>Ship hits taken from the capture (bullets, enemies), ground hits the port found, and their mismatches.</summary>
    public int ShipHits { get; private set; }
    public int GroundHits { get; private set; }
    public List<string> Mismatches { get; } = [];
    public List<string> RandomMismatches { get; } = [];

    /// <summary>The pool A slot the explosion threw its debris into on the last step (-1 none).</summary>
    public int DebrisSlot { get; private set; } = -1;

    private ushort _sectionMode;
    private readonly byte[]?[] _poolALastSeen = new byte[32][];

    public Stage2ShipReplay(ShipCapture capture, bool groundOff = false)
    {
        Capture = capture;
        var pack = Pack.Load(ShipCapture.BasePackRoot());
        var stage = pack.Stage("stage2");
        var data = pack.SideScroll("stage2", stage)!;
        var setup = new ScrollSetup(data.Layers[0].StartSpeed, data.Layers[0].SpeedAfterTrigger, data.Layers[1].SpeedAfterTrigger,
            data.TriggerDistance, data.Ramps.Select(r => new SpeedRamp(r.Target, r.Step)).ToList(), data.Brightness, data.FadeStepsPerLevel,
            SideView: true);
        var records = pack.ReadJson<ScriptFile>($"stages/stage2/{stage.Script}").Records
            .Select(r => new ScriptRecord(r.Position, r.LevelFlags, r.Kind == "command", r.Type, r.Argument)).ToList();
        var steps = capture.Steps;
        SetupIndex = steps.ToList().FindIndex(s => s.Word(0x080C) == 0 && s.Word(0x081E) == 0);
        var first = steps[SetupIndex];
        Picture = new SideViewPicture();
        Picture.SetUp(new Rng(steps[SetupIndex - 1].Word(0x56)));
        Scroll = new StageScroll(setup);
        Reader = new ScriptReader(records) { Picture = Picture };

        var t = pack.Tables()!;
        var tables = new MotionTables(t.SineE129, t.SineE329, t.SineE529, t.Perspective) { WindLaser = t.WindLaser is { } windLaser ? System.Convert.FromHexString(windLaser) : null };
        var bg1 = pack.Layer("stage2", stage.Layers[0]);
        Ground = new SideViewGround((x, y) => (ushort)bg1.EntryAt(x, y), bg1.WidthInTiles);
        GroundTable = groundOff ? new byte[1024] : pack.Ground("stage2", stage)!.Tiles.Select(b => (byte)b).ToArray();
        Sprites = new SpriteList(tables, Stage1Pack.Sprites(pack));
        Effects = new EffectList(tables, Rng);
        Objects = new PlayerObjects(tables, Rng, Offsets)
            { SideView = true, Effects = Effects, Sprites = Sprites, Ground = Ground, GroundTable = GroundTable };
        var loadout = Enumerable.Range(0, 5).Select(k => (ushort)(first.Word(0x0330 + 2 * k) & 0x7F)).ToList();
        Weapons = new Weapons(Objects, Rng, tables, loadout) { SideView = true };
        for (int slot = 0; slot < 3; slot++)
            if (Weapons.Slots[slot] is > 0 and < 12) Objects.WeaponTileOffsets[Weapons.Slots[slot]] = (ushort)(32 * (slot + 1));
        Ship.DebrisPool = PoolA;

        // the setup step spawned the ship ($00:A159); what the stage before left in the fields a spawn keeps
        Ship.LoadLeftovers(first.Word(0x1016), first.Byte(0x1010), first.Byte(0x1011), first.Word(0x0322));
        Ship.Spawn(Weapons.Slots);
        Input.Carry((Pad)first.Word(0x0E70), (Pad)first.Word(0x0E72), first.Word(0x0E7C));
        Offsets.Load(first.Word(0x74), first.Word(0x76), first.Word(0x7A), first.Word(0x7C));
        Clock = first.Word(0xD6);
        _sectionMode = first.Word(0x0600);
        foreach (var (slot, bytes) in first.Objects.Where(o => o.Key is >= 1 and <= PlayerObjects.Count))
            Objects.Slots[slot - 1].FromBytes(bytes);
        if (first.Effects.Length > 0) Effects.FromBytes(first.Effects);
        foreach (var (row, bytes) in first.Objects) if (row is >= 29 and < 61) _poolALastSeen[row - 29] = bytes;
    }

    /// <summary>Runs capture step <paramref name="i"/> (after the setup step). Returns false once the stage is over (mode $0B).</summary>
    public bool Step(int i, Action? mutate = null)
    {
        var step = Capture.Steps[i];
        var previous = Capture.Steps[i - 1];
        DebrisSlot = -1;
        Ship.Lives = 3;
        Clock++;
        var pad = (Pad)step.Word(0xF0);
        if ((step.Word(0x4E) & 1) != 0) throw new InvalidOperationException($"paused at frame {step.Frame}: not handled here");

        bool play = Scroll.Phase == ScrollPhase.Play;
        if (play) Input.Step(pad);
        int request = Reader.PaletteRequest;
        Scroll.Step();
        // the planet band ($02:D835, enemy code): rows $200-$BFF of BG1's tilemap kept while request $0B is set
        (Ground.ProtectFrom, Ground.ProtectTo) = request == SideViewPicture.PlanetRequest ? ((short)0x200, (short)0xC00) : ((short)-1, (short)0);
        Ground.CatchUp(Scroll.Bg1Fetched, request);
        if (play)
        {
            if (Reader.StageRoutine != 0) Picture.StageRoutine(Reader.StageRoutine, Rng);
            Offsets.Step(Scroll.Bg1.Position, 0, Picture.Bg2VScroll, _sectionMode, topView: false);   // $02:ACFF
            Sprites.Clear();
            PoolA.ResetPointer();
            mutate?.Invoke();
            if (step.Hook is { } k)
            {
                Rng.State = k.RngAtShip;
                for (int s = 0; s < PoolA.Count; s++)
                {
                    // a freed record keeps all but +00/+02 of its last occupant (the explosion's debris leaves +12-+17 as they were)
                    if (_poolALastSeen[s] is { } last) PoolA.Slots[s].FromBytes(last);
                    PoolA.Slots[s].Kind = (ushort)((k.EnemyFree >> s & 1) != 0 ? 0 : 0xFF);
                }
                PoolA.Pointer = (k.EnemyPointer - PoolA.FirstAddress) / ObjectPool.RecordSize;
            }
            var freeBefore = PoolA.Slots.Select(r => r.IsFree).ToArray();
            Ship.Step(Input.Word, Weapons.Slots, Objects, Rng);                   // $00:BB1A -> $00:BEEA
            for (int s = 0; s < PoolA.Count; s++) if (freeBefore[s] && !PoolA.Slots[s].IsFree) DebrisSlot = s;
            if (Ship.Visible)
            {
                Sprites.DrawFlatAll(Ship.Definition, Ship.X, Ship.Y >> 8);       // $02:B143
                if (Ship.Flame) Sprites.DrawSmallFlat(Ship.FlameDefinition, Ship.X, Ship.Y, firstPieceOnly: false);   // $02:B2B2
            }
            Weapons.Step(Ship, Input, pad);                                      // $02:8E6C -> $02:8F44
            if (step.Hook is { } h)
            {
                if (Rng.State != h.RngAtObjects && RandomMismatches.Count < 20)
                    RandomMismatches.Add($"frame {step.Frame}: original ${h.RngAtObjects:X4}, port ${Rng.State:X4}");
                Rng.State = h.RngAtObjects;
                for (int s = 0; s < PlayerObjects.Count; s++) if (!Objects.Slots[s].IsFree) Objects.Slots[s].Hit = h.Hits[s];
            }
            if (previous.Effects.Length > 0) Effects.FromBytes(previous.Effects);
            Objects.Step(Clock);                                                 // $02:98E9 -> $02:9944
            // the dying boss holds the ship's blink ($03:F03A) and starts the stage end ($00:B9C1) in its own code, after the objects
            if (step.Word(0x0324) == 0xFFFF && Ship.BlinkTimer != 0xFFFF) Ship.HoldBlink();
            if (Ship.StageEnd == 0 && step.Word(0x0328) != 0) Ship.StartStageEnd();
        }
        Reader.Step(Scroll);                                                     // $02:BE8F
        if (play)
        {
            CollideShip(step);                                                   // $00:E278, $00:E360 (stand-ins), $00:E563
            // $00:E426 after the loop: the shots' hit bytes as the original left them
            for (int s = 0; s < PlayerObjects.Count; s++)
                if (!Objects.Slots[s].IsFree && step.Objects.TryGetValue(s + 1, out var o) && (o[0] | o[1] << 8) == Objects.Slots[s].Kind)
                    Objects.Slots[s].Hit = o[5];
            Weapons.StepAutoSwitch(Ship, Clock);                                 // $02:8F95
        }
        foreach (var (row, bytes) in step.Objects) if (row is >= 29 and < 61) _poolALastSeen[row - 29] = bytes;
        _sectionMode = step.Word(0x0600);
        return !Ship.StageCleared;
    }

    // the ship against bullets and enemies (stand-ins: the hit byte and knock-back the original's collisions left) and the
    // ground (ported). A new hit 2 that left the knock-back alone is the ground's: the port must have found it too
    private void CollideShip(ShipStep step)
    {
        byte hitBefore = Ship.Hit;
        ushort vx = Ship.Vx, vy = Ship.Vy;
        bool ground = Ship.BlinkTimer == 0 && Collisions.GroundUnderShip(Ground, GroundTable, Ship, Offsets, sideView: true);
        if (ground) { Ship.Hit = 2; GroundHits++; }
        byte captured = step.Byte(0x1005);
        bool knocked = step.Word(0x100A) != vx || step.Word(0x100C) != vy;
        if (captured == 2 && hitBefore == 0 && !knocked && !ground && Mismatches.Count < 20)
            Mismatches.Add($"frame {step.Frame}: the original's ground hit the ship at ({Ship.X:X4}, {Ship.Y:X4}), the port's did not");
        if (ground && captured != 2 && Mismatches.Count < 20)
            Mismatches.Add($"frame {step.Frame}: the port's ground hit the ship at ({Ship.X:X4}, {Ship.Y:X4}), the original has hit {captured}");
        if (captured != 0 && Ship.Hit != captured) { Ship.Hit = captured; ShipHits++; }
        if (captured != 0) { Ship.Vx = step.Word(0x100A); Ship.Vy = step.Word(0x100C); }
    }
}

/// <summary>
/// The side-view ship and player objects against stage 2 of captures/stage2-* (<see cref="Stage2ShipReplay"/>): after every play
/// step the ship record ($1000-$1011, $1016), recoil and blink timers, tilt, frame ($60), glow, lost slot, stage-end count, weapon
/// slots, the input word ($0E70) and auto-fire counter, the scenery offsets ($84, $86, $B8/$B9), every player-object record (all
/// bytes but the hit byte, which $00:E426 rewrites after the loop), the debris the explosion throws into pool A, and the random
/// state at the object loop. Skips without the capture.
/// </summary>
public class Stage2ShipReplayTests(Xunit.Abstractions.ITestOutputHelper output)
{
    private sealed record Result(List<string> Failures, int Steps, int Live, int ShipHits, int GroundHits, SortedSet<int> Kinds,
        HashSet<string> States, int Debris, int SpriteSteps, int SpritesFound);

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

    /// <summary>Whether the port's sprites (ship, then player objects) appear as one run in the capture's sprite buffer, after the
    /// bullets' sprites ($02:C4C8 draws first; their number is not known to the port, so every start is tried).</summary>
    private static bool SpritesFound(SpriteList sprites, byte[] buffer)
    {
        var original = Decode(buffer);
        for (int start = 0; start + sprites.Count <= 128; start++)
        {
            var port = sprites.Resolve(start);
            if (port.Select((e, j) => e == original[start + j]).All(b => b)) return true;
        }
        return false;
    }

    private static Result Replay(Action<Stage2ShipReplay, int>? mutate = null, bool groundOff = false, Action<string>? output = null)
    {
        var capture = ShipCapture.Stage2()!;
        var replay = new Stage2ShipReplay(capture, groundOff);
        var ship = replay.Ship;
        var failures = new List<string>();
        void Fail(string m) { if (failures.Count < 15) failures.Add(m); }
        int steps = 0, live = 0, debris = 0, spriteSteps = 0, spritesFound = 0;
        var kinds = new SortedSet<int>();
        var states = new HashSet<string>();
        for (int i = replay.SetupIndex + 1; i < capture.Steps.Count; i++)
        {
            var s = capture.Steps[i];
            bool more = replay.Step(i, mutate == null ? null : () => mutate(replay, i - replay.SetupIndex));
            if ((replay.Scroll.Phase == ScrollPhase.Play) != (s.Word(0x32) == 6) && s.Word(0x32) is 5 or 6)
                Fail($"frame {s.Frame}: mode {s.Word(0x32)}, port {replay.Scroll.Phase}");
            if (s.Word(0x32) != 6) { if (!more) break; continue; }
            steps++;
            states.Add($"{ship.State}/{ship.RecoilTimer != 0}");

            string slots = string.Join(" ", Enumerable.Range(0, 5).Select(k => s.Word(0x0330 + 2 * k).ToString("X2")));
            var expect = (Rec: $"{s.Byte(0x1000):X2} {s.Byte(0x1002):X2} {s.Byte(0x1005):X2} {s.Word(0x1006):X4} {s.Word(0x1008):X4} " +
                               $"{s.Word(0x100A):X4} {s.Word(0x100C):X4} {s.Word(0x100E):X4} {s.Byte(0x1010):X2} {s.Byte(0x1011):X2} {s.Word(0x1016):X4}",
                Timers: $"{s.Word(0x0322):X4} {s.Word(0x0324):X4} {s.Word(0x032A):X4} {s.Word(0x60):X4} {s.Word(0x1014):X4} {s.Word(0x0364):X4} {s.Word(0x0328):X4}",
                Slots: slots, Input: $"{s.Word(0x0E70):X4} {s.Word(0x0E7C):X4}",
                Offsets: $"{s.Word(0x84):X4} {s.Word(0x86):X4} {s.Word(0xB8):X4}");
            var got = (Rec: $"{ship.Type:X2} {(byte)ship.State:X2} {ship.Hit:X2} {ship.X:X4} {ship.Y:X4} " +
                            $"{ship.Vx:X4} {ship.Vy:X4} {ship.Slot:X4} {ship.ExplosionStep:X2} {ship.ExplosionRound:X2} {ship.Anim:X4}",
                Timers: $"{ship.RecoilTimer:X4} {ship.BlinkTimer:X4} {ship.Tilt:X4} {ship.Frame:X4} {ship.Glow:X4} {ship.LostSlot:X4} {ship.StageEnd:X4}",
                Slots: string.Join(" ", Enumerable.Range(0, 5).Select(k => replay.Weapons.Slots[k].ToString("X2"))),
                Input: $"{(ushort)replay.Input.Word:X4} {replay.Input.AutoFireCounter:X4}",
                Offsets: $"{replay.Offsets.X:X4} {replay.Offsets.Y:X4} {(ushort)(replay.Offsets.GroundX | replay.Offsets.GroundY << 8):X4}");
            if (expect != got) Fail($"step at frame {s.Frame}:\n  original {expect}\n  port     {got}");

            for (int slot = 0; slot < PlayerObjects.Count; slot++)
            {
                var port = replay.Objects.Slots[slot];
                if (s.Objects.TryGetValue(slot + 1, out var original))
                {
                    live++;
                    kinds.Add(original[0]);
                    var mine = port.ToBytes();
                    mine[5] = original[5];   // the hit byte: $00:E426's (stand-in)
                    if (!mine.AsSpan().SequenceEqual(original))
                        Fail($"frame {s.Frame} slot {slot}:\n  original {Convert.ToHexString(original)}\n  port     {Convert.ToHexString(port.ToBytes())}");
                }
                else if (!port.IsFree) Fail($"frame {s.Frame} slot {slot}: free in the original, port {Convert.ToHexString(port.ToBytes())}");
            }
            if (replay.Sprites.Count > 0 && s.Sprites.Length >= 544)
            {
                spriteSteps++;
                if (SpritesFound(replay.Sprites, s.Sprites)) spritesFound++;
                else if (spriteSteps - spritesFound <= 3) output?.Invoke($"frame {s.Frame}: sprites not found ({replay.Sprites.Count} drawn)");
            }
            if (replay.DebrisSlot >= 0)
            {
                debris++;
                var mine = replay.PoolA.Slots[replay.DebrisSlot].ToBytes();
                if (!s.Objects.TryGetValue(29 + replay.DebrisSlot, out var original) || !mine.AsSpan().SequenceEqual(original))
                    Fail($"frame {s.Frame} debris in pool A slot {replay.DebrisSlot}:\n  original {(original == null ? "free" : Convert.ToHexString(original))}\n  port     {Convert.ToHexString(mine)}");
            }
            if (!more) break;
        }
        failures.AddRange(replay.Mismatches);
        failures.AddRange(replay.RandomMismatches.Select(m => "random state at the object loop, " + m));
        return new Result(failures, steps, live, replay.ShipHits, replay.GroundHits, kinds, states, debris, spriteSteps, spritesFound);
    }

    [SkippableFact]
    public void Stage2ShipAndShotsFollowTheCapture()
    {
        Skip.If(ShipCapture.Stage2() == null, "no captures/stage2-*/stage-6.csv");
        var r = Replay(output: output.WriteLine);
        output.WriteLine($"sprites found in the buffer on {r.SpritesFound} of {r.SpriteSteps} steps");
        output.WriteLine($"{r.Steps} play steps, {r.Live} live records, {r.ShipHits} hits from the capture, {r.GroundHits} ground hits, " +
                         $"{r.Debris} debris, kinds {string.Join(" ", r.Kinds.Select(k => k.ToString("X2")))}, states {string.Join(", ", r.States)}");
        Assert.True(r.Failures.Count == 0, $"{r.Failures.Count}+ mismatches over {r.Steps} play steps:\n" + string.Join("\n", r.Failures.Take(20)));
        Assert.True(r.SpritesFound == r.SpriteSteps && r.SpriteSteps > 20000, $"sprites found on {r.SpritesFound} of {r.SpriteSteps} steps");
        Assert.True(r.Steps > 23000, $"only {r.Steps} play steps");
        Assert.True(r.Live > 50000, $"only {r.Live} live records compared");
        Assert.True(r.GroundHits > 0 && r.Debris > 0, $"{r.GroundHits} ground hits, {r.Debris} debris");
        Assert.Superset(new SortedSet<int> { 4, 5, 7, 8, 9 }, r.Kinds);
        Assert.Superset(new HashSet<string> { "Entering/False", "Flying/False", "Flying/True", "Destroyed/False" }, r.States);
    }

    /// <summary>Mutation check: each small change to the port must show as mismatches.</summary>
    [SkippableTheory]
    [InlineData("pad")]
    [InlineData("shot")]
    [InlineData("ground")]
    public void AChangedPortFailsTheStage2ShipReplay(string mutation)
    {
        Skip.If(ShipCapture.Stage2() == null, "no captures/stage2-*/stage-6.csv");
        var r = mutation == "ground"
            ? Replay(groundOff: true)
            : Replay((replay, step) =>
            {
                if (mutation == "pad" && step == 3000) replay.Input.Carry(replay.Input.Word ^ Pad.Up, replay.Input.Held);
                if (mutation == "shot" && step == 4000 && replay.Objects.Slots.FirstOrDefault(o => !o.IsFree) is { } shot) shot.X += 0x100;
            });
        Assert.NotEmpty(r.Failures);
    }
}
