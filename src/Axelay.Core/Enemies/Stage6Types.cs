using Axelay.Core.Objects;
using Axelay.Core.Stage;

namespace Axelay.Core.Enemies;

/// <summary>
/// Stage 6's own types (docs/stage6-findings.md section 13), ported one by one and checked by the stage 6 replay
/// (Stage6StageRunReplayTests). A side view like stages 2 and 4 (built beside <see cref="Stage2Types"/>'s shared types).
/// Record fields as in <see cref="Stage1Types"/>: +06 X, +08 Y, +0A vx, +0C vy, +0E A, +10 B, +12 C, +14 D, +16 E.
/// Only the records are compared; the sprite calls are left to the renderer step (12am).
/// </summary>
public sealed partial class Stage6Types
{
    private readonly EnemySystem _e;
    private readonly IReadOnlyList<int> _hullLists, _waveTypes;

    /// <summary>The script position $080C (the hulls time themselves by it).</summary>
    public Func<ushort> StagePosition { get; set; } = () => 0;

    public Stage6Types(EnemySystem enemies)
    {
        _e = enemies;
        _hullLists = enemies.Data.Table("hull95Lists");
        _waveTypes = enemies.Data.Table("wave95Types");
        _waveMisc = enemies.Data.Table("wave95Misc");
        _delays = enemies.Data.Table("delaysEFA5");
        _paths = enemies.Data.Table("paths33");
        _beam = enemies.Data.Table("beam22");
        _lifts = enemies.Data.Table("lifts23");
        _hatch = enemies.Data.Table("hatchD6");
        _hatchPictures = enemies.Data.Tables?.ContainsKey("hatchPictures") == true ? enemies.Data.Table("hatchPictures") : null;
        _machineTiles = enemies.Data.Table("machine24");
        _clawLinks = enemies.Data.Table("links2F");
        _machineColours = enemies.Data.Tables?.ContainsKey("flash24") == true ? enemies.Data.Table("flash24") : null;
        InitBoss();
        _e.RegisterInit(Hull, InitHull);
        _e.RegisterEnemy(0xCA, StepCA);
        _e.RegisterEnemy(0xCB, StepCB);
        _e.RegisterEnemy(0xCC, StepCC);
        _e.RegisterEnemy(0xCD, StepCD);
        _e.RegisterEnemy(0xCE, StepCE);
        _e.RegisterEnemy(0xD0, StepD0);
        _e.RegisterInit(Diver, InitCF);
        _e.RegisterEnemy(Diver, StepCF);
        _e.RegisterBullet(Spray, Step37);
        _e.RegisterBullet(Missile, Step36);
        _e.RegisterBullet(Smoke, Step39);
        _e.RegisterBullet(GunShot, Step32);
        _e.RegisterInit(Walker, Init74);
        _e.RegisterEnemy(Walker, Step74);
        _e.RegisterInit(Flyer, InitB9);
        _e.RegisterEnemy(Flyer, StepB9);
        // $1B: some turrets are made by the machine group $24 ($05:B7AE, 12ak) with +12/+14 left over; findings section 14
        _e.RegisterInit(Turret, Init1B);
        _e.RegisterEnemy(Turret, Step1B);
        _e.RegisterInit(Carrier, Init1A);
        _e.RegisterEnemy(Carrier, Step1A);
        _e.RegisterEnemy(Rocket, Step1C);
        _e.RegisterInit(Emitter, Init33);
        _e.RegisterEnemy(Emitter, Step33);
        _e.RegisterEnemy(PathCraft, Step34);
        _e.RegisterInit(Dropship, InitB6);
        _e.RegisterEnemy(Dropship, StepB6);
        // $C4 (the hopper; step 12aj2)
        _e.RegisterInit(Hopper, InitC4);
        _e.RegisterEnemy(Hopper, StepC4);
        // $22 (the swinging beam; its links, type $01, are records the enemy loop skips: registered so replays compare them)
        _e.RegisterInit(Beam, Init22);
        _e.RegisterEnemy(Beam, Step22);
        _e.RegisterEnemy(Link, (_, _) => After.Keep);
        // $23 (the press)
        _e.RegisterInit(Press, Init23);
        _e.RegisterEnemy(Press, Step23);
        // $C6 (the piston)
        _e.RegisterInit(Piston, InitC6);
        _e.RegisterEnemy(Piston, StepC6);
        // $D6 (the hatch)
        _e.RegisterInit(Hatch, InitD6);
        _e.RegisterEnemy(Hatch, StepD6);
        // $D7 (the second hatch) and its missile $E2
        _e.RegisterInit(Hatch2, InitD7);
        _e.RegisterEnemy(Hatch2, StepD7);
        _e.RegisterEnemy(Homer, StepE2);
        _e.RegisterInit(Flash, InitC7);
        _e.RegisterEnemy(Flash, StepC7);
        // $B7 (the pincer) and its arms $B8
        _e.RegisterInit(Pincer, InitB7);
        _e.RegisterEnemy(Pincer, StepB7);
        _e.RegisterEnemy(Arm, StepB8);
        // pool A $29 and $2A (the dropship pieces)
        _e.RegisterBullet(PieceA, Step29);
        _e.RegisterBullet(PieceB, Step2A);
        // pool A $03 (a beam of segments)
        _e.RegisterBullet(Trail, Step03);
        // the machine group
        _e.RegisterInit(Machine, Init24);
        _e.RegisterEnemy(Machine, Step24);
        _e.RegisterEnemy(Claw, Step2F);
        _e.RegisterEnemy(MachineGun, StepMachineGun);
        _e.RegisterEnemy(Well, Step2D);
        _e.RegisterBullet(HopperShot, StepShot33);
        // $C3 (the gun) and its shot $31
        _e.RegisterBullet(CarrierShot, StepShot31);
        _e.RegisterInit(Gun, InitC3);
        _e.RegisterEnemy(Gun, StepC3);
        // $93 (the burst blast of explosion kind 7)
        _e.RegisterEnemy(Burst93, StepBurst93);
        Window.Reset();
    }

    private readonly IReadOnlyList<int> _waveMisc, _delays, _paths, _beam, _lifts, _hatch;

    // ---- type $95: the two hulls (M5 step 12aj) ----
    // Not pool records: two 24-byte records at $0618 and $0630 that the stage routine's gate 1 ($00:D0EE) steps while $0600 = $95 ($00:D0FA).
    // Each moves up or down and keeps its distance to the other, writes the height of its picture ($0618: $0602, $0630: $0604: $70 - its
    // nine-bit height) and, as it comes in from the right, releases the opening wave ($CA-$D0) from its list.

    public const int Hull = 0x95;
    private const int ListA = 0xF1FF, ListB = 0xF251;   // $01:F1FF and $01:F251, the pack's "hull95Lists" from $F1FF

    /// <summary>The two hull records ($0618, $0630).</summary>
    public ObjectRecord[] Hulls { get; } = [new(), new()];

    /// <summary>$0604: the second hull's picture height (the renderer's; the capture does not log it).</summary>
    public ushort Height0604 { get; private set; }

    private static ushort HullAddress(int k) => (ushort)(k == 0 ? 0x0618 : 0x0630);

    // $03:F970: the argument's low byte bit 7 picks the hull at $0630 (vy $40) over $0618 (vy $90); its height is the other's, 256 lines
    // away (the ninth bit +16 flipped), going up when the other is above the middle; bit 6: height $4000 and the second list
    private void InitHull(ScriptRecord record)
    {
        int low = record.Argument & 0xFF;
        int k = (low & 0x80) != 0 ? 1 : 0;
        var me = Hulls[k];
        var other = Hulls[1 - k];
        ushort vy = (ushort)(k == 1 ? 0x40 : 0x90);
        me.Vy = vy;
        me.A = (ushort)low;
        me.X = 0xFFFF;
        int a = (other.E & 0xFF) << 8 | other.Y >> 8;
        me.Y = (ushort)((a & 0xFF) << 8 | a >> 8);
        me.E = (ushort)((a >> 8 & 1) ^ 1);
        if ((short)(a - 0x80) < 0) me.Vy = (ushort)-vy;
        me.Kind = (ushort)record.Type;
        me.Size = 2;
        me.Hit = 0;
        me.Vx = 0;
        if ((low & 0x40) != 0) { me.Y = 0x4000; me.B = ListB; }
        else me.B = ListA;
        me.C = StagePosition();
        me.D = 0x200;
    }

    /// <summary>$00:D0FA: both hulls' steps, from the stage routine's gate 1 while $0600 = $95.</summary>
    public void StepHulls()
    {
        Released.Clear();
        StepHull(0);
        StepHull(1);
    }

    /// <summary>The records the hulls released this step (slot in pool B), for the replay's checks.</summary>
    public List<int> Released { get; } = [];

    /// <summary>$03:FE07: a wave record whose +0A is <paramref name="hullAddress"/> died: the hull's word +04 counts down; at 0 the hull scores
    /// (its death table entry, $04:B6FA) and stops moving up and down (its step clears vy).</summary>
    public void HullLosesPart(ushort hullAddress)
    {
        var h = Hulls[hullAddress == 0x0618 ? 0 : 1];
        int left = ((h.Hit << 8 | h.Size) - 1) & 0xFFFF;
        h.Size = (byte)left;
        h.Hit = (byte)(left >> 8);
        if (left == 0) _e.AddScore(_e.Data.DeathOf(Hull).Score);
    }

    // $03:F9F8
    private void StepHull(int k)
    {
        var r = Hulls[k];
        var other = Hulls[1 - k];
        if (r.Kind == 0) return;
        if (r.Size == 0 && r.Hit == 0) r.Vy = 0;
        if ((ushort)(StagePosition() - r.C) >= 0x300) { r.Kind = 0; r.Mode = 0; return; }   // its time is over
        int mine = ((r.E & 1) << 8 | r.Y >> 8) >> 1, theirs = ((other.E & 1) << 8 | other.Y >> 8) >> 1;
        int diff = (theirs - mine) & 0xFF;
        bool carry = (r.Vy & 0x8000) != 0 ? diff >= 0xD0 : diff >= 0x40;   // the compare's carry (distance at least $40 going down, $D0 going up); the move takes it in (no CLC)
        if ((r.Vy & 0x8000) != 0 == carry) { r.Vy = (ushort)-r.Vy; r.D = 0x200; }   // going up with the carry set or down without it: turn
        _e.MoveWithVelocityWide(r, carry ? 1 : 0);   // $02:AF64
        ushort height = (ushort)(0x70 - ((r.E & 0xFF) << 8 | r.Y >> 8));
        if ((r.A & 0x80) != 0) Height0604 = height;
        else _e.HScroll!.Quarter = height;   // $0602
        if (r.B != 0)
        {
            int p = r.B - ListA;
            if ((((0x80 - (r.X >> 8)) - _hullLists[p]) & 0x80) == 0)   // 8-bit: the hull has come far enough in for the entry
            {
                int s = _e.PoolB.AllocateFromEnd();   // $03:FB14
                if (s < 0) p += 4;
                else
                {
                    var n = _e.PoolB.Slots[s];
                    n.X = (ushort)(0x9000 | ((r.X & 0x80) != 0 ? 0x80 : 0));
                    n.Vy = (ushort)(sbyte)_hullLists[p + 1];
                    n.Kind = (ushort)_hullLists[p + 2];
                    int t = (n.Kind - 0xCA) * 6;
                    n.D = (ushort)(_waveTypes[t] | _waveTypes[t + 1] << 8);
                    n.C = (ushort)(_waveTypes[t + 2] | _waveTypes[t + 3] << 8);
                    int hp = _e.ScaleHitPoints(_waveTypes[t + 4]);
                    n.Size = (byte)hp;
                    n.Hit = (byte)(hp >> 8);
                    n.A = (ushort)((r.A & 0xFF00) | ((r.A | _hullLists[p + 3]) & 0xFF));
                    n.B = 0;
                    n.Vx = HullAddress(k);
                    Released.Add(s);
                    p += 4;
                }
                r.B = (ushort)(_hullLists[p] == 0 && _hullLists[p + 1] == 0 ? 0 : ListA + p);
            }
        }
        r.Mode = 0;   // $02:ACC9 with no hitbox
    }

    // ---- the opening wave $CA-$D0 (M5 step 12aj): pool-B records the hulls release, parts of a hull ----
    // They share one family of routines ($03:FB20-$FFD4): each rides on its hull (+0A = the hull's address, vy = its height offset on the hull),
    // and when the hull has lost its parts (its word +04 = 0) they leave or burst. The pictures ($54, the bank $1B pieces $03:EB3F) are the
    // renderer's (12am); only the records are ported here.

    private ObjectRecord HullOf(ObjectRecord r) => Hulls[r.Vx == 0x0630 ? 1 : 0];

    private static bool HullAlive(ObjectRecord h) => h.Size != 0 || h.Hit != 0;

    private static int Apart(int a, int b) { int d = (ushort)(a - b); return (d & 0x8000) != 0 ? (ushort)-d : d; }   // 16-bit: $8000 stays $8000

    // $03:FD5D: X moves with the scenery ($7A); the height is the hull's nine-bit height plus vy (the record's offset on the hull), +16 its ninth bit
    private ObjectRecord Follow(ObjectRecord r)
    {
        r.X = (ushort)(r.X + _e.Offsets.ShiftX);
        var h = HullOf(r);
        int sum = (((h.E & 0xFF) << 8 | h.Y >> 8) + r.Vy) & 0xFFFF;
        r.Y = (ushort)((sum & 0xFF) << 8 | sum >> 8);
        r.E = (ushort)(sum >> 8 & 1);
        return h;
    }

    // $03:FC8F (after its $FD5D): the hull gone: off at X $7800 ($03:FEBD), else 1 in 32 it bursts ($03:FB20); then this step's damage
    // (destroyed: its death table's score, $04:B6FA, and the burst; hit: sound 3); $03:FCC0 the bounds and the hitbox +12
    private After Live(ObjectRecord r, ObjectRecord hull, int? picture = null)
    {
        if (!HullAlive(hull))
        {
            if (r.X >= 0x7800) return After.Free;
            if ((_e.Rng.Next() & 0x1F) == 0) return Wrecked(r);
        }
        if (r.Hit != 0)
        {
            if (EnemySystem.TakeDamage(r)) { _e.AddScore(_e.Data.DeathOf(r.Kind).Score); return Burst(r); }   // $03:FB34
            _e.Sounds.Add(3);
        }
        return Bounds(r, picture ?? r.D);
    }

    // $03:FCC0: freed at X $E000-$E7FF; $02:ACC9 with the hitbox +12; shown, its picture +14 ($54, set at $03:FC8B) is drawn ($03:FCD8: $02:B143)
    private After Bounds(ObjectRecord r, int picture)
    {
        if (r.X >= 0xE000 && r.X < 0xE800) return After.Free;
        if (EnemySystem.Show(r, r.C) && picture != 0) _e.Sprites?.DrawFlatAll(picture, r.X, r.Y >> 8);
        return After.Keep;
    }

    // $03:FB20: the hull is gone: above the screen (+16, or Y from $E000) it is freed, else it bursts
    private After Wrecked(ObjectRecord r)
    {
        if (r.E != 0 || r.Y >= 0xE000) return After.Free;
        return Burst(r);
    }

    // $03:FB3A: with +0E bits 2-5 a hull piece is drawn over ($1B:F1F9, $03:EB3F: picture), sound $45 and a large blast ($02:BD0B); else a small one ($02:BCC4)
    private After Burst(ObjectRecord r)
    {
        if ((r.A & 0x3C) != 0)
        {
            DrawHullPiece(r, _e.HullPiece(r.A & 0x3C));
            _e.Sounds.Add(0x45);
            return _e.Explode(r, 3);
        }
        return _e.Explode(r, 1);
    }

    // $03:FFAF -> $04:B84C: the tilemap word under the part (X - $800, the nine-bit height - 8) on its hull's layer (+0E bit 7: BG2 with
    // $0604/$1E24, else BG1 with $0602/$1E20), in the 64 x 64 map (bit 11 the lower screens, bit 10 the right ones); then $03:EB3F
    private void DrawHullPiece(ObjectRecord r, int piece, int xOffset = 0x800)   // ($03:FFB7: X - $400, the hatches $CE)
    {
        bool bg2 = (r.A & 0x80) != 0;
        int v = bg2 ? Height0604 : _e.HScroll!.Quarter, h = bg2 ? _e.Scroll!.Bg2.Position : _e.Scroll!.Bg1.Position;
        _e.Scratch94 = (ushort)h;   // $04:B857 ($03:EB73 writes over it for each drawn row)
        int y = ((r.E & 0xFF) << 8 | r.Y >> 8) - 8 & 0xFFFF;
        int rows = (y + v) & 0x1F8;
        int rowWord = (rows >> 8 & 1) * 0x800 + (rows & 0xFF) * 4;
        int x = (r.X - xOffset) & 0xFFFF;
        int swapped = (x & 0xFF) << 8 | x >> 8;
        int a = ((swapped << 1) + h + (swapped >> 15 & 1)) & 0xFFFF;
        int columnWord = (a >> 8 & 1) * 0x400 + ((a & 0xFF) >> 3);
        if (Environment.GetEnvironmentVariable("AXELAY_PIECES") == "1") Console.WriteLine($"piece clock {_e.Clock} kind {r.Kind:X2} +0E {r.A:X2} X {r.X:X4} Y {r.Y:X4} piece {piece:X4} layer {(bg2 ? 2 : 1)} word {rowWord + columnWord:X4}");   // (debug aid)
        _e.DrawHullPiece(bg2 ? 1 : 0, piece, rowWord + columnWord);
    }

    // type $CB, $03:FE21: a hull part; destroyed ($03:FE07) it counts its hull's parts down and keeps its record as a wreck (+04 = 0) that smokes
    private After StepCB(int slot, ObjectRecord r)
    {
        if (r.Size == 0 && r.Hit == 0) return WreckCB(r);
        int picture = 0xC4FB + (((r.A & 3) << 1 | (r.Hit != 0 ? 1 : 0)) << 2);   // $03:FE25: its picture ($54) by +0E and the high byte of +04, taken before the damage
        if (r.Hit != 0)
        {
            if (EnemySystem.TakeDamage(r))
            {
                HullLosesPart(r.Vx);
                r.Size = 0;
                r.Hit = 0;
                r.Mode = 0;
                return _e.Die(slot, r);   // its death entry keeps the record
            }
            _e.Sounds.Add(9);
        }
        return Live(r, Follow(r), picture);
    }

    // $03:FE52: the wreck rides on; every 4th step, while on screen, a smoke puff (pool A $39) above it
    private After WreckCB(ObjectRecord r)
    {
        Follow(r);
        r.B++;
        if ((r.B & 3) == 0 && r.E == 0)
        {
            int y = r.Y + 0x800;
            if (y < 0xF000)
            {
                int s = _e.PoolA.Allocate();   // $02:AE71
                if (s >= 0)
                {
                    var n = _e.PoolA.Slots[s];
                    n.Kind = Smoke;
                    int k = _e.Rng.Next() & 0x0F;
                    int v = (k - 0x0C) & 0xFFFF;   // swapped into the high byte, with the subtraction's carry
                    n.X = (ushort)(((v << 8 | v >> 8) & 0xFFFF) + r.X + (k >= 0x0C ? 1 : 0));
                    n.Y = (ushort)y;
                    n.Vx = (ushort)((_e.Rng.Next() & 0x7F) + 0x30);
                    n.Vy = 0xFE00;
                    n.A = 0x1C;
                }
            }
        }
        return EnemySystem.OffSideScreen(r) ? After.Free : After.Keep;
    }

    /// <summary>Pool A $39: the hull wreck's smoke.</summary>
    public const int Smoke = 0x39;

    // pool A $39, $03:CE0C: the hull wreck's smoke ($CB): moves ($02:AF18), freed at Y $F000 or when its count +0E runs out; drawn as the
    // small blast's frames by the count ($8C3D - (+0E & $FC), $02:B19B)
    private After Step39(int slot, ObjectRecord r)
    {
        _e.MoveWithVelocity(r, 0);
        if (r.Y >= 0xF000) return After.Free;
        if (--r.A == 0) return After.Free;
        _e.Sprites?.DrawFirstFlat(0x8C3D - (r.A & 0xFC), r.X, r.Y);
        return After.Keep;
    }

    /// <summary>The laser $CA's picture state: the word written to $2126/$2127 (window 1's left edge in the low byte, its right edge in the high byte: $00FF
    /// empty, else 0 to the laser's X, (X << 1) & $FF00) and the fixed-colour HDMA table
    /// $0930/$0932 (top and bottom line halves) and $0934 (the band's height) the beam writes; $3E = $8004 when it fires. For the renderer.</summary>
    public (int Window, int Top, int Bottom, int Height, bool Fired) Laser { get; private set; } = (0xFF, 0, 0, 0, false);

    // type $CA, $03:FB62: a laser on the hull. +10 the phase: 0 waits for the ship within $30 lines, 1 charges ($20 steps, sparks on
    // its left), 2 fires ($40 steps: the beam's band, the ship hit when it is left of the laser within 8 lines and the band is 6 high), 3 rests $30 steps
    private After StepCA(int slot, ObjectRecord r)
    {
        var laser = Laser;
        switch (r.B)
        {
            case 0:   // $03:FC28
                if (r.E == 0 && (r.X & 0x8000) == 0 && Apart(_e.Ship.Y, r.Y) < 0x3000) { r.B++; r.D = 0x20; }
                break;
            case 1:   // $03:FBF5
            {
                ushort x = r.X;
                ushort left = (ushort)(x - 0x0C00);
                if ((left & 0x8000) == 0)
                {
                    r.X = left;
                    _e.Effects?.Throw(r.X, r.Y, (_e.Rng.Next() & 0x1F) + 0xB0);   // $00:C65C
                    r.X = x;
                }
                if (--r.D == 0) { laser.Fired = true; _e.Sounds.Add(7); r.B++; r.D = 0x40; }
                break;
            }
            case 2:   // $03:FB86
                if (--r.D == 0) { r.B++; r.D = 0x30; break; }
                if (r.E != 0 || (r.X & 0x8000) != 0) { laser.Window = 0xFF; break; }
                laser.Window = (r.X << 1) & 0xFF00;   // $03:FB95
                int a = (0x40 - r.D) & 0xFF;
                if (a >= 0x20) a = r.D & 0xFF;
                a >>= 1;
                if (a >= 8) a = 8;
                int b = ((r.Y >> 8) - (a >> 1)) & 0xFF;
                laser.Height = a;
                laser.Top = b >> 1;
                laser.Bottom = (b >> 1) + (b & 1);
                if (a >= 6 && _e.Ship.X < r.X && Apart(_e.Ship.Y, r.Y) < 0x800) _e.Ship.Hit = 1;
                break;
            default:   // $03:FB74
                if (--r.D == 0) r.B = 0;
                else laser.Window = 0xFF;
                break;
        }
        Laser = laser;
        // $03:FC4A
        var hull = Follow(r);
        if (!HullAlive(hull))
        {
            if (r.X >= 0x7800) return After.Free;
            if ((_e.Rng.Next() & 0x0F) == 0) return Wrecked(r);
        }
        int picture = 0xC513;   // $03:FC68 (hit: $C517)
        if (r.Hit != 0)
        {
            if (EnemySystem.TakeDamage(r)) { Laser = Laser with { Window = 0xFF }; return _e.Die(slot, r); }
            _e.Sounds.Add(8);
            picture = 0xC517;
        }
        return Bounds(r, picture);
    }

    // type $CC, $03:FCE4: a gun; at random (the mask by difficulty), on even counts of +0E plus the angle's carry, it fires pool A $32 along
    // its angle +11; every 16 steps it aims (+11 = the angle to the ship, $02:BAAD) and picks its frame (+14, picture)
    private After StepCC(int slot, ObjectRecord r)
    {
        if (r.E == 0)
        {
            int d = _e.Difficulty & 3;
            if ((_e.Rng.Next() & _waveMisc[d] & 0xFF) == 0)
            {
                int carry = ((r.B + 0x4000) & 0xFFFF) >> 15;
                if (((r.A + carry) & 1) == 0)
                {
                    int s = _e.SpawnBullet(GunShot, r);   // $03:B203
                    if (s >= 0)
                    {
                        var b = _e.PoolA.Slots[s];
                        (b.Vx, b.Vy) = _e.Tables.VelocityBBAE(r.B >> 8);   // $03:BDA7
                        b.E = 0;
                    }
                }
            }
        }
        r.B = (ushort)(r.B & 0xFF00 | (r.B + 1) & 0xFF);
        if ((r.B & 0x0F) == 0)
        {
            int angle = _e.AngleToShipWide(r) & 0xFF;
            r.B = (ushort)(angle << 8 | r.B & 0xFF);
            int p = 20 + 2 * (r.A & 1);
            r.D = (ushort)((_waveMisc[p] | _waveMisc[p + 1] << 8) + _waveMisc[4 + (angle >> 4)]);
        }
        return Live(r, Follow(r));
    }

    // type $CD, $03:FD7D: a launcher; when its delay +10 has run out and it is on screen it sends a pool-A $36 (a homing missile) up
    // (+0E bit 0: down) and waits the delay by difficulty
    private After StepCD(int slot, ObjectRecord r)
    {
        if (r.B != 0) r.B--;
        else if (r.E == 0 && (r.X & 0x8000) == 0)
        {
            int s = _e.PoolA.Allocate();   // $02:AE71
            if (s >= 0)
            {
                var n = _e.PoolA.Slots[s];
                n.Kind = Missile;
                n.X = r.X;
                n.Y = (ushort)(r.Y - 0x10);
                n.E = 0;
                n.B = 0x20;
                n.Vx = 0;
                if ((r.A & 1) != 0) { n.Vy = 0x0200; n.A = 0x80; }
                else { n.Vy = 0xFE00; n.A = 0; }
                n.Mode = 2;
                n.Size = 0x0A;
                n.Hit = 0;
                r.B = (ushort)_waveMisc[24 + (_e.Difficulty & 3)];
            }
        }
        r.D = (ushort)(((r.A & 1) != 0 ? 0xC54B : 0xC543) + ((short)(r.B - 8) < 0 ? 4 : 0));   // its frame (picture)
        return Live(r, Follow(r));
    }

    // type $CE, $03:FEFA: a hatch; on its first step and at counts $80, $30, $21 a hull piece is drawn ($1B:F19B, $F199, $F19B, $F19D:
    // closed, open, closed, opening; $03:FFB7 places it at X - $400); below $21, every 8th count while on screen, it lets out a $CF (pool B);
    // +10 counts down from $90. The hull gone or destroyed: $03:FEC3
    private After StepCE(int slot, ObjectRecord r)
    {
        var hull = Follow(r);
        if (!HullAlive(hull)) return LeaveCE(slot, r);
        if (r.Hit != 0)
        {
            if (EnemySystem.TakeDamage(r)) return LeaveCE(slot, r);
            _e.Sounds.Add(3);
        }
        if (r.X >= 0xA000) return After.Free;
        int count = r.B;
        if (count == 0)
        {
            DrawHullPiece(r, _e.HullPieceWord(0xF19B), 0x400);
            r.B = 0x90;
            count = 0x90;
        }
        r.B--;
        int? piece = count switch { 0x80 => 0xF199, 0x30 => 0xF19B, 0x21 => 0xF19D, _ => null };
        if (piece is { } p) DrawHullPiece(r, _e.HullPieceWord(p), 0x400);
        else if (count < 0x21 && (count & 7) == 0 && (r.X & 0x8000) == 0)
        {
            int s = _e.PoolB.Allocate();   // $02:AEAD
            if (s >= 0)
            {
                var n = _e.PoolB.Slots[s];
                n.Kind = Diver;
                n.Size = 8;
                n.Hit = 0;
                n.A = 0;
                n.B = 0x40;
                n.X = r.X;
                n.Y = r.Y;
                n.E = r.E;
                n.Vx = 0x180;
                n.Vy = 0x300;
            }
        }
        EnemySystem.Show(r, 0x140A);
        return After.Keep;
    }

    // $03:FEC3: off to the right (X $8000-$9FFF) its hit points go; else the wreck piece is drawn ($1B:F19F + 2 x (+0E & 1)) and it dies
    // (or is freed when it rides above the screen: +16, or Y from $E000)
    private After LeaveCE(int slot, ObjectRecord r)
    {
        if (r.X >= 0x8000 && r.X < 0xA000) { r.Size = 0; r.Hit = 0; return After.Keep; }
        DrawHullPiece(r, _e.HullPieceWord(0xF19F + 2 * (r.A & 1)), 0x400);
        if (r.E == 0 && r.Y < 0xE000) return _e.Die(slot, r);
        return After.Free;
    }

    // type $D0, $03:FFD4: a plain hull part (no picture of its own)
    private After StepD0(int slot, ObjectRecord r) => Live(r, Follow(r));

    // type $CF, init $03:D133: the common init (kind $12), then +16 = 0, +0E = 1 (past the dive), vx $FE80, vy 0
    private void InitCF(ScriptRecord record)
    {
        int s = _e.CreateOfKind(0x12, record);
        if (s < 0) return;
        var r = _e.PoolB.Slots[s];
        r.E = 0;
        r.A = 1;
        r.Vx = 0xFE80;
        r.Vy = 0;
    }

    // type $CF, $03:D151: a diver. +0E = 0 (let out by a hatch $CE): it dives, vx and vy - 8 a step, for +10 steps. Then +0E counts up:
    // every 4th count it steers towards mid-height ($03:D2F5), from count 6 it waits +10 steps and fires a pool-A $37 at the ship when
    // the scratch $94 is negative (it last steered against its motion) and the difficulty is not 0; the wait becomes $01:EFA5[difficulty]
    private After StepCF(int slot, ObjectRecord r)
    {
        if (r.Hit != 0)
        {
            if (EnemySystem.TakeDamage(r)) return _e.Die(slot, r);
            _e.Sounds.Add(3);
        }
        int carry;   // what is left in the carry for the move $02:AF64
        if (r.A == 0)
        {
            r.Vy = (ushort)(r.Vy - 8);
            if (--r.B == 0) r.A++;
            carry = r.Vx >= 8 ? 1 : 0;   // the add of $FFF8
            r.Vx = (ushort)(r.Vx - 8);
        }
        else
        {
            r.A++;
            if ((r.A & 3) == 0) SteerCF(r);
            carry = 0;   // the compare with 6
            if (r.A >= 6)
            {
                carry = 1;
                bool fired = false;
                if (r.B != 0) r.B--;
                else if (r.E == 0 && (_e.Scratch94 & 0x8000) != 0 && _e.Difficulty != 0)
                {
                    int s = _e.SpawnBullet(Spray, r);   // $03:B203
                    if (s >= 0)
                    {
                        var b = _e.PoolA.Slots[s];
                        b.E = 0;
                        (b.Vx, b.Vy) = _e.Tables.VelocityE129(_e.AngleToShipWide(b) & 0xFF);   // $02:BAAD, $03:BD98
                        b.A = 0;
                        b.B = 0x40;
                        r.B = (ushort)(_delays[_e.Difficulty & 3] & 0xFF);
                        fired = true;
                        carry = 0;   // left by $02:BBC7's table address
                    }
                }
                if (!fired) r.A = 2;
            }
        }
        _e.MoveWithVelocityWide(r, carry);   // $02:AF64
        if (r.X >= 0xE000) return After.Free;
        if (EnemySystem.Show(r, 0x0C06)) _e.Sprites?.DrawFlatAll(0xC593 + (r.A << 2 & 0x1C), r.X, r.Y >> 8);   // $02:B143
        return After.Keep;
    }

    // $03:D2F5: towards mid-height: $90 = $4000 - the nine-bit height halved, $94 = $90 xor vy; against its motion (or when |$90| is at
    // least 4 x |vy|) vy moves $10 towards $90
    private void SteerCF(ObjectRecord r)
    {
        int half = ((r.E & 1) << 15 | r.Y >> 1) & 0xFFFF;
        int toMiddle = (0x4000 - half) & 0xFFFF;
        _e.Scratch94 = (ushort)(toMiddle ^ r.Vy);
        if ((_e.Scratch94 & 0x8000) == 0)
        {
            int speed = Math.Abs((int)(short)r.Vy) << 2 & 0xFFFF;
            int distance = Math.Abs((int)(short)toMiddle) & 0xFFFF;
            if (distance < speed) return;
        }
        r.Vy = (ushort)(r.Vy + ((toMiddle & 0x8000) != 0 ? -0x10 : 0x10));
    }

    /// <summary>Pool A $37: the diver's shot.</summary>
    public const int Spray = 0x37;

    // pool A $37, $03:D20C: the diver's shot. vy + $20 a step up to $180 (at the limit with +16 set it is freed); moves ($02:AF18, the
    // carry left by the limit's compare); freed at Y $F000 or X $9000. +0E = 0: a ball for +10 steps (+12 counts its frame), then +0E = 1
    // and $20 steps of spray: every 4th clock sound 5, on even counts of +12 four sparks around it, each from two random numbers
    // ($03:D295: X + 2 (r & $070F) - $070F, Y + 2 (r & $0F00 | the byte $8F) - ($0F00 | $8F); the spark's Y stays in $94)
    private After Step37(int slot, ObjectRecord r)
    {
        int vy = (r.Vy + 0x20) & 0xFFFF;
        int carry = 0;
        if (vy < 0x180) r.Vy = (ushort)vy;
        else
        {
            if (r.E != 0) return After.Free;
            carry = 1;
        }
        _e.MoveWithVelocity(r, carry);   // $02:AF18
        if (r.Y >= 0xF000 || r.X >= 0x9000) return After.Free;
        if (r.A == 0)
        {
            if (--r.B == 0) { r.A++; r.B = 0x20; }
            r.C++;
            _e.Sprites?.DrawFlatAll(0xC5AF + (r.C & 0x1C), r.X, r.Y >> 8);   // $02:B143
            return After.Keep;
        }
        if (--r.B == 0) return After.Free;
        if ((_e.Clock & 3) == 0) _e.Sounds.Add(5);
        r.C++;
        int count = r.C;   // $9A
        _e.Scratch9A = (ushort)count;
        if ((count & 1) != 0) return After.Keep;
        const int maskX = 0x070F, maskY = 0x0F00 | Byte8F;   // $90, and the word at $8F (its high byte is $90's low byte)
        for (int n = 0; n < 4; n++)
        {
            _e.Rng.Next();
            int x = (2 * (_e.Rng.State & maskX) - maskX + r.X) & 0xFFFF;
            _e.Rng.Next();
            int y = (2 * (_e.Rng.State & maskY) - maskY + r.Y) & 0xFFFF;
            _e.Scratch94 = (ushort)y;
            count++;
            _e.Sprites?.DrawFirstFlat(0xC5CF + (count << 1 & 0x0C), (ushort)x, (ushort)y);   // $02:B19B
        }
        _e.Scratch9A = (ushort)count;
        return After.Keep;
    }

    // The direct-page byte $8F the spark's Y mask reads: never written in the rerun of frames 101,999-102,517, and every spark's Y low
    // byte equals its spray's there (Hypothesis: 0 through the stage)
    private const int Byte8F = 0;

    /// <summary>Pool A $32 ($CC's shot), pool A $36 ($CD's missile), pool B $CF (what $CE lets out).</summary>
    public const int GunShot = 0x32, Missile = 0x36, Diver = 0xCF;



    // ---- type $74: the walker (M5 step 12aj) ----
    // Two linked pool-B records (init $03:CE32): the higher one (state 0, $03:CE89) is the body on two legs, the lower one (state 1,
    // $03:CF61; +10 = the body's address) its searchlight, which sweeps a wedge of colour window +0E & $0F towards the ship.

    public const int Walker = 0x74;

    /// <summary>The window table the searchlight draws its wedge into ($03:B2CE, emptied by $03:B500); the renderer's (step 12am).</summary>
    public ColourWindow Window { get; } = new();

    private int _footing;   // $96: the low three bits of the planted foot's height, the anchor's tie-break within a step
    private readonly ObjectRecord _foot = new();   // the pseudo-record $8C at the foot ($04:B786 reads it)

    // $03:CE32: two records of kind 6 ($03:B613): X $B000, still, 48 hit points, +0E = the argument's high byte; the lower one
    // becomes the light (+0F = 1, +16 = $10 its beam's width, +10 = the body's address). With no room for the second, the first
    // walks alone
    private void Init74(ScriptRecord record)
    {
        int first = -1;
        while (true)
        {
            int s = _e.CreateOfKind(6, record);
            if (s < 0) return;
            var r = _e.PoolB.Slots[s];
            r.X = 0xB000;
            r.Vx = r.Vy = 0;
            r.Size = 0x30;
            r.Hit = 0;
            r.A = (ushort)(record.Argument >> 8 & 0xFF);
            r.B = r.C = r.D = r.E = 0;
            if (first < 0) { first = s; continue; }
            var light = _e.PoolB.Slots[Math.Min(first, s)];
            light.A |= 0x100;
            light.E = 0x10;
            light.B = (ushort)_e.PoolB.AddressOf(Math.Max(first, s));
            return;
        }
    }

    private After Step74(int slot, ObjectRecord r) => (r.A >> 8 & 0xFF) == 0 ? StepWalker(r) : StepLight(slot, r);   // $01:EFA1 by +0F

    // $03:D041: the sine and cosine of an angle ($02:BAA4) x 4, their high bytes: a leg segment's X step (low byte) and Y step (high)
    private int Segment(int angle)
    {
        int Step(int a) => (_e.Tables.SineE329[a & 0xFF] << 2 & 0xFFFF) >> 8;
        return Step(angle) | Step(angle - 0x40) << 8;
    }

    // $03:D027: a leg at walk angle a: the knee's angles ($03:F807), the thigh along the second, the shin along their sum
    private (int Thigh, int Shin, int Sum) Leg(int a)
    {
        int angles = Stage2Boss.KneeAngles(a), knee = (angles >> 8 | angles << 8) & 0xFFFF;   // the register as $03:F807 leaves it (the boss stores it swapped)
        int sum = (knee & 0xFF) + (knee >> 8) & 0xFF;
        return (Segment(knee >> 8), Segment(sum), sum);
    }

    // $03:CE89: the body. The walk angle +16 runs on by $150 a step, or, while the section is its own ($0600 = $74), by 4 x (X high
    // byte - $60, + $40 by +0E bit 0, signed) - $150, so it walks to its place and treads there. +13's low two bits say which feet
    // stood last step: none, it falls (vy + $20, $02:AF18); else it stands on the first leg (bit 0) or the second: X and Y from
    // the anchor +10/+12 back up that leg, plus this step's scenery shifts. Then both legs are drawn and the anchor taken again
    private After StepWalker(ObjectRecord r)
    {
        int turn;
        if (_e.SectionMode == Walker)
        {
            int d = ((r.A & 1) != 0 ? 0x40 : 0) + (r.X >> 8) & 0xFF;
            int w = d >= 0x60 ? d - 0x60 : 0xFF00 | (d - 0x60 & 0xFF);
            turn = (w << 2) + 0xFEB0 & 0xFFFF;
        }
        else turn = 0x0150;
        r.E = (ushort)(r.E + turn);
        int a = r.E >> 8;
        var first = Leg(a + 0x80 & 0xFF);
        var second = Leg(a);
        int standing = r.C >> 8 & 3;
        if (standing == 0)
        {
            int vy = r.Vy + 0x20;
            r.Vy = (ushort)vy;
            _e.MoveWithVelocity(r, vy >> 16);   // $02:AF18 with the add's carry
        }
        else
        {
            var leg = standing == 2 ? second : first;
            int y = (r.C & 0xFF) - (leg.Thigh >> 8) - (leg.Shin >> 8) + (_e.Offsets.ShiftY >> 8) & 0xFF;
            r.Y = (ushort)(y << 8 | r.Y & 0xFF);
            int across = (short)(((leg.Thigh & 0xFF) + (leg.Shin & 0xFF) & 0xFF) << 8) >> 1;
            r.X = (ushort)(r.B - across + _e.Offsets.ShiftX);
        }
        _footing = 0;
        DrawLeg(r, second, 0xC9B3);
        DrawLeg(r, first, 0xC9DF);
        return After.Keep;   // $02:BE81
    }

    // $03:D05C: a leg from the body down: the knee ($C9B3/$C9DF + 4), the foot (+ 8), the shin by its angle (+ $0C + ((sum - $40) &
    // $F0) / 4) halfway along it, the thigh (+ 0) halfway along that. A foot on the ground ($04:B786) whose height's low three bits are
    // at least the other's this step becomes the anchor (+10 its X, +12 its Y high byte & $F8). +13 shifts in whether it stood; a
    // foot that lands or lifts (against two calls ago) plays sound $1A
    private void DrawLeg(ObjectRecord r, (int Thigh, int Shin, int Sum) leg, int pictures)
    {
        int x = r.X, y = r.Y >> 8;
        (int X, int Y) Half(int seg) => (x + ((short)(seg << 8) >> 2) & 0xFFFF, y + ((sbyte)(seg >> 8) >> 1) & 0xFF);   // $03:D116
        void Along(int seg) { y = y + (seg >> 8) & 0xFF; x = x + ((short)(seg << 8) >> 1) & 0xFFFF; }                 // $03:D100
        var thigh = Half(leg.Thigh);
        Along(leg.Thigh);
        _e.Sprites?.DrawFlatAll(pictures + 4, (ushort)x, y);
        var shin = Half(leg.Shin);
        Along(leg.Shin);
        _e.Sprites?.DrawFlatAll(pictures + 8, (ushort)x, y);
        _e.Sprites?.DrawFlatAll(pictures + 0x0C + ((leg.Sum - 0x40 & 0xF0) >> 2), (ushort)shin.X, shin.Y);
        _e.Sprites?.DrawFlatAll(pictures, (ushort)thigh.X, thigh.Y);
        _foot.X = (ushort)x;
        _foot.Y = (ushort)(y << 8 | r.Y & 0xFF);
        int stood = 0;
        if (_e.SideGroundAt(_foot) && (y & 7) >= _footing)
        {
            _footing = y & 7;
            r.B = (ushort)x;
            r.C = (ushort)(r.C & 0xFF00 | y & 0xF8);
            stood = 1;
        }
        int before = r.C >> 8;
        int after = (before << 1 | stood) & 0xFF;
        r.C = (ushort)(r.C & 0xFF | after << 8);
        if ((((before >> 1) ^ after) & 1) != 0) _e.Sounds.Add(0x1A);
    }

    // $03:CF61: the searchlight. While the section is the walker's it keeps 32 hit points; drawn ($C9AF) where it was, then set 7
    // pixels left of and $11 lines above the body. From X $C000 to $DFFF it is gone (window emptied, $03:B500; the body freed with
    // it); destroyed: $0600 = 0, the window emptied, the body freed, its death ($02:BC56); hit: sound 3. Every 4th step, from 8
    // pixels further left, it turns +14 by 1 towards the ship ($03:B56F) and widens +16 up to $10 while the ship is outside the
    // beam, else narrows it down to 1, fires every 16th step ($02:C327) and draws $8C25; then its wedge ($03:B2CE)
    private After StepLight(int slot, ObjectRecord r)
    {
        if (_e.SectionMode == r.Kind) { r.Size = 0x20; r.Hit = 0; }
        _e.Sprites?.DrawFlatAll(0xC9AF, r.X, r.Y >> 8);
        var body = _e.PoolB.Slots[(r.B - _e.PoolB.FirstAddress) / ObjectPool.RecordSize];
        r.X = (ushort)(body.X - 0x700);
        r.Y = (ushort)(body.Y - 0x1100);
        if (r.X is >= 0xC000 and < 0xE000)
        {
            Window.Clear(r.A & 0x0F);
            body.Kind = 0;
            body.Mode = 0;
            return After.Free;   // $02:BE7D
        }
        if (r.Hit != 0)
        {
            bool destroyed = EnemySystem.TakeDamage(r);
            _e.Sounds.Add(3);
            if (destroyed)
            {
                _e.SectionMode = 0;
                Window.Clear(r.A & 0x0F);
                body.Kind = 0;
                body.Mode = 0;
                return _e.Die(slot, r);
            }
        }
        ushort x = r.X;
        r.X -= 0x800;
        if ((_e.Clock & 3) == 0)
        {
            int angle = _e.Angle(r.X >> 8, r.Y >> 8, _e.Ship.X >> 8, _e.Ship.Y >> 8);
            int heading = r.D & 0xFF, width = r.E & 0xFF;
            int off = angle - heading & 0xFF;
            if (off < width)
            {
                int carry = width >= 2 ? 1 : 0;
                if (width >= 2) width--;
                if ((_e.Clock & 0x0C) == 0) _e.Fire(r, carry);
                _e.Sprites?.DrawFlatAll(0x8C25, r.X, r.Y >> 8);
            }
            else
            {
                heading = heading + (off < 0x80 ? 1 : -1) & 0xFF;
                if (width < 0x10) width++;
            }
            r.D = (ushort)(r.D & 0xFF00 | heading);
            r.E = (ushort)(r.E & 0xFF00 | width);
        }
        Window.Wedge(r.A & 0x0F, r.D & 0xFF, r.E, r.X, r.Y, _e.Clock, _e.Tables.SineE129);
        r.X = x;
        return After.Keep;
    }

    // ---- type $C4: the hopper (M5 step 12aj) ----

    public const int Hopper = 0xC4, HopperShot = 0x33;

    // $02:E4C3: its own init (not $03:B613): a pool-B record ($02:AEAD) of the script's type, hitbox $140A, 16 hit points (scaled,
    // $02:B7AE), X $8800 (past the right edge), Y = the argument's low byte x 256, vx $FF60 + (random & $3F), vy $FE00; +0E, +10,
    // +12 cleared (+14 and +16 keep what the slot held)
    private void InitC4(ScriptRecord record)
    {
        int s = _e.PoolB.Allocate();
        if (s < 0) return;
        var r = _e.PoolB.Slots[s];
        r.Kind = (ushort)record.Type;
        r.Mode = 0x140A;
        r.Size = (byte)_e.ScaleHitPoints(0x10);
        r.Hit = 0;
        r.X = 0x8800;
        r.Y = (ushort)((record.Argument & 0xFF) << 8);
        r.Vx = (ushort)((_e.Rng.Next() & 0x3F) + 0xFF60);   // $02:BC15
        r.Vy = 0xFE00;
        r.A = r.B = r.C = 0;
    }

    // $02:E50E: moves ($02:AF18; the dispatch leaves no carry), freed at Y $F000 or X $9000; hit: sound 3 ($02:F298), destroyed: its
    // death. Falls (vy + $20); a ground tile 12 lines above ($00:E21C) stops it rising, one $14 below throws it up again (vy = -($380 +
    // random & $1FF)) and squats it for 8 steps (+12); a ground tile 10 units ahead ($00:E249) turns it round. Drawn $C91F + 4 x (by
    // |vy|: below $200, $280, $300, $380, more) or, squatting, $C937/$C933 by +12 bit 2; + $1C facing right. After a pause (+10), when the
    // ship is ahead of it and within 8 lines it fires a pool-A $33 ($02:AE71: X, Y its own, vx -$200 or $200 its way; sound $1B) and
    // pauses $10 steps
    private After StepC4(int slot, ObjectRecord r)
    {
        _e.MoveWithVelocity(r, 0);
        if (r.Y >= 0xF000 || r.X >= 0x9000) return After.Free;
        if (r.Hit != 0)
        {
            if (EnemySystem.TakeDamage(r)) return _e.Die(slot, r);
            _e.Sounds.Add(3);
        }
        r.Vy += 0x20;
        if (_e.GroundAhead(r, 0xF4) && (r.Vy & 0x8000) != 0) r.Vy = 0;
        if (_e.GroundAhead(r, 0x14))
        {
            r.Vy = (ushort)-((_e.Rng.Next() & 0x1FF) + 0x380);   // $02:BC15
            r.C = 8;
        }
        if (_e.GroundBeside(r, (r.Vx & 0x8000) != 0 ? 0xF6 : 0x0A)) r.Vx = (ushort)-r.Vx;
        int picture;
        if (r.C != 0)
        {
            r.C--;
            picture = 0x18 - (r.C & 4);
        }
        else
        {
            int speed = (r.Vy & 0x8000) != 0 ? -r.Vy & 0xFFFF : r.Vy;
            picture = 4 * (speed < 0x200 ? 0 : speed < 0x280 ? 1 : speed < 0x300 ? 2 : speed < 0x380 ? 3 : 4);
        }
        picture += 0xC91F;
        if ((r.Vx & 0x8000) == 0) picture += 0x1C;
        _e.Sprites?.DrawFlatAll(picture, r.X, r.Y >> 8);   // $02:B143
        if (r.B != 0) { r.B--; return After.Keep; }
        bool left = (r.Vx & 0x8000) != 0;
        if (left ? r.X < _e.Ship.X : r.X >= _e.Ship.X) return After.Keep;
        int dy = r.Y - _e.Ship.Y & 0xFFFF;
        if ((dy & 0x8000) != 0) dy = -dy & 0xFFFF;
        if (dy >= 0x800) return After.Keep;
        int s = _e.PoolA.Allocate();   // $02:AE71
        if (s >= 0)
        {
            var shot = _e.PoolA.Slots[s];
            shot.Kind = HopperShot;
            shot.Mode = 3;
            shot.X = r.X;
            shot.Y = r.Y;
            shot.Vy = 0;
            shot.Vx = left ? (ushort)0xFE00 : (ushort)0x0200;
            _e.Sounds.Add(0x1B);
        }
        r.B = 0x10;
        return After.Keep;
    }

    // ---- type $B9: the flyer (M5 step 12aj) ----

    public const int Flyer = 0xB9;

    // $02:E28B: its own init (not $03:B613): a pool-B record ($02:AEAD) of the script's type, hitbox $0C06, 16 hit points (scaled,
    // $02:B7AE), X $8800 (past the right edge), Y = the argument's low byte x 256, vx $FF00, vy 0, +0E = the argument's high byte
    private void InitB9(ScriptRecord record)
    {
        int s = _e.PoolB.Allocate();
        if (s < 0) return;
        var r = _e.PoolB.Slots[s];
        r.Kind = (ushort)record.Type;
        r.Mode = 0x0C06;
        r.Size = (byte)_e.ScaleHitPoints(0x10);
        r.Hit = 0;
        r.X = 0x8800;
        r.Y = (ushort)((record.Argument & 0xFF) << 8);
        r.Vx = 0xFF00;
        r.Vy = 0;
        r.A = (ushort)(record.Argument >> 8 & 0xFF);
    }

    // $02:E2CD: moves ($02:AF18; the dispatch leaves no carry), freed at Y $F000 or X $9000; hit: sound 3 ($02:F298), destroyed: its
    // death; may fire ($02:C2E9). Left of X $5000 it turns by +0E: 1 climbs (vy - 8), 2 dives (vy + 8), others speed up leftwards
    // (vx - 4). Drawn $C87B + (clock & 4) (+0E = 0) or $C883 ($02:B143), with two flames ($02:B1DB): $CA13 + 2 x (clock & 2) at
    // X - $100, Y - $1600 and $CA1B + 2 x (clock & 2) at X + $80, Y + $700
    private After StepB9(int slot, ObjectRecord r)
    {
        _e.MoveWithVelocity(r, 0);
        if (r.Y >= 0xF000 || r.X >= 0x9000) return After.Free;
        if (r.Hit != 0)
        {
            if (EnemySystem.TakeDamage(r)) return _e.Die(slot, r);
            _e.Sounds.Add(3);
        }
        _e.MaybeFire(r);
        if (r.X < 0x5000)
        {
            if (r.A == 1) r.Vy -= 8;
            else if (r.A == 2) r.Vy += 8;
            else r.Vx -= 4;
        }
        _e.Sprites?.DrawFlatAll(r.A == 0 ? 0xC87B + (_e.Clock & 4) : 0xC883, r.X, r.Y >> 8);
        int flame = 2 * (_e.Clock & 2);
        _e.Sprites?.DrawAtFlat(0xCA13 + flame, (ushort)(r.X - 0x100), (ushort)(r.Y - 0x1600));
        _e.Sprites?.DrawAtFlat(0xCA1B + flame, (ushort)(r.X + 0x80), (ushort)(r.Y + 0x700));
        return After.Keep;
    }
    // ---- type $2D's pull on the ship (its step $05:B3DC is ported in 12ak; the pull is here because a turret $1B aims at the pulled ship) ----

    public const int Well = 0x2D;

    /// <summary>$05:B496-B558, the end of $2D's step: it pulls the ship towards itself. On a half-height grid (X + $40, Y / 2, bytes) the
    /// distance squared d (the hardware multiplier) below $1000 gives a strength +0E = ($0FFF - d) / 32; the ship moves along the angle
    /// to the $2D ($02:BB12 + $80, velocity $02:BBAE) by strength x velocity / 256 ($02:B886), times 2, 3 or 4 by the difficulty
    /// ($05:B568); each axis only while the new position stays inside X $0600-$6FFF and Y $0C00-$D3FF, and the Y sum adds the carry the
    /// X range check left. Public for the replay harness until $2D is ported.</summary>
    public void PullShip(ObjectRecord r)
    {
        int ax = (r.X >> 8) + 0x40 & 0xFF, ay = r.Y >> 9;
        int sx = (_e.Ship.X >> 8) + 0x40 & 0xFF, sy = _e.Ship.Y >> 9;
        int angle = _e.Angle(ax, ay, sx, sy) + 0x80 & 0xFF;
        static int Abs8(int v) => (v & 0x80) != 0 ? -v & 0xFF : v & 0xFF;
        int dx = Abs8(ax - sx), dy = Abs8(ay - sy);
        int d = dx * dx + dy * dy;
        if (d >= 0x1000) return;
        int strength = 0x0FFF - d >> 5;
        r.A = (ushort)strength;
        var (vx, vy) = _e.Tables.VelocityBBAE(angle);
        int Scale(ushort v)
        {
            int p = strength * (short)v >> 8;   // $02:B886: the 24-bit product's upper two bytes
            return (_e.Difficulty switch { 0 => p * 2, 1 => p * 3, _ => p * 4 }) & 0xFFFF;
        }
        int px = Scale(vx), py = Scale(vy);
        int x = _e.Ship.X + px & 0xFFFF, carry = x >= 0x0600 ? 1 : 0;
        ushort newX = x is >= 0x0600 and < 0x7000 ? (ushort)x : _e.Ship.X;
        int y = _e.Ship.Y + py + carry & 0xFFFF;
        ushort newY = y is >= 0x0C00 and < 0xD400 ? (ushort)y : _e.Ship.Y;
        _e.Ship.PlaceAt(newX, newY);
    }

    // ---- type $1B: the base's turret (M5 step 12aj2) ----

    public const int Turret = 0x1B;

    // $02:EB57: its own init: a pool-B record ($02:AEAD) of the script's type, hitbox $0C06, 4 hit points (scaled, $02:B7AE), X $8800,
    // Y = (the argument's low byte - BG1's position $1E22) with its bytes swapped, +0E = the argument's high byte bit 0 (hanging from
    // the ceiling), +10 = 0 (alive), +12 = $C0 (the barrel's heading: left), +14 = $8C25 (its picture)
    private void Init1B(ScriptRecord record)
    {
        int s = _e.PoolB.Allocate();
        if (s < 0) return;
        var r = _e.PoolB.Slots[s];
        r.Kind = (ushort)record.Type;
        r.Mode = 0x0C06;
        r.Size = (byte)_e.ScaleHitPoints(4);
        r.Hit = 0;
        r.X = 0x8800;
        int y = (record.Argument & 0xFF) - _e.ScrollPosition & 0xFFFF;
        r.Y = (ushort)(y << 8 & 0xFF00 | y >> 8);
        r.A = (ushort)(record.Argument >> 8 & 1);
        r.B = 0;
        r.C = 0xC0;
        r.D = 0x8C25;
    }

    // $02:EBAF: rides on the scenery ($02:AEE9), freed at X + $800 >= $A000; destroyed: no hitbox, +10 = 1 (a wreck) and its death
    // ($02:BC56); hit: sound 3. The wreck is drawn $C85F (+0E: $C877). Alive, on alternate steps (its address against $BA bit 3):
    // the barrel +12 turns by 2 towards the ship ($02:BB12 with the target's low bit cleared, $02:BBA0) and its picture +14 =
    // $C84B (+0E: $C863) + 4 x (|heading + $40| / $1A); on the others it draws +14 and fires ($02:C32A along the barrel) when a
    // random number masked by the rank's low bits ($0FFF / $0BFF / $07FF / $03FF) is below the rank / 16
    private After Step1B(int slot, ObjectRecord r)
    {
        _e.MoveWithScenery(r);
        if ((ushort)(r.X + 0x800) >= 0xA000) return After.Free;
        if (r.Hit != 0)
        {
            if (EnemySystem.TakeDamage(r))
            {
                r.Mode = 0;
                r.Size = 0;
                r.Hit = 0;
                r.B = 1;
                return _e.Die(slot, r);
            }
            _e.Sounds.Add(3);
        }
        if (r.B != 0)
        {
            _e.Sprites?.DrawFirstFlat(r.A != 0 ? 0xC877 : 0xC85F, r.X, r.Y);
            return After.Keep;
        }
        if (((_e.PoolB.AddressOf(slot) ^ _e.Offsets.Alternate) & 8) == 0)
        {
            int target = _e.Angle(r.X >> 8, r.Y >> 8, _e.Ship.X >> 8, _e.Ship.Y >> 8) & 0xFE;
            int heading = r.C & 0xFF;
            if (heading != target) heading = ((heading - target) & 0x80) != 0 ? heading + 2 & 0xFF : heading - 2 & 0xFF;
            r.C = (ushort)(r.C & 0xFF00 | heading);
            int v = heading + 0x40 & 0xFF;
            if ((v & 0x80) != 0) v = -v & 0xFF;
            r.D = (ushort)((v / 0x1A << 2) + (r.A != 0 ? 0xC863 : 0xC84B));
            _e.Sprites?.DrawFirstFlat(r.D, r.X, r.Y);
            return After.Keep;
        }
        _e.Sprites?.DrawFirstFlat(r.D, r.X, r.Y);
        int threshold = _e.Rank >> 4;
        int mask = (3 - (_e.Rank & 3)) * 4 << 8 | 0x3FF;
        if ((_e.Rng.Next() & mask) < threshold) _e.Fire(r, 0, r.C);   // $02:BC15, $02:C32A
        return After.Keep;
    }

    // ---- type $1A: the rocket carrier, and $1C, its rocket (M5 step 12aj2) ----

    public const int Carrier = 0x1A, Rocket = 0x1C;

    // $02:EEA4: its own init: a pool-B record ($02:AEAD) of the script's type, hitbox $140A, $30 hit points (scaled; $18 when the
    // argument's high byte is not 0), X $8800, Y = the argument's low byte x 256, vx $FFFE, vy 0, +0E = 0 (its bob), +10 = $60
    // (steps to the first rocket), +12 = the argument's high byte (not 0: no knock-back)
    private void Init1A(ScriptRecord record)
    {
        int s = _e.PoolB.Allocate();
        if (s < 0) return;
        var r = _e.PoolB.Slots[s];
        r.Kind = (ushort)record.Type;
        r.Mode = 0x140A;
        r.Hit = 0;
        r.X = 0x8800;
        r.Y = (ushort)((record.Argument & 0xFF) << 8);
        r.Vx = 0xFFFE;
        r.Vy = 0;
        r.A = 0;
        r.B = 0x60;
        r.C = (ushort)(record.Argument >> 8 & 0xFF);
        r.Size = (byte)_e.ScaleHitPoints(r.C != 0 ? 0x18 : 0x30);
    }

    // $02:EEFC: moves ($02:AF18, carry 0), freed at X + $800 >= $A000; destroyed: its death; hit: sound 3 and, with +12 = 0, knocked
    // back (vx $7E, which then falls by 8 a step back to $FFFE). It bobs: +0E + 1 a step, vy = half the sine ($01:E129) of +0E. Every
    // $40 steps (+10; $60 to the first) a rocket $1C ($02:AEAD: hitbox $0C06, 4 hit points scaled, 2 pixels left of and 4 lines
    // above it, still, heading $C0); drawn $C96B for the last $20 steps of the count, else $C967 ($02:B143); its flame by vy's sign
    // ($02:B1DB): every other step of +16, $CA1B / $CA1F at X + $300, Y + $900 going up, $CA0B / $CA0F at X + $600, Y - $700 going down
    private After Step1A(int slot, ObjectRecord r)
    {
        _e.MoveWithVelocity(r, 0);
        if ((ushort)(r.X + 0x800) >= 0xA000) return After.Free;
        if (r.Hit != 0)
        {
            if (EnemySystem.TakeDamage(r)) return _e.Die(slot, r);
            _e.Sounds.Add(3);
            if (r.C == 0) r.Vx = 0x7E;
        }
        if (r.Vx != 0xFFFE) r.Vx -= 8;
        r.A++;
        r.Vy = (ushort)((short)(ushort)_e.Tables.SineE129[r.A & 0xFF] >> 1);   // $02:BA97, CMP #$8000 / ROR
        int picture;
        if (--r.B == 0)
        {
            int s = _e.PoolB.Allocate();   // $02:AEAD
            if (s >= 0)
            {
                var k = _e.PoolB.Slots[s];
                k.Kind = Rocket;
                k.Mode = 0x0C06;
                k.Size = (byte)_e.ScaleHitPoints(4);
                k.Hit = 0;
                k.X = (ushort)(r.X - 0x200);
                k.Y = (ushort)(r.Y - 0x400);
                k.Vx = k.Vy = 0;
                k.A = 0xC0;
                k.B = 0;
            }
            r.B = 0x40;
            picture = 0xC96B;
        }
        else picture = r.B < 0x20 ? 0xC96B : 0xC967;
        _e.Sprites?.DrawFlatAll(picture, r.X, r.Y >> 8);
        r.E = (ushort)(r.E + 1 & 3);
        bool up = (r.Vy & 0x8000) != 0;
        int flame = (r.E & 1) == 0 ? 0 : up ? (r.E == 1 ? 0xCA1B : 0xCA1F) : (r.E == 1 ? 0xCA0B : 0xCA0F);   // $01:EC57 / $01:EC5F
        if (flame != 0)
            _e.Sprites?.DrawAtFlat(flame, (ushort)(r.X + (up ? 0x300 : 0x600)), (ushort)(r.Y + (up ? 0x900 : -0x700)));
        return After.Keep;
    }

    // $02:EDD7: moves ($02:AF18, carry 0), freed at Y $D000 or X $9000; destroyed or on a ground tile ($00:E21C at 0): its death. Until
    // it comes within 4 pixels and 8 lines of the ship (+10 = 1) its heading +0E turns by 2 towards the ship ($02:BAF4, $02:BBA0) and
    // gives its velocity ($02:BBC7). Drawn $C96F + ((+0E + 8) & $F0) / 4 ($02:B19B), its flame $C90F + 2 x (+16 & 2) four times the
    // heading's opposite velocity behind it, less 4 pixels and 8 lines ($02:B1DB)
    private After Step1C(int slot, ObjectRecord r)
    {
        _e.MoveWithVelocity(r, 0);
        if (r.Y >= 0xD000 || r.X >= 0x9000) return After.Free;
        if (EnemySystem.TakeDamage(r)) return _e.Die(slot, r);
        if (_e.GroundAhead(r, 0)) return _e.Die(slot, r);
        if (r.B == 0)
        {
            int target = _e.AngleToShipSide(r) & 0xFF;
            int heading = r.A & 0xFF;
            if (heading != target) heading = ((heading - target) & 0x80) != 0 ? heading + 2 & 0xFF : heading - 2 & 0xFF;
            r.A = (ushort)heading;
            (r.Vx, r.Vy) = _e.Tables.VelocityE129(heading);
            if (Apart(r.X, _e.Ship.X) < 0x400 && Apart(r.Y, _e.Ship.Y) < 0x800) r.B = 1;
        }
        _e.Sprites?.DrawFirstFlat(0xC96F + ((r.A + 8 & 0xF0) >> 2), r.X, r.Y);
        var (bx, by) = _e.Tables.VelocityE129(r.A + 0x80);
        r.E++;
        _e.Sprites?.DrawAtFlat(0xC90F + 2 * (r.E & 2), (ushort)((bx << 2) + r.X - 0x400), (ushort)((by << 2) + r.Y - 0x800));
        return After.Keep;
    }

    // ---- type $33: an unseen emitter, and $34, the craft it lets out along a path (M5 step 12aj2) ----

    public const int Emitter = 0x33, PathCraft = 0x34;
    private const int Paths = 0xEC67;   // $01:EC67, the pack's "paths33"

    private int PathByte(int address) => _paths[address - Paths];

    // $02:EC8E: its own init: a pool-B record ($02:AEAD) of the script's type, no hitbox and no hit points, X $8800, +0E = the
    // argument's high byte (steps to the first craft), Y $E000 when that is odd (the bottom edge), else 0 (the top), +14 = the path
    // ($01:EC67 by the argument's low byte)
    private void Init33(ScriptRecord record)
    {
        int s = _e.PoolB.Allocate();
        if (s < 0) return;
        var r = _e.PoolB.Slots[s];
        r.Kind = (ushort)record.Type;
        r.Mode = 0;
        r.Size = 0;
        r.Hit = 0;
        r.X = 0x8800;
        r.A = (ushort)(record.Argument >> 8 & 0xFF);
        r.Y = (ushort)((r.A & 1) != 0 ? 0xE000 : 0);
        int n = record.Argument & 0xFF;
        r.D = (ushort)(PathByte(Paths + 2 * n) | PathByte(Paths + 2 * n + 1) << 8);
    }

    // $02:ECD2: rides on the scenery ($02:AEE9), freed at X $9000-$BFFF; every $0E steps (+0E) a craft $34 ($02:ECFA)
    private After Step33(int slot, ObjectRecord r)
    {
        _e.MoveWithScenery(r);
        if (r.X is >= 0x9000 and < 0xC000) return After.Free;
        if (--r.A != 0) return After.Keep;
        r.A = 0x0E;
        int s = _e.PoolB.Allocate();   // $02:AEAD
        if (s < 0) return After.Keep;
        var k = _e.PoolB.Slots[s];
        k.Kind = PathCraft;
        k.Mode = 0x0C06;
        k.Size = (byte)_e.ScaleHitPoints(2);
        k.Hit = 0;
        k.X = r.X;
        k.Y = r.Y;
        int p = r.D;
        k.Vx = (ushort)PathByte(p);       // the heading
        k.Vy = (ushort)PathByte(p + 1);   // the turn a step
        k.A = (ushort)PathByte(p + 2);    // its count
        k.D = (ushort)(p + 3);
        return After.Keep;
    }

    // $02:ED43: flies along its heading +0A ($02:AF88: X + $7A + the sine of the heading, then Y + twice the cosine + $7C, the
    // doubling's carry in), freed at Y $F000 or X $9000; destroyed: its death. The heading turns by +0C a step (8 bits); when the count
    // +0E runs out the path's next pair is the turn and the count. Drawn $CA23 + ((heading + 8) & $F0) / 4 (one piece centred, $02:B104),
    // its flame $CA63 + (4 x +16 & $1C) four times the reverse heading's velocity behind it, less 4 pixels and 8 lines ($02:B1DB)
    private After Step34(int slot, ObjectRecord r)
    {
        int sine = _e.Tables.SineE129[r.Vx & 0xFF] & 0xFFFF;
        int x = sine + _e.Offsets.ShiftX;
        r.X = (ushort)(r.X + (x & 0xFFFF) + (x >> 16));
        int cosine = _e.Tables.SineE129[(r.Vx & 0xFF ^ 0x80) + 0x40 & 0xFF] & 0xFFFF;
        int y = (cosine << 1 & 0xFFFF) + _e.Offsets.ShiftY + (cosine >> 15);
        r.Y = (ushort)(r.Y + (y & 0xFFFF) + (y >> 16));
        if (r.Y >= 0xF000 || r.X >= 0x9000) return After.Free;
        if (EnemySystem.TakeDamage(r)) return _e.Die(slot, r);
        r.Vx = (ushort)(r.Vx & 0xFF00 | r.Vx + r.Vy & 0xFF);
        if (--r.A == 0)
        {
            r.Vy = (ushort)PathByte(r.D);
            r.A = (ushort)PathByte(r.D + 1);
            r.D += 2;
        }
        _e.Sprites?.DrawPieceAtCentre(0xCA23 + ((r.Vx + 8 & 0xF0) >> 2), r.X, r.Y);
        var (bx, by) = _e.Tables.VelocityE129(r.Vx + 0x80);
        r.E++;
        _e.Sprites?.DrawAtFlat(0xCA63 + (r.E << 2 & 0x1C), (ushort)((bx << 2) + r.X - 0x400), (ushort)((by << 2) + r.Y - 0x800));
        return After.Keep;
    }

    // ---- type $B6: the dropship (M5 step 12aj2) ----

    public const int Dropship = 0xB6;

    // $02:E956: its own init: a pool-B record ($02:AEAD) of the script's type, hitbox $140A, $40 hit points (scaled), X $8800, Y = the
    // argument's low byte x 256, vx $FF00 + (random & $38), vy 0, +0E (its phase), +10, +12 cleared
    private void InitB6(ScriptRecord record)
    {
        int s = _e.PoolB.Allocate();
        if (s < 0) return;
        var r = _e.PoolB.Slots[s];
        r.Kind = (ushort)record.Type;
        r.Mode = 0x140A;
        r.Size = (byte)_e.ScaleHitPoints(0x40);
        r.Hit = 0;
        r.X = 0x8800;
        r.Y = (ushort)((record.Argument & 0xFF) << 8);
        r.Vx = (ushort)((_e.Rng.Next() & 0x38) + 0xFF00);   // $02:BC15
        r.Vy = 0;
        r.A = r.B = r.C = 0;
    }

    // $02:E99E: moves ($02:AF18, carry 0), freed at X + $800 >= $A000; destroyed: its death; hit: sound 3. The first time its hit
    // points fall below $15 (+12 = 0): +12 = 1, phase 4, sound $39 and a large blast ($02:BD25: a pool-B $15 at its place, timer $18),
    // nothing else that step. Phases (+0E, $02:E9F4): 0 slows in (vx + 4) to a stop, then a pool-A $2A ($02:AE71: 4 lines above it,
    // vy $FF00), vx $20, +10 = $10, phase 1; 1 hovers $10 steps, then +10 = $180; 2 hovers $180 steps, 1 in 16 a pool-A $29 (2
    // pixels left, 2 lines up, hitbox 2, 1 hit point, a random velocity ($02:BBAE, angle (random & $1F) - $10) and, in +0E/+10, twice
    // the velocity towards the ship ($02:BAF4, $02:BBC7)); 3 backs off (vx - 4); 4 (hurt) flies off right (vx + 8) and fires ($02:C327)
    // every 16 clocks (difficulty 1) or 8 (2 and 3). Drawn $CA83 (0), $CA87 (1-3), $CA93 (4) ($02:B143); in 0 and 3 its two flames
    // ($02:B1DB, every other step of +16: $CAA7 / $CAAB at X + $800, Y - $800 and Y - $1000)
    private After StepB6(int slot, ObjectRecord r)
    {
        _e.MoveWithVelocity(r, 0);
        if ((ushort)(r.X + 0x800) >= 0xA000) return After.Free;
        if (r.Hit != 0)
        {
            if (EnemySystem.TakeDamage(r)) return _e.Die(slot, r);
            _e.Sounds.Add(3);
        }
        if (r.C == 0 && r.Size < 0x15)
        {
            r.C++;
            r.A = 4;
            r.B = 4;
            _e.Sounds.Add(0x39);
            return _e.Explode(r, 6);   // $02:BD25: a large blast beside it
        }
        switch (r.A)
        {
            case 0:
                r.Vx += 4;
                if (r.Vx == 0)
                {
                    r.A++;
                    r.B = 0x10;
                    r.Vx = 0x20;
                    int s = _e.PoolA.Allocate();   // $02:AE71
                    if (s >= 0)
                    {
                        var p = _e.PoolA.Slots[s];
                        p.Kind = 0x2A;
                        p.Mode = 0;
                        p.Size = 0;
                        p.Hit = 0;
                        p.X = r.X;
                        p.Y = (ushort)(r.Y - 0x400);
                        p.Vx = 0;
                        p.Vy = 0xFF00;
                    }
                }
                _e.Sprites?.DrawFlatAll(0xCA83, r.X, r.Y >> 8);
                FlamesB6(r);
                return After.Keep;
            case 1:
                _e.Sprites?.DrawFlatAll(0xCA87, r.X, r.Y >> 8);
                if (--r.B == 0) { r.A++; r.B = 0x180; }
                return After.Keep;
            case 2:
            {
                _e.Sprites?.DrawFlatAll(0xCA87, r.X, r.Y >> 8);
                if (--r.B == 0) r.A++;
                if ((_e.Rng.Next() & 0x0F) != 0) return After.Keep;
                int s = _e.PoolA.Allocate();   // $02:AE71
                if (s < 0) return After.Keep;
                var p = _e.PoolA.Slots[s];
                p.Kind = 0x29;
                p.Mode = 2;
                p.Size = 1;
                p.Hit = 0;
                p.X = (ushort)(r.X - 0x200);
                p.Y = (ushort)(r.Y - 0x200);
                (p.Vx, p.Vy) = _e.Tables.VelocityBBAE((_e.Rng.Next() & 0x1F) - 0x10 & 0xFF);
                var (tx, ty) = _e.Tables.VelocityE129(_e.AngleToShipSide(p));
                p.A = (ushort)(tx << 1);
                p.B = (ushort)(ty << 1);
                return After.Keep;
            }
            case 3:
                r.Vx -= 4;
                _e.Sprites?.DrawFlatAll(0xCA87, r.X, r.Y >> 8);
                FlamesB6(r);
                return After.Keep;
            default:
                r.Vx += 8;
                _e.Sprites?.DrawFlatAll(0xCA93, r.X, r.Y >> 8);
                // the carry $02:B143 leaves (its last piece's line) goes into the distance tests: taken as 0 (Hypothesis)
                if (_e.Difficulty == 1 ? (_e.Clock & 0x0F) == 0 : _e.Difficulty >= 2 && (_e.Clock & 7) == 0) _e.Fire(r);
                return After.Keep;
        }
    }

    // $02:EA41: every other step of +16 two flames, $CAA7 / $CAAB ($01:EC47), at X + $800 and 8 and 16 lines up ($02:B1DB)
    private void FlamesB6(ObjectRecord r)
    {
        r.E = (ushort)(r.E + 1 & 3);
        if ((r.E & 1) == 0) return;
        int flame = r.E == 1 ? 0xCAA7 : 0xCAAB;
        _e.Sprites?.DrawAtFlat(flame, (ushort)(r.X + 0x800), (ushort)(r.Y - 0x800));
        _e.Sprites?.DrawAtFlat(flame, (ushort)(r.X + 0x800), (ushort)(r.Y - 0x1000));
    }

    // pool A $32, $03:D2BF: the gun $CC's shot. Freed (no blast) over a hull's ground ($04:B7B6); moves ($02:AF18, carry 0); freed at
    // Y $F000 or X $9000; +0E counts the steps, drawn $DFD5 + (+0E & 4) (one bare piece, flat, $02:B276), as the side view's aimed bullet $01
    private After Step32(int slot, ObjectRecord r)
    {
        if (_e.Hull?.Holds(r) == true) return After.Free;
        _e.MoveWithVelocity(r, 0);
        if (r.Y >= 0xF000 || r.X >= 0x9000) return After.Free;
        r.A++;
        _e.Sprites?.DrawBulletFlat(0xDFD5 + (r.A & 4), r.X, r.Y, carry: 0);
        return After.Keep;
    }
    // pool A $36, $03:D339: $CD's homing missile. Freed (no blast) once $0600 is not $95, over a hull's ground ($04:B7B6), or destroyed
    // (hit: sound 3); every 8 steps it turns its heading +0E (low byte) towards the ship ($02:BAAD) by $01:EFA9[difficulty] ($02:BBA0)
    // and takes that heading's velocity ($02:BBC7); moves ($02:AF18: carry 1, 0 after a turn); freed at Y $F000 or X $9000
    private After Step36(int slot, ObjectRecord r)
    {
        if (_e.SectionMode != Hull) return After.Free;
        if (_e.Hull?.Holds(r) == true) return After.Free;
        if (r.Hit != 0)
        {
            if (EnemySystem.TakeDamage(r)) return After.Free;
            _e.Sounds.Add(3);
        }
        int carry = 1;   // left by $02:BC3F (or kept through the sound call)
        if (--r.B == 0)
        {
            int target = _e.AngleToShipWide(r) & 0xFF;
            int heading = r.A & 0xFF;
            if (heading != target)
                heading = ((heading - target) & 0x80) != 0 ? heading + _delays[4 + (_e.Difficulty & 3)] & 0xFF : heading - _delays[4 + (_e.Difficulty & 3)] & 0xFF;
            r.A = (ushort)(r.A & 0xFF00 | heading);
            (r.Vx, r.Vy) = _e.Tables.VelocityE129(heading);   // $03:BD98
            r.B = 8;
            carry = 0;
        }
        _e.MoveWithVelocity(r, carry);   // $02:AF18
        if (r.Y >= 0xF000 || r.X >= 0x9000) return After.Free;
        _e.Sprites?.DrawFlatAll(0xC553 + (r.A >> 2 & 0x3C), r.X, r.Y >> 8);   // $02:B143
        return After.Keep;
    }

    // ---- type $22: the swinging beam (M5 step 12aj2) ----

    public const int Beam = 0x22, Link = 0x01;
    private const int BeamTable = 0xEBA3;   // the pack's "beam22" from $01:EBA3

    /// <summary>The pool-B slots of the beams' links (the +0C chains of every $22).</summary>
    public HashSet<int> LinkSlots()
    {
        var slots = new HashSet<int>();
        foreach (var r in _e.PoolB.Slots)
            if (r.Kind == Beam)
                for (int link = r.Vy; link != 0 && slots.Add((link - _e.PoolB.FirstAddress) / ObjectPool.RecordSize);)
                    link = _e.PoolB.Slots[(link - _e.PoolB.FirstAddress) / ObjectPool.RecordSize].Vy;
        if (_e.PoolB.Slots[0].Kind == Machine && _e.PoolB.Slots[CoreSlot].Kind == Link) slots.Add(CoreSlot);   // the machine's hit target
        return slots;
    }

    private int BeamByte(int address) => _beam[address - BeamTable];
    private int BeamWord(int address) => BeamByte(address) | BeamByte(address + 1) << 8;

    // $02:EFF8: its own init: a pool-B record ($02:AEAD) of the script's type, hitbox $0C06, +04 = 2 (not scaled), X $8800, Y = the
    // argument's low byte x 256, +16 = its high byte & $FC (a wait), +14 = its high byte & 3 (the variant v), +0E/+10/+12 = the start
    // angle, its step and the end angle from $01:EBA3 + 8v, +0C = 0 (no links yet)
    private void Init22(ScriptRecord record)
    {
        int s = _e.PoolB.Allocate();
        if (s < 0) return;
        var r = _e.PoolB.Slots[s];
        r.Kind = (ushort)record.Type;
        r.Mode = 0x0C06;
        r.Size = 2;
        r.Hit = 0;
        r.X = 0x8800;
        r.Y = (ushort)((record.Argument & 0xFF) << 8);
        int v = record.Argument >> 8 & 3;
        r.E = (ushort)(record.Argument >> 8 & 0xFC);
        r.D = (ushort)v;
        r.A = (ushort)BeamWord(BeamTable + 8 * v);
        r.B = (ushort)BeamWord(BeamTable + 8 * v + 2);
        r.C = (ushort)BeamWord(BeamTable + 8 * v + 4);
        r.Vy = 0;
    }

    // $02:F05D: rides the scenery ($02:AEE9); at X + $800 >= $A000 its links (the +0C chain) are cleared and it is freed. It cannot be
    // destroyed (its hits are never read). +16 (a wait) counts down, sound $20 when it reaches 1 with the angle at its end; at 0 the angle
    // +0E swings by +10 until it reaches +12 (sound $18 every 8th clock), then waits $20. It draws a chain of 9 links ($02:F12D: pool-B
    // records of type $01 that the enemy loop skips, made on first use and chained from +0C; hitbox $0C06, 1 hit point) from (X - 4
    // pixels, Y - 8 lines) along the angle's velocity ($02:BAA0 / $02:BAA4), each placed (+07 X high, +08/+09 Y, +0A the step's low
    // byte) and drawn ($02:B1DB) before the point moves on: the additions do not clear the carry, so each takes the carry of the draw
    // (clear on every fourth sprite of the buffer) and Y the carry of X. Picture $C887 + 4 x $01:EBC3[v x 16 + (angle + 8) / 16];
    // at rest at the end, $C887 + $01:EC03[v]
    private After Step22(int slot, ObjectRecord r)
    {
        _e.MoveWithScenery(r);
        if ((ushort)(r.X + 0x800) >= 0xA000)
        {
            for (int link = r.Vy; link != 0;)
            {
                var k = _e.PoolB.Slots[(link - _e.PoolB.FirstAddress) / ObjectPool.RecordSize];
                k.Free();
                link = k.Vy;
            }
            return After.Free;
        }
        if (r.E != 0)
        {
            r.E--;
            if (r.E == 1 && r.A == r.C) _e.Sounds.Add(0x20);
        }
        else if (r.A != r.C)
        {
            r.A += r.B;
            if ((_e.Clock & 7) == 0) _e.Sounds.Add(0x18);
            if (r.A == r.C) r.E = 0x20;
        }
        int angle = r.A >> 8;
        var (dx, dy) = _e.Tables.VelocityE329(angle);
        int x = r.X - 0x400 & 0xFFFF, y = r.Y - 0x800 & 0xFFFF;   // $90, $92
        int v = r.D & 3;
        int picture = 0xC887 + 4 * BeamByte(0xEBC3 + (v << 4 | (angle + 8 & 0xFF) >> 4));
        if (r.E == 0 && r.A == r.C) picture = 0xC887 + BeamByte(0xEC03 + r.D);
        var at = r;
        int carry = 0;
        for (int n = 0; n < 9; n++)
        {
            var k = at.Vy != 0 ? _e.PoolB.Slots[(at.Vy - _e.PoolB.FirstAddress) / ObjectPool.RecordSize] : null;
            if (k == null)
            {
                int s = _e.PoolB.Allocate();   // $02:AEAD
                if (s < 0) break;   // the chain stops here (later calls fail again)
                k = _e.PoolB.Slots[s];
                at.Vy = (ushort)_e.PoolB.AddressOf(s);
                k.Kind = Link;
                k.Mode = 0x0C06;
                k.Size = 1;
                k.Hit = 0;
                k.Vy = 0;
            }
            k.X = (ushort)(k.X & 0xFF | x & 0xFF00);
            k.Y = (ushort)y;
            k.Vx = (ushort)(k.Vx & 0xFF00 | dx & 0xFF);
            _e.Sprites?.DrawAtFlat(picture, (ushort)x, (ushort)y);
            carry = (_e.Sprites?.Count ?? 1) % 4 == 0 ? 0 : 1;   // $02:B1DB rotates the high-table byte: clear when it fills
            x += dx + carry;
            carry = x >> 16 & 1;
            x &= 0xFFFF;
            y = y + dy + carry & 0xFFFF;
            at = k;
        }
        return After.Keep;
    }

    // ---- type $23: the press (M5 step 12aj2) ----

    public const int Press = 0x23;
    private const int PressTable = 0xEC07;   // the pack's "lifts23" from $01:EC07

    // $02:F169: its own init: a pool-B record ($02:AEAD) of the script's type, hitbox $0C06, +04 = 1 (not scaled), X $8800; entry
    // e = the argument's low byte x 4 + the difficulty x 16 of $01:EC07: Y = +0E = +14 = the start height byte x 256, +10 = the speed
    // word, +12 = the end height byte x 256; +16 = the argument's high byte (a wait), +0A = 0 (not slowed yet)
    private void Init23(ScriptRecord record)
    {
        int s = _e.PoolB.Allocate();
        if (s < 0) return;
        var r = _e.PoolB.Slots[s];
        r.Kind = (ushort)record.Type;
        r.Mode = 0x0C06;
        r.Size = 1;
        r.Hit = 0;
        r.X = 0x8800;
        int e = ((record.Argument & 0xFF) << 2) + (_e.Difficulty << 4) & 0xFFFF;
        r.Y = r.A = r.D = (ushort)(_lifts[e] << 8);
        r.B = (ushort)(_lifts[e + 1] | _lifts[e + 2] << 8);
        r.C = (ushort)(_lifts[e + 3] << 8);
        r.E = (ushort)(record.Argument >> 8 & 0xFF);
        r.Vx = 0;
    }

    // $02:F1CB: rides the scenery ($02:AEE9), freed at X + $800 >= $A000; never hit. +16 counts down (a wait; $FFFF once it has
    // stopped). Then its end +0E moves by +10 (sound $18 every 8th clock): at the end height +13 it stops (+16 = $FFFF, sound $1F);
    // within $10 lines of it the speed halves once (+0A); Y = +14 / 2 + +0E / 2 (the middle of its start and its end) and the hitbox
    // height +03 = |+15 - +09| less 1. Drawn as a column ($02:B143): the head ($C8E7 moving up, else $C8EB) at +0E, then one more
    // piece every $10 lines (+03 x 2 / $10 more) towards its start; each step down adds the carry of the draw
    private After Step23(int slot, ObjectRecord r)
    {
        _e.MoveWithScenery(r);
        if ((ushort)(r.X + 0x800) >= 0xA000) return After.Free;
        if (r.E != 0) r.E--;
        else
        {
            r.A += r.B;
            if ((_e.Clock & 7) == 0) _e.Sounds.Add(0x18);
            int d = (r.A >> 8) - (r.C >> 8) & 0xFF;
            if (d == 0)
            {
                r.E = 0xFFFF;
                _e.Sounds.Add(0x1F);
            }
            else
            {
                if ((d & 0x80) != 0) d = -d & 0xFF;
                if (d < 0x10 && (r.Vx & 0xFF) == 0)
                {
                    r.Vx = (ushort)(r.Vx & 0xFF00 | (r.Vx + 1) & 0xFF);
                    r.B = (ushort)((short)r.B >> 1);
                }
            }
            r.Y = (ushort)((r.D >> 1) + (r.A >> 1));
            int h = (r.D >> 8) - (r.Y >> 8) & 0xFF;
            if ((h & 0x80) != 0) h = -h & 0xFF;
            if (h != 0) h--;
            r.Mode = (ushort)(r.Mode & 0xFF | h << 8);
        }
        if (_e.Sprites is { } sprites)
        {
            bool up = (r.B & 0x8000) != 0;
            int picture = up ? 0xC8E7 : 0xC8EB, step = up ? 0x1000 : 0xF000;
            int lastDy = (byte)sprites.Definitions[picture][^1].Dy;
            int y = r.A;
            for (int left = (r.Mode >> 8) << 1; left >= 0; left -= 0x10)
            {
                sprites.DrawFlatAll(picture, r.X, y >> 8);
                int carry = lastDy + (y >> 8 & 0xFF) > 0xFF ? 1 : 0;   // $02:B143's last ADC
                y = y + step + carry & 0xFFFF;
            }
        }
        return After.Keep;
    }

    // ---- type $C6: the piston (M5 step 12aj2) ----

    public const int Piston = 0xC6;

    // $02:E380: its own init: a pool-B record ($02:AEAD) of the script's type, hitbox $1C06, 2 hit points (scaled, $02:B7AE), X $8800,
    // Y = +16 = the argument's low byte x 256, +0E = the argument's bit 8 (0 = out of the ceiling, 1 = out of the floor), +10 = 0,
    // +12 = $40 (the wait before it extends), +14 = 0 (the reach)
    private void InitC6(ScriptRecord record)
    {
        int s = _e.PoolB.Allocate();
        if (s < 0) return;
        var r = _e.PoolB.Slots[s];
        r.Kind = (ushort)record.Type;
        r.Mode = 0x1C06;
        r.Size = (byte)_e.ScaleHitPoints(2);
        r.Hit = 0;
        r.X = 0x8800;
        r.Y = r.E = (ushort)((record.Argument & 0xFF) << 8);
        r.A = (ushort)(record.Argument >> 8 & 1);
        r.B = 0;
        r.C = 0x40;
        r.D = 0;
    }

    // $02:E3C6: rides the scenery ($02:AEE9), freed at X + $800 >= $A000. A hit shortens its reach (+14) by half the hit count lines
    // (not below 0), plays sound 3 ($02:F298), resets its hit points to 2 and waits $20 steps (+10 = 0, +12 = $20); it cannot be
    // destroyed. After the wait (+10 = 1) the reach grows by $200 a step up to $3000. Drawn by three pieces ($02:B19B, first piece
    // only) from Y = +16 -/+ the reach: out of the ceiling (+0E bit 0 clear) the tip $C8F3 at the top, two shafts $C8EF below it, and
    // Y = +16 - reach; out of the floor the tip $C903 at the bottom, two shafts $C8FF above it, and Y = +16 + reach
    private After StepC6(int slot, ObjectRecord r)
    {
        _e.MoveWithScenery(r);
        if ((ushort)(r.X + 0x800) >= 0xA000) return After.Free;
        if (r.Hit != 0)
        {
            int cut = (r.Hit >> 1) << 8;
            int reach = r.D - cut & 0xFFFF;
            r.D = (ushort)((reach & 0x8000) != 0 ? 0 : reach);
            _e.Sounds.Add(3);
            r.Size = 2;
            r.Hit = 0;
            r.B = 0;
            r.C = 0x20;
        }
        if (r.B == 1)
        {
            int next = r.D + 0x200 & 0xFFFF;
            if (next < 0x3000) r.D = (ushort)next;
        }
        else if (--r.C == 0) r.B++;
        int shaft = (r.A & 2) << 2;
        bool floor = (r.A & 1) != 0;
        int y = floor ? r.E + r.D + 0x1000 : r.E - r.D - 0x1000;
        int step = floor ? -0x1000 : 0x1000;
        _e.Sprites?.DrawFirstFlat((floor ? 0xC903 : 0xC8F3) + shaft, r.X, (ushort)y);
        for (int n = 0; n < 2; n++)
        {
            y += step;
            _e.Sprites?.DrawFirstFlat((floor ? 0xC8FF : 0xC8EF) + shaft, r.X, (ushort)y);
        }
        r.Y = (ushort)(floor ? r.E + r.D : r.E - r.D);
        return After.Keep;
    }

    // ---- type $D6: a wall hatch that opens and fires (M5 step 12aj2) ----

    public const int Hatch = 0xD6;
    private ushort _counter0850;   // $0850: numbers the hatches (+16); never wrapped here

    // $02:F992: its own init: a pool-B record ($02:AEAD) of the script's type, hitbox $0C06, 16 hit points (scaled, $02:B7AE), +12 =
    // the argument's high byte (which picture list), Y = +10's value + $800 where +10 = the argument's low byte x 256 (then $20: the
    // wait before it acts), X $8E00, +0E (state) = +0A (the phase) = 0, +16 = the counter $0850 (then counted up). +14 = the tilemap
    // word address of its picture ($02:F73D): the record's position word + $108 gives the BG1 column (bits 3-8: column in the page
    // = bits 0-4, the second page = bit 5 -> + $400), + the argument's low byte x 4 (a row of 32 entries = 8 lines)
    private void InitD6(ScriptRecord record) => InitHatch(record, 0x8E00);
    private void InitD7(ScriptRecord record) => InitHatch(record, 0x8C00);   // $02:FAD7: the same with X $8C00

    private void InitHatch(ScriptRecord record, ushort x)
    {
        int s = _e.PoolB.Allocate();
        if (s < 0) return;
        var r = _e.PoolB.Slots[s];
        r.Kind = (ushort)record.Type;
        r.Mode = 0x0C06;
        r.Size = (byte)_e.ScaleHitPoints(0x10);
        r.Hit = 0;
        r.E = 0;
        int low = record.Argument & 0xFF;
        r.C = (ushort)(record.Argument >> 8 & 0xFF);
        r.Y = (ushort)((low << 8) + 0x800);
        int a0 = (record.TriggerWord + 0x108 & 0x1FF) >> 3;
        r.D = (ushort)((low << 2) + (a0 & 0x1F) + ((a0 & 0x20) << 5));
        _w0846 = _w0848 = (ushort)(a0 & 0x1F);   // ($02:F74E: globals, which the pictures use)
        r.X = x;
        r.A = 0;
        r.Vx = 0;
        r.E = _counter0850++;
        r.B = 0x20;
    }

    // $02:F9F0: rides the scenery ($02:AEE9), freed at X + $800 >= $A000. Damaged: sound 3; destroyed: it draws its wrecked picture
    // into BG1's video memory ($02:F76D: DrawHatchPicture) and dies ($02:BC56). State 0 counts +10 down; at 0 it goes to state 1,
    // takes the next phase (+0A + 1, 0-7) and loads +10 from $01:EC9F[phase]. State 1 waits for the clock ($D6 & 7) to equal +16 & 7,
    // then returns to state 0, draws the picture of its phase (DrawHatchPhase) and, at phase 4, lets out a pool-B $1C (hitbox
    // $0C06, 4 hit points scaled, from its X and Y, still, +0E = $C0, +10 = 0)
    private After StepD6(int slot, ObjectRecord r) => StepHatch(slot, r, false);
    private After StepD7(int slot, ObjectRecord r) => StepHatch(slot, r, true);

    private After StepHatch(int slot, ObjectRecord r, bool second)
    {
        _e.MoveWithScenery(r);
        if ((ushort)(r.X + 0x800) >= 0xA000) return After.Free;
        if (r.Hit != 0)
        {
            if (EnemySystem.TakeDamage(r))
            {
                DrawHatchPicture(r.D, second ? (r.C == 0 ? 0xFF03 : 0xFF47) : (r.C == 0 ? 0xFF89 : 0xFFD3));   // the wreck ($02:FABF, $02:FC34)
                return _e.Die(slot, r);
            }
            _e.Sounds.Add(3);
        }
        if (r.A == 0)
        {
            if (--r.B != 0) return After.Keep;
            r.A++;
            r.Vx = (ushort)(r.Vx + 1 & 7);
            r.B = (ushort)_hatch[8 + r.Vx];
            return After.Keep;
        }
        if ((r.E & 7) != (_e.Clock & 7)) return After.Keep;
        r.A = 0;
        DrawHatchPhase(r, second);   // the phase's picture ($02:FA5E, $02:FBA8)
        if (r.Vx != 4) return After.Keep;
        int s = _e.PoolB.Allocate();
        if (s >= 0 && second) SpawnE2(r, _e.PoolB.Slots[s]);
        else if (s >= 0)
        {
            var m = _e.PoolB.Slots[s];
            m.Kind = Rocket;
            m.Mode = 0x0C06;
            m.Size = (byte)_e.ScaleHitPoints(4);
            m.Hit = 0;
            m.X = r.X;
            m.Y = r.Y;
            m.Vx = 0;
            m.Vy = 0;
            m.A = 0xC0;
            m.B = 0;
        }
        return After.Keep;
    }


    // ---- the hatches' pictures in BG1's video memory ($02:F73D, $02:F76D; M5 step 12an) ----

    private const int HatchPicturesStart = 0xFEC0;   // pack table hatchPictures = $1E:FEC0-$FFEF
    private IReadOnlyList<int>? _hatchPictures;
    private ushort _w0840, _w0842, _w0846, _w0848;   // the picture writer's row start, run start, first column and column (global: the last hatch's)

    // $02:F76D with Y = the word address, X = a list in bank $1E: tilemap words written in a row (the copy queue, $00:AC7B: video memory only,
    // so they last until BG1's fetch copies that column again: Bg1Patches); $00FE + a byte: the next row starts that many words after the
    // row's start, the column back at $0846; $00FF the end. While the column $0848 has bit 5 set (past the 32 columns of the page), each word
    // goes to (column - $0846) + the row's start + $3E0, & $7FF: the next page's same row. $0848 is not reset at the start: it is what the last
    // init ($02:F73D) or the last picture left
    private void DrawHatchPicture(int address, int list)
    {
        if (_hatchPictures is not { } bytes) return;
        int i = list - HatchPicturesStart, run = address;
        _w0840 = _w0842 = (ushort)address;
        while (i >= 0 && i + 1 < bytes.Count)
        {
            int word = bytes[i] | bytes[i + 1] << 8;
            i += 2;
            if (word == 0xFF) break;
            if (word == 0xFE)
            {
                run = _w0840 = _w0842 = (ushort)(bytes[i++] + _w0840);
                _w0848 = _w0846;
                continue;
            }
            if ((_w0848 & 0x20) != 0) run = (_w0848 - _w0846 + _w0842 + 0x3E0) & 0x7FF;
            if (run is >= 0 and < 0x800) _bg1Patches[run] = (ushort)word;   // (BG1's 64 x 32 map at word 0; nothing here reaches past it)
            run++;
            _w0848++;
        }
        Bg1PatchVersion++;
    }

    // the list pointer for a hatch's phase picture: $1E:FF58 ($D6) or $FEC0 ($D7) + 2 x ($01:EC97[phase] + 4 x the argument's high byte)
    private void DrawHatchPhase(ObjectRecord r, bool second)
    {
        if (_hatchPictures is not { } bytes) return;
        int at = (second ? 0xFEC0 : 0xFF58) + 2 * (_hatch[r.Vx & 7] + 4 * r.C) - HatchPicturesStart;
        if (at >= 0 && at + 1 < bytes.Count) DrawHatchPicture(r.D, bytes[at] | bytes[at + 1] << 8);
    }
    // ---- type $93: the burst blast of explosion kind 7 (M5 step 12aj2) ----

    public const int Burst93 = 0x93;

    // $02:C6DA: rides the scenery, freed at X + $800 >= $A000 or when its timer (+0A) runs out; three small blasts at the offsets in
    // +10, +12 and +14 (X high byte x 256 and Y high byte x 256 added to its X, Y: the $13 of stage 2, $02:C5BF) drawn flat ($02:B1DB)
    // from $8C35 - 4 x timer, four more each; the first takes the carry of that subtraction (always set while the timer is above 0)
    private After StepBurst93(int slot, ObjectRecord r)
    {
        _e.MoveWithScenery(r);
        if (EnemySystem.OffSideScreen(r) || --r.Vx == 0) return After.Free;
        int sum = (ushort)(-(r.Vx << 2)) + 0x8C35;
        int definition = sum & 0xFFFF, carry = sum >> 16;
        ushort[] offsets = [r.B, r.C, r.D];
        for (int i = 0; i < 3; i++)
        {
            int x = ((offsets[i] & 0xFF) << 8) + r.X + carry;
            carry = x >> 16;
            int y = (offsets[i] & 0xFF00) + r.Y + carry;
            _e.Sprites?.DrawAtFlat(definition, (ushort)x, (ushort)y);
            definition += 4;
            carry = 0;
        }
        return After.Keep;
    }

    // ---- type $D7 (the second hatch, which lets out $E2) and $E2 (a homing missile) (M5 step 12aj2) ----

    public const int Hatch2 = 0xD7, Homer = 0xE2;

    // $02:FBDF: the $E2 a $D7 lets out at phase 4: hitbox $0C06, 4 hit points (scaled), X = the hatch's X - $800 and, when the hatch's
    // +12 is even, its X again with +0E = 0 and Y + $F700 (up), else +0E = $80 and Y + $1000 (down); +0A, +0C, +10 cleared, +16 = 2
    private void SpawnE2(ObjectRecord hatch, ObjectRecord m)
    {
        m.Kind = Homer;
        m.Mode = 0x0C06;
        m.Size = (byte)_e.ScaleHitPoints(4);
        m.Hit = 0;
        int offset;
        if ((hatch.C & 1) == 0)
        {
            m.X = hatch.X;
            m.A = 0;
            offset = 0xF700;
        }
        else
        {
            m.X = (ushort)(hatch.X - 0x800);
            m.A = 0x80;
            offset = 0x1000;
        }
        m.Y = (ushort)(hatch.Y + offset);
        m.Vx = 0;
        m.Vy = 0;
        m.B = 0;
        m.E = 2;
    }

    // $02:FC4C: from the stage position $1F70 on it dies at once ($02:BC56). Moves ($02:AF18, carry 0), freed at Y $D000 or X $9000;
    // destroyed or on a ground tile ($00:E21C at 0): its death (no hit sound). While +16 counts down (2 steps) it keeps its heading
    // +0E; then, until it has come within 4 pixels and 8 lines of the ship (+10 = 1: it then flies on without drawing a velocity), it
    // turns by 2 towards the ship ($02:BAF4, $02:BBA0). The velocity ($02:BBAE) is x 1 (difficulty 0), x 1.5 (1) or x 2.5 (2 and 3).
    // Drawn $C96F + ((+0E + 8) & $F0) / 4 ($02:B19B) and, on odd clocks, its flame $C90F four times the opposite heading's velocity
    // behind it, less 4 pixels and 8 lines ($02:B1DB)
    private After StepE2(int slot, ObjectRecord r)
    {
        if ((short)StagePosition() >= 0x1F70) return _e.Die(slot, r);
        _e.MoveWithVelocity(r, 0);
        if (r.Y >= 0xD000 || r.X >= 0x9000) return After.Free;
        if (EnemySystem.TakeDamage(r)) return _e.Die(slot, r);
        if (_e.GroundAhead(r, 0)) return _e.Die(slot, r);
        bool steer = true;
        if (r.E != 0) r.E--;
        else if (r.B != 0) steer = false;
        else
        {
            int target = _e.AngleToShipSide(r) & 0xFF;
            int heading = r.A & 0xFF;
            if (heading != target) heading = ((heading - target) & 0x80) != 0 ? heading + 2 & 0xFF : heading - 2 & 0xFF;
            r.A = (ushort)heading;
        }
        if (steer)
        {
            var (vx, vy) = _e.Tables.VelocityBBAE(r.A & 0xFF);
            int sx = (short)vx, sy = (short)vy;
            if (_e.Difficulty == 0) { r.Vx = vx; r.Vy = vy; }
            else
            {
                int mul = _e.Difficulty < 2 ? 0 : 1;   // x 1.5: v + v / 2; x 2.5: 2 v + v / 2
                r.Vx = (ushort)((sx << mul) + (sx >> 1));
                r.Vy = (ushort)((sy << mul) + (sy >> 1));
            }
            if (Apart(r.X, _e.Ship.X) < 0x400 && Apart(r.Y, _e.Ship.Y) < 0x800) r.B = 1;
        }
        _e.Sprites?.DrawFirstFlat(0xC96F + ((r.A + 8 & 0xF0) >> 2), r.X, r.Y);
        var (bx, by) = _e.Tables.VelocityE129((r.A + 0x80) & 0xFF);
        if ((_e.Clock & 1) != 0)
            _e.Sprites?.DrawAtFlat(0xC90F, (ushort)((bx << 2) + r.X - 0x400), (ushort)((by << 2) + r.Y - 0x800));
        return After.Keep;
    }

    // ---- pool A $29 and $2A: the dropship's pieces (M5 step 12aj2) ----

    public const int PieceA = 0x29, PieceB = 0x2A;

    // $02:8DD9: ends on a ground tile (every other step, $02:8C2C), moves ($02:AF18, carry 0), freed at Y $D000 or X $9000. Its
    // velocity eases towards the targets +0E (by 4) and +10 (by 8); +12 counts; drawn $CA97 + (+12 & $C), first piece flat ($02:B19B)
    private After Step29(int slot, ObjectRecord r)
    {
        if (((_e.PoolA.AddressOf(slot) ^ _e.Offsets.Alternate) & 8) != 0 && _e.SideGroundUnderShot(r)) return After.Free;
        _e.MoveWithVelocity(r, 0);
        if (r.Y >= 0xD000 || r.X >= 0x9000) return After.Free;
        r.Vx = Ease(r.Vx, r.A, 4);
        r.Vy = Ease(r.Vy, r.B, 8);
        r.C++;
        _e.Sprites?.DrawFirstFlat(0xCA97 + (r.C & 0x0C), r.X, r.Y);
        return After.Keep;
    }

    // one step of $02:8DF4: equal stays; the sign of (v - target) as the 16-bit subtraction leaves it (N flag) decides
    private static ushort Ease(ushort v, ushort target, int step)
    {
        if (v == target) return v;
        return (ushort)(((v - target) & 0x8000) != 0 ? v + step : v - step);
    }

    // $02:8E2F: moves ($02:AF18, carry 0), freed at Y $D000 or X $9000; its vx grows by $10 a step and its vy too once it is not 0; +0E
    // counts; drawn $CA8B + (+0E & 4), first piece flat
    private After Step2A(int slot, ObjectRecord r)
    {
        _e.MoveWithVelocity(r, 0);
        if (r.Y >= 0xD000 || r.X >= 0x9000) return After.Free;
        r.Vx += 0x10;
        if (r.Vy != 0) r.Vy += 0x10;
        r.A++;
        _e.Sprites?.DrawFirstFlat(0xCA8B + (r.A & 4), r.X, r.Y);
        return After.Keep;
    }

    // ---- pool A $33 (the hopper's shot) and $31 (the $C3's shot) (M5 step 12ak) ----

    public const int CarrierShot = 0x31;

    // $02:8ABB: ends on a ground tile (every other step, $02:8C2C), moves ($02:AF18, carry 0), freed past the side bounds (X + $800
    // from $A000); drawn flat ($02:B143) $C95F moving left, else $C963
    private After StepShot33(int slot, ObjectRecord r)
    {
        if (((_e.PoolA.AddressOf(slot) ^ _e.Offsets.Alternate) & 8) != 0 && _e.SideGroundUnderShot(r)) return After.Free;
        _e.MoveWithVelocity(r, 0);
        if (EnemySystem.OffSideScreen(r)) return After.Free;
        _e.Sprites?.DrawFlatAll((r.Vx & 0x8000) != 0 ? 0xC95F : 0xC963, r.X, r.Y >> 8);
        return After.Keep;
    }

    // $02:8AE5: as $33 (ground, move, freed at Y $F000 or X $9000); drawn $CB5B (moving down) or $CB6B + (clock & $C), first piece flat
    private After StepShot31(int slot, ObjectRecord r)
    {
        if (((_e.PoolA.AddressOf(slot) ^ _e.Offsets.Alternate) & 8) != 0 && _e.SideGroundUnderShot(r)) return After.Free;
        _e.MoveWithVelocity(r, 0);
        if (r.Y >= 0xF000 || r.X >= 0x9000) return After.Free;
        _e.Sprites?.DrawFirstFlat(((r.Vy & 0x8000) == 0 ? 0xCB5B : 0xCB6B) + (_e.Clock & 0x0C), r.X, r.Y);
        return After.Keep;
    }

    // ---- pool A $03: a beam of six segments (M5 step 12ak) ----

    public const int Trail = 0x03;

    // $02:8656: the head's position comes back from +12/+14; ends on a ground tile (every other step, $02:8C2C), moves ($02:AF18,
    // carry 0), freed at Y $F000 or X $9000; the head is saved in +12/+14, then six segments +10 drawn ($02:B19B) 2 x the velocity
    // apart ($02:86C4); the record is left 8 x the velocity (odd clocks) or 4 x (even) ahead of the head (where it hits)
    private After Step03(int slot, ObjectRecord r)
    {
        r.X = r.C;
        r.Y = r.D;
        if (((_e.PoolA.AddressOf(slot) ^ _e.Offsets.Alternate) & 8) != 0 && _e.SideGroundUnderShot(r)) return After.Free;
        _e.MoveWithVelocity(r, 0);
        if (r.Y >= 0xF000 || r.X >= 0x9000) return After.Free;
        r.C = r.X;
        r.D = r.Y;
        for (int n = 0; n < 6; n++)
        {
            _e.Sprites?.DrawFirstFlat(r.B, r.X, r.Y);
            r.X = (ushort)((r.Vx << 1) + r.X);
            r.Y = (ushort)((r.Vy << 1) + r.Y);
        }
        int k = (_e.Clock & 1) != 0 ? 3 : 2;
        r.X = (ushort)((r.Vx << k) + r.C);
        r.Y = (ushort)((r.Vy << k) + r.D);
        return After.Keep;
    }

    // ---- type $C7: a lightning flash across the base (M5 step 12ak) ----

    public const int Flash = 0xC7;

    // $02:E09B: its own init: a pool-B record ($02:AEAD) of the script's type, no hitbox or hit points, X $8800, Y = +0A = the argument's
    // low byte x 256 and +0C = its high byte x 256 (the two heights it strikes at), +0E (state) and +10 (counter) cleared. Then $02:E0D6
    // sets up the band's picture: the HDMA table at $7E:FA00 (two blocks of 112 repeated lines from $FA10, two bytes a line: window 1's
    // left and right edges $2126/$2127, all lines $0001 = empty), $2130 = $10 (maths only inside the colour window), $2131 = $33 (add on
    // BG1, BG2, the sprites and the backdrop), $2132 = $FF, $2125 = $20 (the colour window = window 1), $3E = $800D ($00:9B42: channel 7,
    // mode 1 indirect, to $2126)
    private void InitC7(ScriptRecord record)
    {
        int s = _e.PoolB.Allocate();
        if (s < 0) return;
        var r = _e.PoolB.Slots[s];
        r.Kind = (ushort)record.Type;
        r.Mode = 0;
        r.Size = 0;
        r.Hit = 0;
        r.X = 0x8800;
        r.Y = r.Vx = (ushort)((record.Argument & 0xFF) << 8);
        r.Vy = (ushort)((record.Argument >> 8 & 0xFF) << 8);
        r.A = 0;
        r.B = 0;
        _flashWindow = new ushort[FlashLines];
        Array.Fill(_flashWindow, (ushort)1);
        FlashColour = 0x7FFF;
    }

    private const int FlashLines = 224;
    private ushort[]? _flashWindow;

    /// <summary>The flash $C7's band ($3E = $800D): window 1's edges for each picture line (low byte left, high byte right; left above right is empty), null
    /// before the first flash; the fixed colour (BGR555) added inside it on BG1, BG2, the sprites (palettes 4-7) and the backdrop.</summary>
    public IReadOnlyList<ushort>? FlashWindow => _flashWindow;
    public int FlashColour { get; private set; }

    // $02:E246: the band's lines in the table: m = (A >> 2) + 1 around the flash's line L (+08's high byte): lines L - m - 2 and L - m - 1 empty,
    // L - m to L + m - 1 the window word, L + m and L + m + 1 empty (lines outside the table's 224 are not kept: the flash's two heights never reach them)
    private void FlashBand(ObjectRecord r, int a, ushort window)
    {
        if (_flashWindow == null) return;
        int m = (a >> 2) + 1, line = r.Y >> 8;
        for (int k = -m - 2; k < m + 2; k++)
        {
            int i = line + k;
            if (i >= 0 && i < FlashLines) _flashWindow[i] = k < -m || k >= m ? (ushort)1 : window;
        }
    }

    // $02:E14E: rides the scenery ($02:AEE9), freed at X + $800 >= $A000 (the band's lines emptied first: $02:E239, m = 16). State 0 waits
    // until X reaches $1000 (on screen), then picks a strike (+0E = 1 or 2 by the low bit of a draw) and +10 = $C0. In a strike Y = +0A (1)
    // or +0C (2) and +10 falls by 2 a step: at 0 the state returns to 0 and the band's lines are emptied (m = 1); at $80 sound 7; while it is
    // $80 or more sparks fly from it (a draw & $1F + $B0 through $00:C65C) while X is on screen; below $80 it is a bolt: the fixed colour
    // red +10 / 4, green +10 / 8 ($2132), and unless (X - $400) x 2 carries, the band's lines with m = +10 / 8 + 1 from the screen's left edge
    // to that word's high byte; the ship is struck ($1005 = 1) when it is within m x 256 lines of Y and the ship's X is at or left of the flash's
    private After StepC7(int slot, ObjectRecord r)
    {
        _e.MoveWithScenery(r);
        if ((ushort)(r.X + 0x800) >= 0xA000)
        {
            FlashBand(r, 0x3F, 1);
            return After.Free;
        }
        if (r.A is not (1 or 2))
        {
            if (r.X < 0x1000) return After.Keep;
            r.A = (ushort)((_e.Rng.Next() & 1) + 1);
            r.B = 0xC0;
            return After.Keep;
        }
        r.Y = r.A == 1 ? r.Vx : r.Vy;
        r.B = (ushort)(r.B - 2);
        if (r.B == 0)
        {
            r.A = 0;
            FlashBand(r, 0, 1);
            return After.Keep;
        }
        if (r.B == 0x80) _e.Sounds.Add(7);
        if ((r.B & 0x80) != 0)
        {
            if ((r.X & 0x8000) != 0) return After.Keep;
            _e.Effects?.Throw(r.X, r.Y, (_e.Rng.Next() & 0x1F) + 0xB0);
            return After.Keep;
        }
        FlashColour = (r.B >> 2) & 0x1F | (r.B >> 3) << 5;
        int edge = (ushort)(r.X - 0x400) << 1;
        if ((edge & 0x10000) != 0) return After.Keep;
        FlashBand(r, r.B >> 1, (ushort)(edge & 0xFF00));
        int reach = ((r.B >> 3) + 1) << 8;
        if (Apart(r.Y, _e.Ship.Y) < reach && r.X >= _e.Ship.X) _e.Ship.Hit = 1;
        return After.Keep;
    }

    // ---- the machine group: $24 (the machine), $2F (two claws), $32 (two guns), $2D (the claws' magnets) (M5 step 12ak) ----
    // $24's init fills pool B's first six records: B0 the machine, B1/B2 the claws, B3/B4 the guns, B5 a type-$01 record (the hit
    // target on its core). While it lives it owns BG1: it stops the stage scroll and moves BG1's pixels itself half a pixel a step.

    public const int Machine = 0x24, Claw = 0x2F, MachineGun = 0x32;
    private const int CoreSlot = 5;
    private ushort _w0606, _w0608, _w060A, _w060C, _w060E, _w0610, _w0612;   // the machine's words
    private readonly IReadOnlyList<int> _machineTiles, _clawLinks;
    private readonly IReadOnlyList<int>? _machineColours;   // $04:E7AF: the flash's colours (palettes 4 and 7) and the pulse's two

    /// <summary>$0610: the machine's hit flash (counts down by $20; M9 step 4c: its colours, <see cref="FlashColours"/>).</summary>
    public ushort Flash0610 => _w0610;

    // $05:AB2E: while the flash runs, palette 4 (even clocks, $04:E7B1) or palette 7 (odd clocks, $04:E811), entries 1-15, each
    // channel moved toward white by $05:B909 with the weight $FF - $0610's low byte (after its fall: $9F, $BF, $DF, $FF)
    private void FlashColours()
    {
        if (_machineColours == null) return;
        int weight = (_w0610 & 0xFF) ^ 0xFF;
        bool odd = (_e.Clock & 1) != 0;
        int first = odd ? 112 : 64, from = odd ? 48 : 0;
        for (int k = 1; k < 16; k++) _e.Palette.Set(first + k, PaletteBuffer.Whiten(_machineColours[from + k], weight));
    }

    private void SetHitPoints(ObjectRecord r, int value)   // a 16-bit store at +04: the hit points and +05
    {
        int v = _e.ScaleHitPoints(value);
        r.Size = (byte)v;
        r.Hit = (byte)(v >> 8);
    }

    private static void Place(ObjectRecord r, ushort kind, ushort mode)
    {
        r.Kind = kind;
        r.Mode = mode;
        r.X = 0x8800;
        r.Y = 0x7000;
    }

    // $05:AA08: pool B cleared ($02:BC29), then B0 = the machine (the script's type, hitbox $241A, $F0 hit points scaled, +0A-+10 = 0),
    // B1/B2 claws $2F (hitbox $0C06, 1 hit point, +0E = 0, +14 = 0 (upper) / 1 (lower)), B3/B4 guns $32 (hitbox $0C06, $A0 hit points
    // scaled, +0A = $20 / $60 (angle), +0C = $5000 (reach), +0E = $20 (its change), +12 = +14 = 0), B5 a type-$01 hit target (hitbox
    // $0C06, $F0 hit points scaled), all at X $8800, Y $7000; $D2 = 1, $0600 = $24, $060A-$0612 = 0
    private void Init24(ScriptRecord record)
    {
        foreach (var s in _e.PoolB.Slots) { s.Kind = 0; s.Mode = 0; }
        var p = _e.PoolB.Slots;
        Place(p[0], (ushort)(record.Type & 0xFF), 0x241A);
        SetHitPoints(p[0], 0xF0);
        p[0].Vx = p[0].Vy = p[0].A = p[0].B = 0;
        for (int k = 1; k <= 2; k++)
        {
            Place(p[k], Claw, 0x0C06);
            p[k].Size = 1;
            p[k].Hit = 0;
            p[k].A = 0;
            p[k].D = (ushort)(k - 1);
        }
        for (int k = 3; k <= 4; k++)
        {
            Place(p[k], MachineGun, 0x0C06);
            SetHitPoints(p[k], 0xA0);
            p[k].Vx = (ushort)(k == 3 ? 0x20 : 0x60);
            p[k].Vy = 0x5000;
            p[k].A = 0x20;
            p[k].C = p[k].D = 0;
        }
        Place(p[CoreSlot], Link, 0x0C06);
        SetHitPoints(p[CoreSlot], 0xF0);
        _e.Script!.PaletteRequest = 1;
        _e.SectionMode = Machine;
        _w060A = _w060C = _w060E = _w0610 = _w0612 = 0;
    }

    // $05:B7AE: a turret $1B the machine lets out at a fixed BG1 position (hitbox $0C06, 4 hit points scaled, X $8800, Y $1800 (side 0)
    // or $C800, +0E = the side, +10 = 0; +12/+14 left as the slot had them)
    private void MakeTurret(int side)
    {
        int s = _e.PoolB.Allocate();
        if (s < 0) return;
        var r = _e.PoolB.Slots[s];
        r.Kind = Turret;
        r.Mode = 0x0C06;
        SetHitPoints(r, 4);
        r.X = 0x8800;
        r.Y = (ushort)(side == 0 ? 0x1800 : 0xC800);
        r.A = (ushort)side;
        r.B = 0;
    }

    // $05:B082: the core's pulse: $0612's low byte + 2; its triangle (the byte, inverted from $80 on) doubled scales the colours
    // $04:E82B and $E82D ($00:D294) into entries 126 and 127
    private void Pulse()
    {
        _w0612 = (ushort)(_w0612 & 0xFF00 | (_w0612 + 2) & 0xFF);
        if (_machineColours == null) return;
        int t = _w0612 & 0xFF;
        if (t >= 0x80) t ^= 0xFF;
        t = t << 1 & 0xFF;
        _e.Palette.Set(126, PaletteBuffer.Scale(_machineColours[62], t));
        _e.Palette.Set(127, PaletteBuffer.Scale(_machineColours[63], t));
    }

    // $05:AB22, the machine's step (r is B0):
    // (1) the hit flash $0610 falls by $20 and its colours are whitened into palette 4 or 7 (FlashColours);
    // (2) from stage position $22FF it owns BG1: the first time the stage scroll stops ($0810 = 0) and $0608 = the stage position; then
    //     every step $0606/$0608 + $8000 (half a pixel) and $1E20 = $0608 (BG1's columns are copied to video memory, $00:C459: the
    //     renderer's); at $0608 & $1FF = $1AD / $10D a gun $C3 (ceiling / floor), $88 / $08 a turret $1B (difficulty 1 on), $78 / $1F8
    //     another (difficulty 2 on); each position holds two steps, so each makes two;
    // (3) while B5 is the hit target it sits at X - $1400, Y - $1000; in states 1 on, on even clocks, its hits come off its hit points
    //     (8 bits): left alive, sound 8 and the flash $0610 = $80; destroyed the first time: the core's wreck is drawn into BG1's
    //     tilemap (rows 11-14, columns 32-35, from $1E:FDA8; also queued to video memory), a blast $15 at X - $1800, Y - $1000, sound
    //     $45, and its hit points $F0 (scaled) again; the second time: state 3 and B5 becomes a blast $15 (+0A = $18; colours 126-127
    //     cleared, $02:B91F: the score);
    // (4) $0602 = $138 - (X / 128, nine bits), $0604 = $70 - Y's high byte;
    // (5) its state +0E ($05:ADAF): 0 comes in (rides the scenery, X + $30, until X < $4000; at count $100 the fetch keeps rows $0830/
    //     $0832 = $400/$A00); 1 waits $80 steps (the claws go at $40 and $20), then state 2 round the centre +0A/+0C, $D2 = 2; 2 circles
    //     (angle +10 + 1, X = centre + 2 x the $02:BC02 vector, Y = centre + its Y) until $060C has counted $3000 steps: state 5; 3 is
    //     destroyed (falls 8 a step to Y $7E00, rides the scenery, a random blast, burst or smoke each step) until it is off the left
    //     edge: state 4; 5 leaves (X + $20) and, off the left edge, clears B1-B5: state 4; 4 erases the machine's columns from BG1's
    //     tilemap (14 steps, rows 9-18 from column 45 leftwards), then waits until the stage position and $0608 agree in their low 9 bits:
    //     the scroll runs again ($0810 = $80), $D2 = 0, $0600 = 0 and it is freed
    private After Step24(int slot, ObjectRecord r)
    {
        var p = _e.PoolB.Slots;
        if (_w0610 != 0)
        {
            _w0610 -= 0x20;
            FlashColours();
        }
        var scroll = _e.Scroll!;
        if (StagePosition() >= 0x22FF)
        {
            if (_w060A == 0)
            {
                scroll.Bg1.Speed = 0;
                _w0608 = StagePosition();
                _w0606 = 0;
                _w060A++;
            }
            int sum = _w0606 + 0x8000;
            _w0606 = (ushort)sum;
            _w0608 = (ushort)(_w0608 + (sum >> 16));
            scroll.Bg1.SetPosition(_w0608);
            switch (_w0608 & 0x1FF)
            {
                case 0x1AD: MakeGun(0); break;
                case 0x10D: MakeGun(1); break;
                case 0x088: if (_e.Difficulty != 0) MakeTurret(0); break;
                case 0x008: if (_e.Difficulty != 0) MakeTurret(1); break;
                case 0x078: if (_e.Difficulty >= 2) MakeTurret(0); break;
                case 0x1F8: if (_e.Difficulty >= 2) MakeTurret(1); break;
            }
        }
        var core = p[CoreSlot];
        if (core.Kind == Link)
        {
            core.X = (ushort)(r.X - 0x1400);
            core.Y = (ushort)(r.Y - 0x1000);
            if (r.A != 0 && (_e.Clock & 1) == 0 && core.Hit != 0)
            {
                int left = core.Size - core.Hit;
                core.Size = (byte)left;
                core.Hit = 0;
                if (left > 0)
                {
                    _e.Sounds.Add(8);
                    _w0610 = 0x80;
                }
                else if (_w060E != 0)
                {
                    r.A = 3;
                    core.Kind = 0x15;
                    core.Mode = 0;
                    core.Vx = 0x18;
                    _e.Palette.Set(126, 0);   // $05:AC9F: the pulse's colours cleared
                    _e.Palette.Set(127, 0);
                    _e.AddScore(_e.Data.DeathOf(Machine).Score);   // $02:B91F with $04:B3FE, the machine's entry of the death table
                }
                else
                {
                    if (_e.SideGround is { } ground)
                        for (int row = 0; row < 4; row++)
                            for (int i = 0; i < 4; i++) ground.Write(32 + i, 11 + row, (ushort)_machineTiles[row * 4 + i]);
                    int s = _e.PoolB.Allocate();
                    if (s >= 0)
                    {
                        var b = p[s];
                        b.Kind = 0x15;
                        b.Mode = 0;
                        b.X = (ushort)(r.X - 0x1800);
                        b.Y = (ushort)(r.Y - 0x1000);
                        b.Vx = 0x18;
                    }
                    _e.Sounds.Add(0x45);
                    SetHitPoints(core, 0xF0);
                    _w060E++;
                }
            }
        }
        int v = r.X & 0xFF80, a = (v << 1 & 0xFFFF) + (v >> 15);
        _e.HScroll!.Quarter = (ushort)(0x138 - ((a >> 8 | a << 8) & 0xFFFF));
        Height0604 = (ushort)(0x70 - (r.Y >> 8));
        switch (r.A)
        {
            case 0:
                if (++r.B == 0x100 && _e.SideGround is { } g) (g.ProtectFrom, g.ProtectTo) = (0x400, 0xA00);
                _e.MoveWithScenery(r);
                r.X += 0x30;
                if (r.X < 0x4000)
                {
                    r.A++;
                    r.B = 0x80;
                    SetHitPoints(core, 0xF0);
                }
                break;
            case 1:
                Pulse();
                if (--r.B == 0)
                {
                    r.A++;
                    r.B = 0xC0;
                    _e.Script!.PaletteRequest = 2;
                    var (vx, vy) = _e.Tables.VelocityE329(0xC1);
                    r.Vx = (ushort)(r.X - (vx << 1));
                    r.Vy = (ushort)(r.Y - vy);
                }
                else if (r.B == 0x20) p[2].A = 1;
                else if (r.B == 0x40) p[1].A = 1;
                break;
            case 2:
            {
                Pulse();
                if (++_w060C >= 0x3000) r.A = 5;
                r.B++;
                var (vx, vy) = _e.Tables.VelocityE329(r.B & 0xFF);
                r.X = (ushort)((vx << 1) + r.Vx);
                r.Y = (ushort)(vy + r.Vy);
                break;
            }
            case 3:
                if ((ushort)(r.Y + 8) < 0x7E00) r.Y += 8;
                _e.MoveWithScenery(r);
                if ((r.X & 0x8000) != 0 && r.X < 0xC000) { r.A++; r.B = 0; break; }
                Debris(r);
                break;
            case 4:
                if (r.B < 0x0E)
                {
                    r.B++;
                    if (_e.SideGround is { } ground)
                        for (int row = 9; row < 19; row++) ground.Write(46 - r.B, row, 0);
                    break;
                }
                if ((StagePosition() & 0x1FF) != (_w0608 & 0x1FF)) break;
                scroll.Bg1.Speed = 0x80;
                _e.Script!.PaletteRequest = 0;
                _e.SectionMode = 0;
                return After.Free;
            case 5:
                Pulse();
                _e.MoveWithScenery(r);
                r.X += 0x20;
                if ((r.X & 0x8000) != 0 && r.X < 0xC000)
                {
                    r.A = 4;
                    r.B = 0;
                    for (int k = 1; k <= CoreSlot; k++) { p[k].Kind = 0; p[k].Mode = 0; }
                }
                break;
        }
        return After.Keep;
    }

    // $05:AEA1: the falling wreck throws a random 0-15: 0 a blast $15 (sound $39), odd a burst $93 at X - $1800, Y - $1000 (+0A = 5,
    // three offsets (random & $0F07) | $F0F8), even a smoke $45 (+0A = random & $FF, +0C = $FF00, +0E = $1C); the blast and the smoke
    // at X + (random & $3FFF) - $2000, Y + (random & $1FFF); the burst keeps the slot's +04
    private void Debris(ObjectRecord r)
    {
        int k = _e.Rng.Next() & 0x0F;
        int s = _e.PoolB.Allocate();
        if (s < 0) return;
        var n = _e.PoolB.Slots[s];
        if ((k & 1) != 0)
        {
            n.Kind = Burst93;
            n.Mode = 0;
            n.Vx = 5;
            n.B = (ushort)(_e.Rng.Next() & 0x0F07 | 0xF0F8);
            n.C = (ushort)(_e.Rng.Next() & 0x0F07 | 0xF0F8);
            n.D = (ushort)(_e.Rng.Next() & 0x0F07 | 0xF0F8);
            n.X = (ushort)(_e.PoolB.Slots[0].X - 0x1800);
            n.Y = (ushort)(_e.PoolB.Slots[0].Y - 0x1000);
            return;
        }
        n.Kind = (ushort)(k == 0 ? 0x15 : 0x45);
        n.Mode = 0;
        n.Size = 0;
        n.Hit = 0;
        n.X = (ushort)((_e.Rng.Next() & 0x3FFF) - 0x2000 + r.X);
        n.Y = (ushort)((_e.Rng.Next() & 0x1FFF) + r.Y);
        if (k == 0)
        {
            n.Vx = 0x18;
            _e.Sounds.Add(0x39);
            return;
        }
        n.Vx = (ushort)(_e.Rng.Next() & 0xFF);
        n.Vy = 0xFF00;
        n.A = 0x1C;
    }

    // ---- $2F: a claw on a chain (B1 upper, B2 lower) ----

    private ushort AnchorY(ObjectRecord claw) => (ushort)(((_e.PoolB.Slots[0].Y >> 8) + (claw.D == 0 ? -0x1E : 0x1E) & 0xFF) << 8);

    // $05:B0B4: with the machine destroyed (its state 3) a claw in state 5 dies ($02:BC56), any other goes to state 4. States ($05:B0E0):
    // 0 sits at the machine (X, Y -/+ $1E00), drawn $CBF3 (upper) / $CBE7 (lower) ($02:B143); 1 launches: velocity 2 x the $02:BBC7
    // vector of $20 (upper) / $60 ($02:BBDA), state 2, and sits this step; 2 flies ($02:AF18, carry 0) to Y $1000 / $D000, there stops,
    // state 3, +10 = $30, sound $21; 3 waits ($02:AF18) until the scenery has carried it left of the machine, then state 4, sound $1F, its
    // mark in BG1 (video memory only, from the RAM tilemap's entry under it) and a magnet $2D below / above it ($05:B3B2); 4 flies back
    // to its anchor (X, Y -/+ $1E lines: the $02:BBEF velocity of the angle $02:BB12 to it) and within 8 lines and 4 pixels state 5,
    // +10 = $20; 5 sits, and unless the machine is leaving (state 5) after $20 steps launches again (state 1). Away from the machine it
    // is drawn with its chain ($05:B316); in state 3 its picture blinks by +10 (counting down: + (+10 & $30) / 4)
    private After Step2F(int slot, ObjectRecord r)
    {
        var body = _e.PoolB.Slots[0];
        if (body.A == 3)
        {
            if (r.A == 5) return _e.Die(slot, r);
            r.A = 4;
        }
        int picture = r.D == 0 ? 0xCBF3 : 0xCBE7;
        switch (r.A)
        {
            case 0:
                return Sit(r);
            case 1:
            {
                var (vx, vy) = _e.Tables.VelocityE129(r.D == 0 ? 0x20 : 0x60);
                r.Vx = (ushort)(vx << 1);
                r.Vy = (ushort)(vy << 1);
                r.A++;
                return Sit(r);
            }
            case 2:
                _e.MoveWithVelocity(r, 0);
                if (r.D == 0 ? r.Y < 0x1000 : r.Y >= 0xD000)
                {
                    r.Y = (ushort)(r.D == 0 ? 0x1000 : 0xD000);
                    r.Vx = r.Vy = 0;
                    r.A++;
                    r.B = 0x30;
                    _e.Sounds.Add(0x21);
                }
                break;
            case 3:
                _e.MoveWithVelocity(r, 0);
                if (r.X < body.X)
                {
                    r.A++;
                    _e.Sounds.Add(0x1F);
                    MakeWell(r.X, r.D);
                }
                if (r.B != 0)
                {
                    r.B--;
                    picture += (r.B & 0x30) >> 2;
                }
                _e.Sprites?.DrawFlatAll(picture, r.X, r.Y >> 8);
                Chain(r);
                return After.Keep;
            case 4:
            {
                ushort anchor = AnchorY(r);
                int angle = _e.Angle(r.X >> 8, r.Y >> 9, body.X >> 8, anchor >> 9);
                (r.Vx, r.Vy) = _e.VelocityBullet(angle);
                _e.MoveWithVelocity(r, 0);
                if (Apart(r.Y, anchor) < 0x800 && Apart(r.X, body.X) < 0x400)
                {
                    r.A++;
                    r.B = 0x20;
                }
                break;
            }
            default:
                if (body.A != 5 && --r.B == 0) r.A = 1;
                return Sit(r);
        }
        _e.Sprites?.DrawFlatAll(picture, r.X, r.Y >> 8);
        Chain(r);
        return After.Keep;
    }

    // $05:B0EC: at the machine
    private After Sit(ObjectRecord r)
    {
        var body = _e.PoolB.Slots[0];
        r.X = body.X;
        r.Y = (ushort)(body.Y + (r.D == 0 ? -0x1E00 : 0x1E00));
        _e.Sprites?.DrawFlatAll(r.D == 0 ? 0xCBF3 : 0xCBE7, r.X, r.Y >> 8);
        return After.Keep;
    }

    // $05:B316: the chain from the claw to its anchor: links $CBE7 + 4 x $01:F7ED[angle / 16] ($02:B19B) one $02:BC02 vector apart until
    // within $10 lines of the anchor, and one more; the claw's position is kept. (The loop's adds take the carry of the compares: the
    // links' places may be a sub-pixel off here; only the pictures depend on it.)
    private void Chain(ObjectRecord r)
    {
        var body = _e.PoolB.Slots[0];
        ushort anchor = AnchorY(r), x = r.X, y = r.Y;
        int angle = _e.Angle(r.X >> 8, r.Y >> 9, body.X >> 8, anchor >> 9);
        int picture = 0xCBE7 + 4 * _clawLinks[((angle + 8) & 0xF0) >> 4];
        var (vx, vy) = _e.Tables.VelocityE329(angle);
        for (int n = 0; n < 64; n++)
        {
            bool last = Apart(y, anchor) < 0x1000;
            x += vx;
            y += vy;
            _e.Sprites?.DrawFirstFlat(picture, x, y);
            if (last) break;
        }
    }

    // $05:B3B2: a magnet $2D (no hitbox or hit points) at X, Y 0 (side 0) or $E000, +10 = $30
    private void MakeWell(ushort x, int side)
    {
        int s = _e.PoolB.Allocate();
        if (s < 0) return;
        var r = _e.PoolB.Slots[s];
        r.Kind = Well;
        r.Mode = 0;
        r.Size = 0;
        r.Hit = 0;
        r.X = x;
        r.B = 0x30;
        r.Y = (ushort)((side & 1) != 0 ? 0xE000 : 0);
    }

    // $05:B3DC: rides the scenery, freed at X + $800 >= $A000; while +10 counts down, on even counts a burst $93 (+0A = 5, three random
    // offsets) at its X and at +10 x 128 - $800 lines below it (Y $8000 on: above it, reversed); on screen 1 in 4 steps a spark ($00:C65C)
    // at angle $E0 + random & $3F (Y $7000 on) or $60 + random & $3F; then it pulls the ship (PullShip)
    private After Step2D(int slot, ObjectRecord r)
    {
        _e.MoveWithScenery(r);
        if ((ushort)(r.X + 0x800) >= 0xA000) return After.Free;
        if (r.B != 0 && ((--r.B) & 1) == 0)
        {
            int s = _e.PoolB.Allocate();
            if (s >= 0)
            {
                var n = _e.PoolB.Slots[s];
                n.X = r.X;
                int drop = r.B << 7;
                n.Y = (ushort)((r.Y & 0x8000) != 0 ? 0x800 - drop + r.Y : drop - 0x800 + r.Y);
                n.Kind = Burst93;
                n.Mode = 0;
                n.Vx = 5;
                n.B = (ushort)(_e.Rng.Next() & 0x0F07 | 0xF0F8);
                n.C = (ushort)(_e.Rng.Next() & 0x0F07 | 0xF0F8);
                n.D = (ushort)(_e.Rng.Next() & 0x0F07 | 0xF0F8);
            }
        }
        if ((r.X & 0x8000) == 0 && (_e.Rng.Next() & 3) == 0)
        {
            int angle = r.Y >= 0x7000 ? (_e.Rng.Next() & 0x3F) + 0xE0 & 0xFF : (_e.Rng.Next() & 0x3F) + 0x60;
            _e.Effects?.Throw(r.X, r.Y, angle);
        }
        PullShip(r);
        return After.Keep;
    }

    // ---- $32: a gun on an arm (B3, B4) ----

    // $05:B580: dies ($02:BC56) once the machine is destroyed (state 3); hit: +14 = $10 (its hurt picture), sound 3; destroyed: its death.
    // Its reach +0C swings by +0E between $4800 and $5800 (reversing there and, on screen, firing $05:B6D4); it sits at the machine + ($400
    // + reach x the $02:BBAE X of its angle +0A, reach x its Y: $02:B886, the low word of the product). Drawn: while +12 (the muzzle
    // flash) counts down, the flash $CBE3 - (+12 & $C) 4 pixels left and 8 lines up and three arm pieces ($CBC3, $CBD3 from angle $40) along
    // the $02:BAA0/$BAA4 vector of +0A + $80 ($02:B1DB); then its body $CB7F ($CB7B while hurt) 4 pixels right ($02:B143) and two
    // pieces $CB83 + 2 x (+16 & 6) (+16 counting 0-5) and 12 further 7 pixels right, $11 lines up and $10 lines down
    private After StepMachineGun(int slot, ObjectRecord r)
    {
        var body = _e.PoolB.Slots[0];
        if (body.A == 3) return _e.Die(slot, r);
        if (r.Hit != 0)
        {
            if (EnemySystem.TakeDamage(r)) return _e.Die(slot, r);
            r.D = 0x10;
            _e.Sounds.Add(3);
        }
        r.Vy += r.A;
        if (r.Vy is 0x4800 or 0x5800)
        {
            r.A = (ushort)-r.A;
            if ((r.X & 0x8000) == 0) Fire32(r);
        }
        var (vx, vy) = _e.Tables.VelocityBBAE(r.Vx & 0xFF);
        int reach = r.Vy >> 8;
        r.X = (ushort)(body.X + 0x400 + reach * (short)vx);
        r.Y = (ushort)(body.Y + reach * (short)vy);
        int picture = 0xCB7F;
        if (r.C != 0)
        {
            r.C--;
            ushort x = (ushort)(r.X - 0x400), y = (ushort)(r.Y - 0x800);
            _e.Sprites?.DrawAtFlat(0xCBE3 - (r.C & 0x0C), x, y);
            int arm = r.Vx < 0x40 ? 0xCBC3 : 0xCBD3;
            var (ax, ay) = _e.Tables.VelocityE329(r.Vx + 0x80 & 0xFF);
            for (int n = 0; n < 3; n++)
            {
                _e.Sprites?.DrawAtFlat(arm, x, y);
                x += ax;
                y += ay;
            }
        }
        else if (r.D != 0)
        {
            r.D--;
            picture = 0xCB7B;
        }
        _e.Sprites?.DrawFlatAll(picture, (ushort)(r.X + 0x400), r.Y >> 8);
        r.E = (ushort)(r.E + 1 >= 6 ? 0 : r.E + 1);
        int piece = (r.E << 1 & 0x0C) + 0xCB83;
        _e.Sprites?.DrawFirstFlat(piece, (ushort)(r.X + 0x700), (ushort)(r.Y - 0x1100));
        _e.Sprites?.DrawFirstFlat(piece + 0x0C, (ushort)(r.X + 0x700), (ushort)(r.Y + 0x1000));
        return After.Keep;
    }

    // $05:B6D4: a beam $03 in pool A ($02:AE71; none free: nothing): sound $1E, the gun's flash +12 = $0C; mode 3, at the gun (also in
    // +12/+14), its angle $A0 + 16 x (random & 7, 5-7 less 4), velocity 2 x the $02:BBC7 vector, picture +10 = $CB9B + ((angle + 8) &
    // $F0) / 4; +04 and +0E are left as the slot had them
    private void Fire32(ObjectRecord r)
    {
        int s = _e.PoolA.Allocate();
        if (s < 0) return;
        _e.Sounds.Add(0x1E);
        r.C = 0x0C;
        var b = _e.PoolA.Slots[s];
        b.Kind = Trail;
        b.Mode = 3;
        b.X = b.C = r.X;
        b.Y = b.D = r.Y;
        int k = _e.Rng.Next() & 7;
        if (k >= 5) k -= 4;
        int angle = (k << 4) + 0xA0;
        var (vx, vy) = _e.Tables.VelocityE129(angle);
        b.Vx = (ushort)(vx << 1);
        b.Vy = (ushort)(vy << 1);
        b.B = (ushort)(0xCB9B + ((angle + 8 & 0xF0) >> 2));
    }

    // ---- type $C3 (a gun in the ceiling or floor, firing $31 bursts) (M5 step 12ak) ----

    public const int Gun = 0xC3;

    // $05:B739 (script) and $05:B779 (the machine group $24, side in $90): a pool-B record ($02:AEAD; none free: nothing) of type $C3,
    // hitbox $0C06, $20 hit points (scaled), X $8800, +10 = the side (the argument's low byte bit 0; 1 = floor), Y $0C00 (ceiling) or
    // $D300 (floor), +0E = 0; the rest of the slot is left as it was
    private void InitC3(ScriptRecord record) => MakeGun(record.Argument & 1);

    /// <summary>$05:B779: a $C3 on the ceiling (0) or floor (1).</summary>
    public void MakeGun(int side)
    {
        int s = _e.PoolB.Allocate();
        if (s < 0) return;
        var r = _e.PoolB.Slots[s];
        r.Kind = Gun;
        r.Mode = 0x0C06;
        r.Size = (byte)_e.ScaleHitPoints(0x20);
        r.Hit = 0;
        r.X = 0x8800;
        r.B = (ushort)side;
        r.Y = (ushort)(side == 0 ? 0x0C00 : 0xD300);
        r.A = 0;
    }

    // $05:B7E7: rides the scenery ($02:AEE9), freed at X + $800 >= $A000; it takes no damage (no $02:BC3F). Drawn ($02:B143) $CB37 +
    // the opening by the count +0E (0-$17: (+0E & $18) / 2, $18-$2F: 8, $30-$47: 8 - ((+0E - $30) & $18) / 2, then 0), + $0C on the
    // floor. The count 0 waits for the ship within 16 pixels ($1006); then it counts (& $7F): at $18 sound $2C and a shot, up to $2F a
    // shot on every fourth count. The shot ($02:AE71; none free: nothing): pool A $31, mode 1, 1 hit point, the gun's X and Y,
    // vx 0, vy $400 (ceiling) or -$400 (floor), Y + 2 x vy. (Counts 1-$17 also run a dead Y change, $05:B865, that it undoes.)
    private After StepC3(int slot, ObjectRecord r)
    {
        _e.MoveWithScenery(r);
        if ((ushort)(r.X + 0x800) >= 0xA000) return After.Free;
        int n = r.A, open = n >= 0x48 ? 0 : n >= 0x30 ? 8 - ((n - 0x30 & 0x18) >> 1) : n >= 0x18 ? 8 : (n & 0x18) >> 1;
        _e.Sprites?.DrawFlatAll(0xCB37 + open + (r.B != 0 ? 0x0C : 0), r.X, r.Y >> 8);
        if (r.A == 0)
        {
            if (Apart(r.X, _e.Ship.X) < 0x1000) r.A++;
            return After.Keep;
        }
        r.A = (ushort)(r.A + 1 & 0x7F);
        if (r.A < 0x18 || r.A >= 0x30) return After.Keep;
        if (r.A == 0x18) _e.Sounds.Add(0x2C);
        else if ((r.A & 3) != 0) return After.Keep;
        int s = _e.PoolA.Allocate();   // $02:AE71
        if (s < 0) return After.Keep;
        var shot = _e.PoolA.Slots[s];
        shot.Kind = CarrierShot;
        shot.Mode = 1;
        shot.Size = 1;
        shot.Hit = 0;
        shot.X = r.X;
        shot.Vx = 0;
        shot.Vy = (ushort)-((r.B << 11) - 0x400);
        shot.Y = (ushort)(r.Y + (shot.Vy << 1));
        return After.Keep;
    }

    // ---- type $B7 (a pincer: a body with two arms $B8) (M5 step 12ak) ----

    public const int Pincer = 0xB7, Arm = 0xB8;

    // $02:E647: only with 3 or more free pool-B records from the allocator's pointer on ($02:AECB). The body: the script's type,
    // hitbox $140A, $30 hit points (scaled), X $8800, Y = the argument's low byte x 256, +0A = +0C = +0E = 0, +10 (heading) = $C0,
    // +12 (the arms' spread) = $68. Then two arms (type $B8, hitbox $0C06, 1 hit point, at the body, +0E = 0; the rest of the slot
    // is left as it was), their addresses in the body's +14 and +16
    private void InitB7(ScriptRecord record)
    {
        int free = 0;
        for (int k = _e.PoolB.Pointer; k < _e.PoolB.Count; k++) if (_e.PoolB.Slots[k].IsFree) free++;
        if (free < 3) return;
        int s = _e.PoolB.Allocate();
        var r = _e.PoolB.Slots[s];
        r.Kind = (ushort)record.Type;
        r.Mode = 0x140A;
        r.Size = (byte)_e.ScaleHitPoints(0x30);
        r.Hit = 0;
        r.X = 0x8800;
        r.Y = (ushort)((record.Argument & 0xFF) << 8);
        r.Vx = 0;
        r.Vy = 0;
        r.A = 0;
        r.B = 0xC0;
        r.C = 0x68;
        for (int n = 0; n < 2; n++)
        {
            int a = _e.PoolB.Allocate();
            var arm = _e.PoolB.Slots[a];
            if (n == 0) r.D = (ushort)_e.PoolB.AddressOf(a); else r.E = (ushort)_e.PoolB.AddressOf(a);
            arm.Kind = Arm;
            arm.Mode = 0x0C06;
            arm.Size = 1;
            arm.Hit = 0;
            arm.X = r.X;
            arm.Y = r.Y;
            arm.A = 0;
        }
    }

    private ObjectRecord SlotAt(ushort address) => _e.PoolB.Slots[(address - _e.PoolB.AddressOf(0)) / 24];

    // $02:E71D: moves ($02:AF18, carry 0), freed at X + $800 >= $A000 (its arms stay, idle). Damaged: sound 3; destroyed ($02:E6D7):
    // both arms lose their hitbox and fly off (+0E = 1, +12 = 2 or -2: their spin, +10 + $80, vy = -(draw & $FF), vx = (draw & $FF) -
    // $80), then its death ($02:BC56). State 0: every other step the spread +12 closes by 1 down to $68; the heading +10 turns by 2
    // towards the ship ($02:BAF4, $02:BBA0) and gives the velocity ($02:BBEF); with the spread at $68 and the ship within 16 pixels
    // and 32 lines it stops and goes to state 1. State 1: the spread falls by 4 to 0 (the arms close), then state 2 with +12 = $2000
    // and sound $1F. State 2: $20 steps, then the spread is $80, the heading turned round and state 0. Drawn $CAB7 + ((+10 + 8) &
    // $F0) / 4 ($02:B143); then each arm is placed half the $02:BC02 vector of the heading +/- $40 from the body, its angle +10 = the
    // heading +/- the spread, and four segments $CAF7 + ((angle + 8) & $F0) / 4 drawn along it ($02:E8AD), each moving the arm on
    private After StepB7(int slot, ObjectRecord r)
    {
        _e.MoveWithVelocity(r, 0);
        if ((ushort)(r.X + 0x800) >= 0xA000) return After.Free;
        if (r.Hit != 0)
        {
            if (EnemySystem.TakeDamage(r))
            {
                LetGo(SlotAt(r.D), 2);
                LetGo(SlotAt(r.E), 0xFFFE);
                return _e.Die(slot, r);
            }
            _e.Sounds.Add(3);
        }
        if (r.A == 0)
        {
            if ((_e.Clock & 1) == 0 && r.C >= 0x69) r.C--;
            int target = _e.AngleToShipSide(r) & 0xFF;
            int heading = r.B & 0xFF;
            if (heading != target) heading = ((heading - target) & 0x80) != 0 ? heading + 2 & 0xFF : heading - 2 & 0xFF;
            r.B = (ushort)heading;
            (r.Vx, r.Vy) = _e.VelocityBullet(heading);
            if (r.C == 0x68 && Apart(r.X, _e.Ship.X) < 0x1000 && Apart(r.Y, _e.Ship.Y) < 0x2000)
            {
                r.A = 1;
                r.Vx = 0;
                r.Vy = 0;
            }
        }
        else if (r.A == 1)
        {
            r.C = (ushort)(r.C - 4);
            if (r.C == 0)
            {
                r.A = 2;
                r.C = 0x2000;
                _e.Sounds.Add(0x1F);
            }
        }
        else
        {
            r.C = (ushort)(r.C - 0x100);
            if ((r.C & 0xFF00) == 0)
            {
                r.C = 0x80;
                r.B = (ushort)(r.B + 0x80);
                r.A = 0;
            }
        }
        _e.Sprites?.DrawFlatAll(0xCAB7 + ((r.B + 8 & 0xF0) >> 2), r.X, r.Y >> 8);
        PlaceArm(r, r.D, r.B + 0x40, r.B + r.C);
        PlaceArm(r, r.E, r.B - 0x40, r.B - r.C);
        return After.Keep;
    }

    private void PlaceArm(ObjectRecord body, ushort address, int side, int angle)
    {
        var arm = SlotAt(address);
        using var owner = _e.Sprites?.Borrow(SpritePool.Enemies, (address - _e.PoolB.AddressOf(0)) / 24, arm.Kind);
        var (sx, sy) = _e.Tables.VelocityE329(side & 0xFF);
        arm.X = (ushort)(((short)sx >> 1) + body.X);
        arm.Y = (ushort)(((short)sy >> 1) + body.Y);
        arm.B = (ushort)angle;
        int picture = 0xCAF7 + ((arm.B + 8 & 0xF0) >> 2);
        var (vx, vy) = _e.Tables.VelocityE329(arm.B & 0xFF);
        for (int n = 0; n < 4; n++) Segment(arm, picture, vx, vy);
    }

    // $02:E8AD: the arm moves on by the vector and a segment is drawn there ($02:B19B)
    private void Segment(ObjectRecord arm, int picture, ushort vx, ushort vy)
    {
        arm.X += vx;
        arm.Y += vy;
        _e.Sprites?.DrawFirstFlat(picture, arm.X, arm.Y);
    }

    // $02:E6F3: an arm let go when the body dies
    private void LetGo(ObjectRecord arm, ushort spin)
    {
        arm.Mode = 0;
        arm.C = spin;
        arm.A = 1;
        arm.B = (ushort)(arm.B + 0x80);
        arm.Vy = (ushort)-(_e.Rng.Next() & 0xFF);
        arm.Vx = (ushort)((_e.Rng.Next() & 0xFF) - 0x80);
    }

    // $02:E8C2: idle (+0E = 0) while the body holds it. Let go: moves ($02:AF18, carry 0), freed at Y $F000 or X $9000, falls (vy +
    // $10), turns by +12 and draws up to four segments $CAF7 + ((+10 + $88) & $F0) / 4 along its angle (stopping past Y $F000 or X
    // $9000), its own position kept
    private After StepB8(int slot, ObjectRecord r)
    {
        if (r.A == 0) return After.Keep;
        _e.MoveWithVelocity(r, 0);
        if (r.Y >= 0xF000 || r.X >= 0x9000) return After.Free;
        r.Vy += 0x10;
        ushort x = r.X, y = r.Y;
        r.B = (ushort)(r.B + r.C);
        int picture = 0xCAF7 + ((r.B + 0x88 & 0xF0) >> 2);
        var (vx, vy) = _e.Tables.VelocityE329(r.B & 0xFF);
        Segment(r, picture, vx, vy);
        for (int n = 0; n < 3 && r.Y < 0xF000 && r.X < 0x9000; n++) Segment(r, picture, vx, vy);
        r.X = x;
        r.Y = y;
        return After.Keep;
    }
}
