using Axelay.Core.Objects;
using Axelay.Core.Stage;

namespace Axelay.Core.Enemies;

/// <summary>
/// Stage 5's boss, type $5B (init $05:B979, step $05:BA4F; docs/stage5-findings.md sections 13 and 14). A body that rises out of the lava on
/// BG1's layer (the picture is the renderer's: step 12ac), shoots fans and streams of pool-A $35 bullets, and carries two arms ($15E8 and
/// $1600, pool-B slots 2 and 3, kind 1: boxes that follow the body and attack with pods $43). Pool-B slots: 0 the body, 1 a blocking box
/// ($15D0) that grows with the rise, 2 and 3 the arms. Boss states (+0E): 0 the scroll slows to a stop, 1 the rise, 2 the fight, 3 the death
/// throes (sparks $3E, the stage end starts), 4 the body sinks. Arm states (+0E of the arm): 0 waiting under the lava, 1 following the body,
/// 2 a sweep, 3 a swing that throws pods, 4 a claw, 5 the boss is dead (twin of state 3's blast: $78 pieces). Boss fields: +10 the wave's
/// phase, +12 the rise (0 to $1000), +14 and +16 the death throes' step and wait. Work RAM $0606-$0618 are the fields below.
/// Only what the records, the random numbers, the scroll and $0602 depend on is ported; the pictures, the HDMA tables ($7E:F004-$F2FF, $F404)
/// and the video-memory writes belong to the renderer (the death throes' table is kept in <see cref="DeathTable"/>).
/// </summary>
public sealed class Stage5Boss
{
    public const int Type = 0x5B, Shot = 0x35, Pod = 0x43, Piece = 0x78, Spark = 0x3E;
    private const int Body = 0, Blocker = 1, LeftArm = 2, RightArm = 3;   // $15B8, $15D0, $15E8, $1600

    private readonly EnemySystem _e;
    private readonly IReadOnlyList<int> _perspective;

    private ushort _angle = 0x80, _turn, _bodyX = 0x4000, _bodyY = 0xE000, _reach = 0x1C00, _clock614, _flash;   // $0606, $060C, $060E, $0610, $0612, $0614, $0618
    private ushort _sub, _count;                                                                                // $0608, $060A
    private ushort _pose;   // $0616: how many more of the body's picture calls (every 8 steps) show the second pose (set to 6, 8 and 4 by the wind-up, the claw and the sweep)

    /// <summary>The words $7E:FA10... the death throes decrement at random (HDMA: the picture's job; index = (address - $FA10) / 2).</summary>
    public ushort[] DeathTable { get; } = new ushort[0xA1];

    /// <summary>BG1's vertical scroll register per line while the death throes run (the flat register is the position minus 1: $000F at the start) (the HDMA list $7E:FA00 reads the words $FA10... one per line: the table above, $000F below its end); null before them.</summary>
    public IReadOnlyList<ushort>? Bg1VLines => !_throes ? null : [.. Enumerable.Range(0, 224).Select(line => line < DeathTable.Length ? DeathTable[line] : (ushort)0x0F)];

    private bool _throes;

    /// <summary>The body's state is 4 ($15C6 = 4): the NMI of request 7 ($00:960D) sets $0604 = 0, so BG1 is off for the whole frame.</summary>
    public bool Sunk => BodyRecord.A == 4;

    /// <summary>$7E:F004...: the amount BG1's rows are pushed apart (+10 >> 7, $94 of $05:BBB3); for the renderer.</summary>
    public int WaveOffset { get; private set; }

    /// <summary>The shape $05:BB19 gives BG2's vertical scroll table ($7E:F004...) each step from state 1 on: the lines above the strip show BG2 at its position minus the wave offset, the strip ('Length' lines from table entry 'Start') keeps one register value, the lines below show it plus the offset (null in state 0).</summary>
    public (int Shift, int Start, int Length)? Bg2Strip { get; private set; }

    public Stage5Boss(EnemySystem enemies)
    {
        _e = enemies;
        _perspective = _e.Data.Table("perspective41");
        _e.RegisterInit(Type, Init);
        _e.RegisterEnemy(Type, Step);
        _e.RegisterBullet(Shot, StepShot);
        _e.RegisterBullet(Pod, StepPod);
        _e.RegisterEnemy(Piece, StepPiece);
    }

    private ObjectRecord BodyRecord => _e.PoolB.Slots[Body];

    private int E129(int a) => _e.Tables.SineE129[a & 0xFF];
    private int E329(int a) => _e.Tables.SineE329[a & 0xFF];

    // $1B:F8D2: Y through the word table by its high byte, halved, bytes swapped
    private ushort Flat(int y)
    {
        int w = _perspective[y >> 8 & 0xFF] >> 1;
        return (ushort)((w & 0xFF) << 8 | w >> 8 & 0xFF);
    }

    // CMP target / BEQ / BPL: moves a word towards a target by a step (the sign of the difference decides; equal stays)
    private static ushort Approach(ushort value, int target, int step)
    {
        if (value == (ushort)target) return value;
        return (short)(value - target) >= 0 ? (ushort)(value - step) : (ushort)(value + step);
    }

    private static int Sign(bool left, int v) => left ? -v : v;   // EOR #$FFFF / INC for the left arm

    // $05:B979
    private void Init(ScriptRecord record)
    {
        foreach (var s in _e.PoolB.Slots) { s.Kind = 0; s.Mode = 0; }   // $02:BC29
        var r = BodyRecord;
        r.Kind = (ushort)record.Type;
        r.Mode = 0;
        r.Size = 0xFF;
        r.Hit = 0;
        r.X = 0x4800;
        r.Y = 0x8E00;
        r.Vx = r.Vy = r.A = 0;
        _e.SectionMode = Type;
        _e.Bg1Flat = true;   // $420C = $7A (no HDMA channel for BG1's scroll): BG1 is one flat layer from here on
        _e.HScroll!.Quarter = 0;   // $0602
        _angle = 0x80;
        _sub = _count = _turn = 0;
        _bodyX = 0x4000;
        _bodyY = 0xE000;
        _reach = 0x1C00;
        _clock614 = _flash = _pose = 0;
        Array.Clear(DeathTable);
        WaveOffset = 0;
        Bg2Strip = null;
        _throes = false;
        var blocker = _e.PoolB.Slots[Blocker];
        blocker.Kind = 1;
        blocker.Mode = 0;
        blocker.Size = 1;
        blocker.Hit = 0;
        blocker.X = 0x4100;
        blocker.Y = 0x9000;
        var left = _e.PoolB.Slots[LeftArm];
        left.Kind = 1; left.Mode = 0; left.Size = 1; left.Hit = 0; left.A = 0;
        left.Vx = 0xF900; left.Vy = 0x0700; left.D = 0x0700; left.E = 0x0700;
        var right = _e.PoolB.Slots[RightArm];
        right.Kind = 1; right.Mode = 0; right.Size = 1; right.Hit = 0; right.A = 0;
        right.Vx = 0x0700; right.Vy = 0x0700; right.D = 0xF900; right.E = 0x0700;
    }

    // $05:BA4F
    private After Step(int slot, ObjectRecord r)
    {
        if (r.A != 0) Arms();
        if (_flash != 0) _flash--;
        else if (r.Hit != 0)
        {
            if (EnemySystem.TakeDamage(r))
            {
                // $05:BF2E: the body is dead: the arms go to state 5
                r.A++;
                r.Mode = 0;
                r.Size = 0;
                r.Hit = 0;
                r.D = 0;
                foreach (int k in new[] { LeftArm, RightArm }) { _e.PoolB.Slots[k].A = 5; _e.PoolB.Slots[k].B = 0; }
            }
            else
            {
                _e.Sounds.Add(9);
                _flash = 10;
            }
        }
        Pictures(r);
        switch (r.A)
        {
            case 0: Waiting(r); break;
            case 1: Rising(r); break;
            case 2: Fighting(r); break;
            case 3: Dying(r); break;
            default: Sinking(r); break;
        }
        return After.Keep;
    }

    // $05:BA7D: the body's picture, BG1 tile blocks (docs/stage5-findings.md section 16): in states 1 and 2 the angle's pose every 8th step
    // ($05:C0AC, clock & 7 = 1), otherwise the hit-point pose ($05:C218, clock & 7 = 5; the table $01:F7FD by hit points / 16 and clock bit 3)
    private void Pictures(ObjectRecord r)
    {
        int clock = _e.Clock & 7;
        if (r.A is 1 or 2 && clock == 1)
        {
            int extra = 0;
            if (_pose != 0) { _pose--; extra = 7; }
            Write(_e.Data.Table($"boss5PoseA{((_angle - 0x48 & 0xFF) >> 4 & 7) + extra}"));
        }
        else if (clock == 5)
        {
            int row = _e.Data.Table("boss5PoseIndex")[((r.Size & 0xF0) >> 3) + (_e.Clock >> 3 & 1)] & 0xFF;
            Write(_e.Data.Table($"boss5PoseB{row}"));
        }
    }

    private void Write(IReadOnlyList<int> pairs)
    {
        for (int i = 0; i < pairs.Count; i += 2) _e.PictureWrites.Add((pairs[i], (ushort)pairs[i + 1]));
    }


    // state 0, $05:BAD9: both layers slow by 2 a step until they stand
    private void Waiting(ObjectRecord r)
    {
        var scroll = _e.Scroll!;
        ushort speed = (ushort)(scroll.Bg1.Speed - 2);
        scroll.Bg1.Speed = scroll.Bg2.Speed = speed;
        if ((short)speed >= 0) return;
        scroll.Bg1.Speed = scroll.Bg2.Speed = 0;
        r.A++;
        r.B = 0;
        r.C = 0;
    }

    // state 1, $05:BAFC: the rise
    private void Rising(ObjectRecord r)
    {
        r.C += 8;
        int pushed = r.C;
        if (r.C == 0x1000)
        {
            r.A++;
            r.Mode = 0x0C06;
            _e.PoolB.Slots[LeftArm].A = 1;
            _e.PoolB.Slots[RightArm].A = 1;
            pushed = 1;
        }
        Layer(r, pushed);
    }

    // state 4, $05:C09A
    private void Sinking(ObjectRecord r)
    {
        if (r.C != 0) r.C -= 8;
        Layer(r, r.C);
    }

    // $05:BB19: BG1's position and the body's height from the rise, the blocking box, then the wave
    private void Layer(ObjectRecord r, int pushed)
    {
        _e.Scroll!.Bg1.SetPosition((ushort)((r.C >> 4) - 0xF0 & 0x1FF));
        _bodyY = (ushort)(0x3800 + (Math.Min(0xA8, 0x100 - (r.C >> 4)) << 8));
        int y = r.C - 0x880;
        if (y >= 0)
        {
            var box = _e.PoolB.Slots[Blocker];
            box.Y = (ushort)(0x90 - y / 0x30 << 8);
            int q = y / 0x28 & 0xFF;
            int v = y >> 4;
            if (q == 0 || v == 0) box.Mode = 0;
            else box.Mode = (ushort)(q << 8 | Math.Min(v, 0x28));
        }
        Wave(r, pushed);
    }

    // $05:BBA9: the wave's phase, the split line ($0602)
    private void Wave(ObjectRecord r, int pushed)
    {
        r.B = (ushort)(r.B + (pushed >> 5));
        WaveOffset = r.B >> 7;
        int rise = r.C >> 8 & 0xFF;
        Bg2Strip = (WaveOffset, 0x60 - rise, 2 * rise + 1);
        _e.HScroll!.Quarter = (ushort)(0x81 + (r.C >> 8 & 0xFF));
    }

    // $BC15-$BC24's 9-bit scroll value: bits 7-15 of v, bit 15 at bit 8
    private static ushort Scaled(int v)
    {
        int x = v & 0xFF80;
        int y = (x << 1 & 0xFFFF) + (x >> 15 & 1);
        return (ushort)((y & 0xFF) << 8 | y >> 8);
    }

    // state 2, $05:BC78: the fight
    private void Fighting(ObjectRecord r)
    {
        if (_sub == 0)
        {
            _clock614++;
            int v = E329(_clock614 >> 1);
            _e.HScroll!.SetPixels(Scaled(v));
            _bodyX = (ushort)(0x4000 - v);
            _e.PoolB.Slots[Blocker].X = (ushort)(_bodyX + 0x100);
            r.X = (ushort)(_bodyX + 0x800);
            int w = E129(_clock614 & 0xFF);
            int position = Scaled(w) + 0x0F;
            _bodyY = (ushort)(0x3800 - w);
            if (_flash != 0)
            {
                int t = (_flash & 3) - 1;
                if (t != 2) { position += t; _bodyY = (ushort)(_bodyY + t); }
            }
            _e.Scroll!.Bg1.SetPosition((ushort)position);
        }
        int clock = _e.Clock & 0xFF;
        if (clock == 0 && _sub == 0) FireFan(r);
        else if (clock == 0xE0) _pose = 6;   // $05:BD06: the wind-up before the fan
        SubPhase();
        Wave(r, r.C);
    }

    // $05:BD19: three bullets aimed at the ship, 24 apart
    private void FireFan(ObjectRecord r)
    {
        int w = _perspective[_bodyY >> 8] >> 1;
        int angle = _e.Angle(_bodyX >> 8, w & 0xFF, _e.Ship.X >> 8, (_e.Ship.Y >> 8) - 8 & 0xFF);
        ushort flat = Flat(_bodyY);
        for (int k = 0; k < 3; k++)
        {
            int s = _e.PoolA.Allocate();
            if (s < 0) break;
            var q = _e.PoolA.Slots[s];
            q.Kind = Shot;
            q.Mode = 1;
            q.X = _bodyX;
            q.Y = flat;
            var (vx, vy) = _e.VelocityBullet(angle + (k == 0 ? 0 : k == 1 ? -0x18 : 0x18));
            q.Vx = vx;
            q.Vy = vy;
            q.A = 1;
        }
        _e.Sounds.Add(0x37);
    }

    // $05:BF03: the angle from the body to the ship (Y halved, the ship's Y through the perspective table)
    private int AimFromBody() =>
        _e.Angle(_bodyX >> 8, (_bodyY >> 8) >> 1, _e.Ship.X >> 8, (_e.Tables.Perspective[_e.Ship.Y >> 8 & 0xFF] & 0xFF) >> 1);

    // $05:BDE2 (table $05:BDF2): 0 turns slowly towards the ship, 1 waits, 2 shoots a stream, 3 shoots while it turns
    private void SubPhase()
    {
        switch (_sub)
        {
            case 0:
                if ((_e.Clock & 1) != 0) break;
                int aim = AimFromBody();
                if (aim == _angle) break;
                if (aim < _angle)
                {
                    if (_angle - 1 >= 0x48) _angle--;
                }
                else if (_angle + 1 < 0xB8) _angle++;
                break;
            case 1:
                _count--;
                if (_count == 0)
                {
                    _sub++;
                    _count = 0x40;
                    _pose = 8;   // $05:BE42
                    break;
                }
                if (_count >= 0x10) _e.Rng.Next();   // $05:BE52: a draw whose result is not used
                break;
            case 2:
                _count--;
                if (_count == 0)
                {
                    _sub++;
                    _count = 0x0C;
                    _turn = AimFromBody() >= _angle ? (ushort)2 : (ushort)0xFFFE;
                }
                Stream();
                break;
            default:
                _count--;
                if (_count == 0) _sub = 0;
                int turned = _turn + _angle & 0xFFFF;
                if (turned is >= 0x50 and < 0xB0) _angle = (ushort)turned;
                Stream();
                break;
        }
    }

    // $05:BE9C: one bullet a step at the angle (+1 on odd steps), velocity from the $01:E329 table
    private void Stream()
    {
        int s = _e.PoolA.Allocate();
        if (s < 0) return;
        var q = _e.PoolA.Slots[s];
        q.Kind = Shot;
        q.Mode = 1;
        q.X = _bodyX;
        q.Y = _bodyY;
        var (vx, vy) = _e.Tables.VelocityE329((_e.Clock & 1) + _angle);
        q.Vx = vx;
        q.Vy = vy;
        q.A = 0;
        if ((_e.Clock & 7) == 0) _e.Sounds.Add(0x38);
    }

    // state 3, $05:BF46: the death throes
    private void Dying(ObjectRecord r)
    {
        if (r.D is 2 or 3 && (_e.Rng.Next() & 1) == 0)
        {
            int s = _e.PoolA.Allocate();
            if (s >= 0)
            {
                var q = _e.PoolA.Slots[s];
                q.Kind = Spark;
                q.Mode = 0;
                q.X = (ushort)((_e.Rng.Next() & 0x3FFF) + 0x2000);
                q.Y = 0x9000;
                q.Vx = (ushort)((_e.Rng.Next() & 0xFF) - 0x80);
                q.Vy = (ushort)-((_e.Rng.Next() & 0x1FF) + 0x100);
                q.A = 0x20;
                q.B = 1;
            }
        }
        switch (r.D)
        {
            case 0:
                Array.Fill(DeathTable, (ushort)0x0F);   // $7E:FA10: the list's words, all $000F
                _throes = true;
                r.D++;
                r.E = 0x80;
                break;
            case 1:
                if (--r.E == 0) { r.D++; r.E = 0xA0; }
                break;
            case 2:
                if (r.E == 0x50) _e.Ship.StartStageEnd();   // $00:B9C1
                if (--r.E != 0) { Crumble(r.E); break; }
                r.D++;
                r.E = 0xC0;
                Crumble(0);
                break;
            case 3:
                if (--r.E != 0) { Crumble(0); break; }
                r.D++;
                r.E = 4;
                break;
            default:
                if (--r.E == 0) r.A++;
                break;
        }
        SubPhase();
        Wave(r, r.C);
    }

    // $05:C047: one random number for each word of the list from the wait's value on; an even one counts the word down
    private void Crumble(int from)
    {
        for (int word = from; word != 0xA1; word++)
            if ((_e.Rng.Next() & 1) == 0) DeathTable[word]--;
    }

    // ---- the arms: $05:C3FE ----
    private void Arms()
    {
        for (int k = LeftArm; k <= RightArm; k++)
        {
            var a = _e.PoolB.Slots[k];
            using var owner = _e.Sprites?.Borrow(SpritePool.Enemies, k, a.Kind);
            bool left = k == LeftArm;
            switch (a.A)
            {
                case 0: ArmWaiting(a); break;
                case 1: ArmFollowing(a, left); break;
                case 2: ArmSweep(a, left); break;
                case 3: ArmSwing(a, left); break;
                case 4: ArmClaw(a, left); break;
                default: if (!ArmDead(a, left)) return; break;
            }
        }
        Place();
    }

    // arm state 0, $05:C42F: its speed follows the body's depth; while the body is deep, sparks fly
    private void ArmWaiting(ObjectRecord a)
    {
        ushort v = (ushort)((short)(0x9000 - _bodyY) >> 2);
        a.Vy = v;
        a.E = v;
        if (_bodyY < 0xC000) return;
        int s = _e.PoolA.Allocate();
        if (s < 0) return;
        var q = _e.PoolA.Slots[s];
        q.Kind = Spark;
        q.Mode = 0;
        q.X = (ushort)((_e.Rng.Next() & 0x1FFF) - 0x1000 + a.X);
        q.Y = (ushort)(a.Y - 0x1000);
        q.Vx = (ushort)((_e.Rng.Next() & 0xFF) - 0x80);
        q.Vy = (ushort)-((_e.Rng.Next() & 0x1FF) + 0x100);
        q.A = 0x30;
        q.B = 1;
    }

    // arm state 1, $05:C49D: sways on the sine tables; near its rest pose it may attack
    private void ArmFollowing(ObjectRecord a, bool left)
    {
        a.B++;
        int a1 = a.B;
        int vx = E129(a1) * 2 * 2 + 0x0400;   // $02:BBDA: $90 = 2 x E129[a]; then doubled and + $0400
        int vy = E129((a1 ^ 0x80) + 0x40) * 4 + 0x1400;
        a.Vx = Approach(a.Vx, (ushort)Sign(left, vx), 0x20);
        a.Vy = Approach(a.Vy, (ushort)vy, 0x40);
        int phase = _e.Clock + 0x80;
        int x2 = E129(phase) * 2 + 0xF680;
        int y2 = E129((phase ^ 0x80) + 0x40) * 2 + 0x1000;
        a.D = Approach(a.D, (ushort)Sign(left, x2), 0x20);
        a.E = Approach(a.E, (ushort)y2, 0x40);

        static int Near(int v) { v = (short)v; return Math.Abs(v) & 0xFFFF; }
        if (Near(Sign(left, 0x0400) - a.Vx) >= 0x400) return;
        if (Near(a.Vy - 0x1400) >= 0x400) return;
        if (Near(Sign(left, 0xF680) - a.D) >= 0x400) return;
        if (Near(a.E - 0x1000) >= 0x400) return;
        int draw = _e.Rng.Next() & 0xFF;
        if (draw == 0x10) { a.A = 2; a.B = 0; return; }
        if (draw == 0x20) { a.A = 3; a.B = 0; return; }
        if (_e.Difficulty == 0) return;
        if ((_e.Rng.Next() & 0x1FF) != 0) return;
        if (_sub != 0) return;
        if (_e.PoolB.Slots[LeftArm].A != 1 || _e.PoolB.Slots[RightArm].A != 1) return;
        foreach (int k in new[] { LeftArm, RightArm }) { _e.PoolB.Slots[k].A = 4; _e.PoolB.Slots[k].B = 0; }
    }

    // arm state 2, $05:C5F8: a sweep outward for 80 steps
    private void ArmSweep(ObjectRecord a, bool left)
    {
        a.B++;
        if (a.B == 0x50) { a.A = 1; return; }
        if (a.B == 0x30) { _e.Sounds.Add(0x3A); _pose = 4; }   // $05:C629
        if (a.B < 0x20)
        {
            a.Vx = (ushort)(a.Vx + Sign(left, 0x20));
            a.Vy = (ushort)(a.Vy - 0x40);
            return;
        }
        a.Vx = (ushort)(a.Vx + Sign(left, -0x20));
        a.Vy = (ushort)(a.Vy + 0x80);
        a.D = (ushort)(a.D + Sign(left, 0x20));
        a.E = (ushort)(a.E + 0x20);
    }

    // arm state 3, $05:C675: a swing that throws pods
    private void ArmSwing(ObjectRecord a, bool left)
    {
        a.B++;
        if (a.B == 0x5C) { a.A = 1; return; }
        if (a.B >= 0x54)
        {
            if (a.B == 0x54) _e.Sounds.Add(0x45);
            MakePod(a);
            a.Vy = (ushort)(a.Vy + 0x100);
            a.E = (ushort)(a.E + 0x120);
            return;
        }
        if (a.B >= 0x3C)
        {
            a.Vy = (ushort)(a.Vy + 0x100);
            a.E = (ushort)(a.E + 0x120);
            return;
        }
        if (a.B >= 0x34)
        {
            a.Vy = (ushort)(a.Vy + 0x100);
            a.E = (ushort)(a.E - 0x100);
            return;
        }
        a.Vy = (ushort)(a.Vy - 0x80);
        a.E = (ushort)(a.E + (a.B >= 8 ? -0x80 : 0x80));
    }

    private void MakePod(ObjectRecord arm)
    {
        int s = _e.PoolA.Allocate();
        if (s < 0) return;
        var q = _e.PoolA.Slots[s];
        q.Kind = Pod;
        q.Mode = 1;
        q.X = arm.X;
        q.Y = arm.Y;
        q.Vx = (ushort)((_e.Rng.Next() & 0xFF) - 0x80);
        q.Vy = (ushort)((_e.Rng.Next() & 0xFF) + 0xFE00);
    }

    // arm state 4, $05:C733: a claw: closes, and at step $C0 starts the body's stream
    private void ArmClaw(ObjectRecord a, bool left)
    {
        a.B++;
        if (a.B >= 0x100)
        {
            a.A = 1;
            a.B = _e.Rng.Next();
            return;
        }
        if (a.B >= 0xC0)
        {
            if (a.B == 0xC0) { _sub++; _count = 0x40; }
            a.Vy = (ushort)(a.Vy - 0x10);
            a.E = (ushort)(a.E + 0x10);
            a.Vx = (ushort)(a.Vx + Sign(left, 0x10));
            a.D = (ushort)(a.D + Sign(left, 0x10));
            return;
        }
        if (a.B >= 0x80)
        {
            a.Vy = (ushort)(a.Vy - 0x10);
            a.Vx = (ushort)(a.Vx + Sign(left, 0x10));
            return;
        }
        a.Vx = Approach(a.Vx, (ushort)Sign(left, 0xFC00), 0x40);
        a.Vy = Approach(a.Vy, 0x1800, 0x80);
        a.D = Approach(a.D, (ushort)Sign(left, 0xF400), 0x40);
        a.E = Approach(a.E, 0xDC00, 0x100);
    }

    // arm state 5, $05:C836: the boss is dead: the arms spread, then fly apart throwing pieces; false = leave $05:C3FE altogether
    private bool ArmDead(ObjectRecord a, bool left)
    {
        if (a.B == 0xA0) return false;
        a.B++;
        if (a.B < 0x80)
        {
            a.Vx = Approach(a.Vx, left ? 0xFE00 : 0x0600, 0x80);
            a.Vy = Approach(a.Vy, 0x1200, 0x100);
            a.D = Approach(a.D, (ushort)(left ? 0x0980 : 0xF680), 0x80);
            a.E = Approach(a.E, 0x1000, 0x100);
            return true;
        }
        if (a.B == 0x80)
        {
            _e.Sounds.Add(0x60);
            _e.AddScore(0x6000);
            _e.Ship.HoldBlink();
        }
        _reach = (ushort)(_reach + 0x40);
        a.Vx = (ushort)(a.Vx + Sign(left, 0x80));
        a.D = (ushort)(a.D + Sign(left, 0x100));
        a.Vy = (ushort)(a.Vy - 0x100);
        a.E = (ushort)(a.E - 0x80);
        if ((_e.Rng.Next() & 1) == 0)
        {
            int s = _e.PoolB.Allocate();
            if (s >= 0)
            {
                var p = _e.PoolB.Slots[s];
                p.Kind = Piece;
                p.Mode = 0;
                p.Size = 0;
                p.Hit = 0;
                p.X = (ushort)((_e.Rng.Next() & 0x1FFF) + 0x3000);
                p.Y = 0x9000;
                p.Vx = (ushort)((short)(p.X - 0x4000) >> 4);
                p.Vy = (ushort)((_e.Rng.Next() & 0x3FF) + 0xFA00);
                p.A = 1;
            }
        }
        return true;
    }

    // $05:C977: the arms' places from the body and their offsets; the box and the projected height; then the arm's pictures
    private void Place()
    {
        foreach (int k in new[] { LeftArm, RightArm })
        {
            var a = _e.PoolB.Slots[k];
            bool left = k == LeftArm;
            int x = (a.Vx + a.D) * 2 + a.Vx + _bodyX + (left ? -_reach : _reach);
            int y = (a.Vy + a.E) * 2 + a.Vy + _bodyY - 0x800;
            a.X = (ushort)x;
            DrawArm(a, left, (ushort)y);
            a.Y = Flat(y & 0xFFFF);
            a.Mode = 0x0C0A;
        }
    }

    // $05:C9A3-$CA04: the hand ($02:B143: by the height, before the projection) and four grids of 3 x 3 sprites along the arm: from the hand
    // (24 pixels up and left of its place) back by the elbow's offsets twice ($14/$16), then by the shoulder's twice ($0A/$0C)
    private void DrawArm(ObjectRecord a, bool left, ushort y)
    {
        if (_e.Sprites is not { } sprites) return;
        int hand = y >= 0x4000 ? (left ? 0xF64A : 0xF646) : (left ? 0xF642 : 0xF63E);
        sprites.DrawFlatAll(hand, a.X, y >> 8);
        ushort x90 = (ushort)(a.X - 0x0C00), y92 = (ushort)(y - 0x1800);
        bool fight = BodyRecord.A == 2;
        Grid(sprites, ref x90, ref y92, a.D, a.E, fight);
        Grid(sprites, ref x90, ref y92, a.D, a.E, fight);
        Grid(sprites, ref x90, ref y92, a.Vx, a.Vy, fight);
        Grid(sprites, ref x90, ref y92, a.Vx, a.Vy, fight);
    }

    // The cells of a grid a displacement leaves visible: the rows its Y part reaches and the columns its X part reaches, as bit masks of the
    // cells in the order the routine draws them (bits 0-2 the top row left to right, 3-5 the middle row right to left, 6-8 the bottom row)
    private static int Reach(ushort d, ushort near, ushort far, ushort nearBack, ushort farBack, int first, int second, int third)
    {
        if (d == 0) return 0;
        int mask;
        if ((short)d > 0)
        {
            mask = first;
            if (d < near) return mask;
            mask |= second;
            if (d < far) return mask;
            return mask | third;
        }
        mask = third;
        if (d >= nearBack) return mask;
        mask |= second;
        if (d >= farBack) return mask;
        return mask | first;
    }

    // $05:CAA9 (the fight: body state 2) and $05:CBF5 (the others: rows from line 132 down are left out): one pass of the 3 x 3 grid
    // of 16 x 16 sprites (tiles $3700 + 2 a column, + $20 a row) at the position moved back by (dx, dy); x in 1/128 pixels, y in 1/256
    private static void Grid(SpriteList sprites, ref ushort x90, ref ushort y92, ushort dx, ushort dy, bool fight)
    {
        ushort tile = 0x3700, x = (ushort)(x90 - dx), y = (ushort)(y92 - dy);
        try { Cells(); } finally { (x90, y92) = (x, y); }
        void Cells()
        {
        int mask = fight
            ? Reach(dy, 0x0E80, 0x1D00, 0xF180, 0xE300, 0x07, 0x38, 0x1C0) | Reach(dx, 0x0740, 0x0E80, 0xF8C0, 0xF180, 0x61, 0x92, 0x10C)
            : Reach(dy, 0x0C00, 0x1800, 0xF400, 0xE800, 0x07, 0x38, 0x1C0) | Reach(dx, 0x0600, 0x0C00, 0xFA00, 0xF400, 0x61, 0x92, 0x10C);
        bool Next() { bool bit = (mask & 1) != 0; mask >>= 1; return bit; }
        void Cell() => sprites.DrawGridCell(x, y, tile);
        if (!fight && y >= 0x8400) return;
        if (Next()) Cell();
        x += 0x800; tile += 2; if (Next()) Cell();
        x += 0x800; tile += 2; if (Next()) Cell();
        y += 0x1000;
        if (!fight && y >= 0x8400) { x -= 0x1000; y -= 0x1000; tile -= 4; return; }
        tile += 0x20; if (Next()) Cell();
        x -= 0x800; tile -= 2; if (Next()) Cell();
        x -= 0x800; tile -= 2; if (Next()) Cell();
        y += 0x1000;
        if (!fight && y >= 0x8400) { y -= 0x2000; tile -= 0x20; return; }
        tile += 0x20; if (Next()) Cell();
        x += 0x800; tile += 2; if (Next()) Cell();
        x += 0x800; tile += 2; if (Next()) Cell();
        x -= 0x1000; y -= 0x2000; tile -= 0x44;
        }
    }

    // pool A $35, $02:83E2: a bullet: moves with the scenery and its velocity, off the screen frees it; +10 counts its picture (0-5)
    private After StepShot(int slot, ObjectRecord r)
    {
        _e.MoveWithVelocity(r, 0);
        if (r.Y >= 0xF000 || r.X >= 0x9000) return After.Free;
        r.B = (ushort)(r.B + 1 >= 6 ? 0 : r.B + 1);
        int shot = 0xF64E + 4 * r.B;   // $02:8408: the pictures $F64E + 4 x count; mode 0 flat, otherwise through the perspective
        if (r.A == 0) _e.Sprites?.DrawFirstFlat(shot, r.X, r.Y);
        else _e.Sprites?.DrawLarge(shot, r.X, r.Y);
        return After.Keep;
    }

    // pool A $43, $02:858D: a pod: falls (vy + $10) and counts pictures while it is slow
    private After StepPod(int slot, ObjectRecord r)
    {
        _e.MoveWithVelocity(r, 0);
        if (r.Y >= 0xF000 || r.X >= 0x9000) return After.Free;
        r.Vy = (ushort)(r.Vy + 0x10);
        int v = (short)r.Vy;
        if (Math.Abs(v) < 0x200)
        {
            r.B++;
            _e.Sprites?.DrawLarge(0xF666 + (r.B & 0xC), r.X, r.Y);   // $02:85BB
        }
        else _e.Sprites?.DrawLarge(0xF676, r.X, r.Y);
        return After.Keep;
    }

    // pool B $78, $05:C39A: a piece of the dead body: flies, falls
    private After StepPiece(int slot, ObjectRecord r)
    {
        _e.MoveWithVelocity(r, 0);
        if (r.Y >= 0xF000 || r.X >= 0x9000 || r.Y >= 0xA000) return After.Free;
        if (r.A == 1)
        {
            r.Vy = (ushort)(r.Vy + 0x20);
            r.B = (ushort)(r.B + 1 >= 6 ? 0 : r.B + 1);
            _e.Sprites?.DrawFirstFlat(0xF64E + 4 * r.B, r.X, r.Y);   // $05:C3F6
        }
        else
        {
            if ((short)r.Vy < 0 || r.Vy < 0x200) r.Vy = (ushort)(r.Vy + 0x10);
            _e.Sprites?.DrawFirstFlat(0xF64E, r.X, r.Y);   // $05:C3D2
        }
        return After.Keep;
    }
}
