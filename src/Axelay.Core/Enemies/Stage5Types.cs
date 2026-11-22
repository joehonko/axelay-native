using Axelay.Core.Objects;
using Axelay.Core.Stage;

namespace Axelay.Core.Enemies;

/// <summary>
/// Stage 5's own types (docs/stage5-findings.md section 11), ported one by one and checked by the stage 5 replay
/// (Stage5StageRunReplayTests). A top view like stages 1 and 3 (built beside <see cref="Stage1Types"/>, whose shared types it uses).
/// Record fields as in <see cref="Stage1Types"/>: +06 X, +08 Y, +0A vx, +0C vy, +0E A, +10 B, +12 C, +14 D, +16 E.
/// The sprite calls are the closest <see cref="SpriteList"/> ones (the pictures are step 12ac's); only the records are compared.
/// </summary>
public sealed class Stage5Types
{
    private readonly EnemySystem _e;
    private readonly Dictionary<int, ushort[]> _parts = [];   // $0610 / $0680: the addresses of $DE's parts
    private readonly IReadOnlyList<int> _aimEE68;   // the fixed record $01:EE68 (pack table "aimEE68"): the point $E1 aims at when it sets off

    public Stage5Types(EnemySystem enemies)
    {
        _e = enemies;
        _aimEE68 = enemies.Data.Table("aimEE68");
        _crackOffsets = enemies.Data.Table("crackOffsets");
        _flame96 = enemies.Data.Table("flame96");
        _frames40 = enemies.Data.Table("frames40");
        _e.RegisterInit(0x9E, Init9E);
        _e.RegisterEnemy(0x9E, Step9E);
        _e.RegisterBullet(0x44, Step44);
        _e.RegisterInit(0xDC, InitDC);
        _e.RegisterEnemy(0xDC, StepDC);
        _e.RegisterBullet(0x3D, Step3D);
        _e.RegisterBullet(0x3E, Step3E);
        _e.RegisterInit(0x96, Init96);
        _e.RegisterEnemy(0x96, Step96);
        _e.RegisterInit(0xA9, InitA9);
        _e.RegisterEnemy(0xA9, StepA9);
        _e.RegisterBullet(0x3B, Step3B);
        _e.RegisterInit(0xA7, InitA7);
        _e.RegisterEnemy(0xA7, StepA7);
        _e.RegisterInit(0xDE, InitDE);
        _e.RegisterEnemy(0xDE, StepDE);
        _e.RegisterEnemy(1, (_, _) => After.Keep);   // $DE's parts: the loop skips types below $10
        _e.RegisterBullet(0x40, Step40);
        _e.RegisterInit(0x97, Init97);
        _e.RegisterEnemy(0x97, Step97);
        _e.RegisterEnemy(0x37, Step37);
        _e.RegisterEnemy(0x56, Step56);
        _e.RegisterInit(0x50, Init50);
        _e.RegisterBullet(6, Step06);
        _e.RegisterBullet(0x24, (_, _) => After.Keep);   // $02:C4F1: the flame wall fills it
        _e.RegisterInit(0xE1, InitE1);
        _e.RegisterEnemy(0xE1, StepE1);
        _e.RegisterBullet(0x41, Step41);
        _e.RegisterBullet(0x42, Step42);
        _e.RegisterInit(0x9C, Init9C);
        _e.RegisterEnemy(0x9C, Step9C);
        _e.RegisterInit(0xA8, InitA8);
        _e.RegisterEnemy(0xA8, StepA8);
        _ = new Stage3LateTypes(enemies, bulletsOnly: true);   // pool-A $38 ($02:D594): the same code as stage 3's
        Boss = new Stage5Boss(enemies);   // $5B and its children (M5 step 12ab)
    }

    /// <summary>The boss $5B and its children (step 12ab).</summary>
    public Stage5Boss Boss { get; }

    private SpriteList? Sprites => _e.Sprites;

    private void Draw(int definition, ObjectRecord r) => Sprites?.DrawShip(definition, r.X, r.Y);

    // the position byte of the script record: 0 = a random one ($02:BC15)
    private int PositionByte(ScriptRecord record)
    {
        int p = record.Argument >> 8 & 0xFF;
        return p != 0 ? p : _e.Rng.Next() & 0xFF;
    }

    private ObjectRecord? PoolBRecord(int address)
    {
        int offset = address - _e.PoolB.FirstAddress;
        if (offset < 0 || offset % ObjectPool.RecordSize != 0 || offset / ObjectPool.RecordSize >= _e.PoolB.Count) return null;
        return _e.PoolB.Slots[offset / ObjectPool.RecordSize];
    }

    // ---- type $9E, $03:9F1D / $03:A00A: a flyer that crosses the screen (the argument's low byte picks the way: 1 from the left, 2 from the right,
    // 3 from the side the ship is not on, 4 and anything else from the top; 4 swings sideways when low); it fires a pool-A $44 shot one step in 256 ----
    private void Init9E(ScriptRecord record)
    {
        int s = _e.PoolB.Allocate();   // $02:AEAD
        if (s < 0) return;
        var r = _e.PoolB.Slots[s];
        r.Kind = (ushort)record.Type;
        r.Mode = 0x0C06;
        r.Size = (byte)_e.ScaleHitPoints(2);
        r.Hit = 0;
        r.B = 0;
        int way = record.Argument & 0xFF;
        r.A = (ushort)way;
        switch (way)
        {
            case 1:
                r.X = 0;
                r.Y = (ushort)(PositionByte(record) << 8);
                r.Vy = 0;
                r.Vx = 0x0080;
                break;
            case 2:
                r.X = 0x8000;
                r.Y = (ushort)(PositionByte(record) << 8);
                r.Vy = 0;
                r.Vx = 0xFF80;
                break;
            case 3:
            {
                r.X = (ushort)((_e.Ship.X & 0x8000) ^ 0x8000);
                r.Y = (ushort)(PositionByte(record) << 8);
                r.Vy = 0;
                int swapped = (r.X >> 8 | r.X << 8) & 0xFFFF;
                r.Vx = (ushort)(~(((swapped << 1) - 0x80) & 0xFFFF) + 1);
                break;
            }
            case 4:
                r.Y = 0;
                r.X = (ushort)(PositionByte(record) << 7);
                r.Vy = 0x0100;
                r.Vx = 0;
                break;
            default:
                r.Y = 0;
                r.X = (ushort)(PositionByte(record) << 7);
                r.Vy = 0x0180;
                r.Vx = 0;
                break;
        }
    }

    private After Step9E(int slot, ObjectRecord r)
    {
        _e.MoveWithVelocity(r, 0);
        if (r.Y >= 0xF000) return After.Free;
        if (EnemySystem.TakeDamage(r)) return _e.Die(slot, r);
        if ((_e.Rng.Next() & 0xFF) == 0)
        {
            int a = _e.PoolA.Allocate();   // $02:AE71
            if (a >= 0)
            {
                var q = _e.PoolA.Slots[a];
                q.Kind = 0x44;
                q.Mode = 3;
                q.X = r.X;
                q.Y = r.Y;
                q.Vx = (ushort)(r.A == 4 ? 0 : r.Vx << 1);
                q.Vy = (ushort)(r.Vy << 1);
                q.A = (ushort)(r.A & 3);
                _e.Sounds.Add(0x1B);
            }
        }
        if (r.A == 0)
        {
            DrawBody(r);
            return After.Keep;
        }
        if (r.A == 4)
        {
            r.Vx = (ushort)(r.Vx + r.B);
            if (r.Y >= 0x6000 && r.B == 0)
                r.B = (ushort)(r.X < _e.Ship.X ? 0x10 : 0xFFF0);
            DrawBody(r);
            return After.Keep;
        }
        Draw((r.Vx & 0x8000) != 0 ? 0xC0BF : 0xC0BB, r);
        return After.Keep;
    }

    // the straight-down picture, growing with the height ($C0AB, +4 at $1000, $3000 and $5000)
    private void DrawBody(ObjectRecord r)
    {
        int d = 0xC0AB;
        if (r.Y >= 0x1000) d += 4;
        if (r.Y >= 0x3000) d += 4;
        if (r.Y >= 0x5000) d += 4;
        Draw(d, r);
    }

    // ---- pool A $44, $02:811D: the shot of $9E: moves with the scenery and its velocity; freed at Y $F000 or X $9000 ----
    private After Step44(int slot, ObjectRecord r)
    {
        _e.MoveWithVelocity(r, 0);
        if (r.Y >= 0xF000 || r.X >= 0x9000) return After.Free;
        r.B++;
        if (r.A == 0)
        {
            Draw(0xC0C3 + (r.B & 4), r);
            return After.Keep;
        }
        Draw(0xC0CB + (r.B & 4) + ((r.Vx & 0x8000) != 0 ? 8 : 0), r);
        return After.Keep;
    }

    // ---- type $DC with its pool-A $3D, $03:9769 / $03:97C7 / $03:97D7: a column of lava rising and sinking. The init makes the $3D record (the
    // last free pool-A record but the first) and a pool-B $DC that follows it (hitbox only: nothing on it takes damage) ----
    private void InitDC(ScriptRecord record)
    {
        int sb = _e.PoolB.Allocate();   // $02:AEAD
        if (sb < 0) return;
        int sa = -1;
        for (int k = _e.PoolA.Count - 1; k >= 1 && sa < 0; k--) if (_e.PoolA.Slots[k].IsFree) sa = k;   // $03:9776: from the last record down to the second
        if (sa < 0) return;
        var a = _e.PoolA.Slots[sa];
        a.Kind = 0x3D;
        a.Mode = 0;
        a.X = (ushort)(((record.Argument & 0xFF) << 8) >> 1);
        a.Y = (ushort)((record.Argument >> 8 & 0xFF) << 8 | _e.Script!.FollowingTriggerWord & 0xFF);   // the word at +4 swapped: the next record's first byte is its low byte
        a.A = 0;
        a.B = 0;
        a.E = (ushort)_e.PoolB.AddressOf(sb);
        var b = _e.PoolB.Slots[sb];
        b.Kind = 0xDC;
        b.Mode = 0x0C06;
        b.X = a.X;
        b.Y = a.Y;
        b.E = (ushort)_e.PoolA.AddressOf(sa);
    }

    private After StepDC(int slot, ObjectRecord r)
    {
        int offset = r.E - _e.PoolA.FirstAddress;
        if (offset >= 0 && offset / ObjectPool.RecordSize < _e.PoolA.Count)
        {
            var a = _e.PoolA.Slots[offset / ObjectPool.RecordSize];
            r.X = a.X;
            r.Y = a.Y;
        }
        return After.Keep;
    }

    private int Perspective(int yHigh) => _e.Tables.Perspective[yHigh & 0xFF] & 0xFF;   // $01:E729

    private static ushort Lane(ushort x) => (ushort)((((x & 0x4000) ^ 0x4000) << 1) - 0x4000);   // the lava's other lane: X +/- $4000

    // $03:9867: one picture of the column: vx pulled by $20 toward the lane's side, X moves by it, Y up by $1000; returns the carry (no borrow)
    private static bool Column(ObjectRecord r)
    {
        r.Vx = (ushort)(r.Vx + ((r.X & 0x4000) == 0 ? 0x20 : -0x20));
        r.X = (ushort)(r.X + r.Vx);
        bool carry = r.Y >= 0x1000;
        r.Y = (ushort)(r.Y - 0x1000);
        return carry;
    }

    private void DrawColumn(ObjectRecord r, int definition) => Sprites?.DrawFlatAll(definition, r.X, r.Y >> 8);   // $02:B143

    // $03:991E: a spark ($3E) near the column's foot
    private void SparkSmall(ObjectRecord r)
    {
        int a = _e.PoolA.Allocate();   // $02:AE71
        if (a < 0) return;
        var q = _e.PoolA.Slots[a];
        q.Kind = 0x3E;
        q.Mode = 0;
        q.X = (ushort)((_e.Rng.Next() & 0x07FF) - 0x0400 + r.X);
        q.Y = (ushort)(r.Y - 0x0800);
        q.Vx = (ushort)((_e.Rng.Next() & 0x7F) - 0x40);
        q.Vy = (ushort)-(_e.Rng.Next() & 0x01FF);
        q.A = 8;
        q.B = 0;
    }

    // $03:98CF: a spark ($3E) from the top of the column (called with Y = $B800)
    private void SparkBig(ObjectRecord r)
    {
        int a = _e.PoolA.Allocate();
        if (a < 0) return;
        var q = _e.PoolA.Slots[a];
        q.Kind = 0x3E;
        q.Mode = 0;
        q.X = (ushort)((_e.Rng.Next() & 0x1FFF) - 0x1000 + r.X);
        q.Y = (ushort)(r.Y - 0x1000);
        q.Vx = (ushort)((_e.Rng.Next() & 0xFF) - 0x80);
        q.Vy = (ushort)-((_e.Rng.Next() & 0x01FF) + 0x0100);
        q.A = 0x10;
        q.B = 0;
    }

    // $03:9888: the base picture and a small spark
    private void Base3D(ObjectRecord r)
    {
        DrawColumn(r, 0xD80B + ((_e.Clock & 6) << 1));
        SparkSmall(r);
    }

    // $03:989B: the top picture (Y $B800), a big spark, and sound $37 every 8 steps
    private void Top3D(ObjectRecord r)
    {
        int a = (_e.Clock & 6) << 1;
        if (a == 0x0C) a = 4;
        ushort y = r.Y;
        r.Y = 0xB800;
        DrawColumn(r, 0xD81B + a);
        SparkBig(r);
        r.Y = y;
        if ((_e.Clock & 7) == 0) _e.Sounds.Add(0x37);
    }

    private After Step3D(int slot, ObjectRecord r)
    {
        switch (r.A)
        {
            case 0:
            {
                ushort sx = r.X, sy = r.Y;
                r.Y = (ushort)(Perspective(r.Y >> 8) << 8);
                Base3D(r);
                r.B = (ushort)(r.B + 0x100);
                r.Y = (ushort)(r.Y - (r.B & 0x0F00));
                r.Vx = 0;
                int count = r.B & 0xF000;
                if (count != 0)
                    do { DrawColumn(r, 0xD7B7); Column(r); count = count - 0x1000 & 0xFFFF; } while (count != 0);
                DrawColumn(r, 0xD7B3); Column(r);
                DrawColumn(r, 0xD7AF); Column(r);
                if ((r.Y & 0x8000) != 0 && r.Y < 0xE000) { r.A++; r.C = 0; }
                r.Y = sy;
                r.X = sx;
                return After.Keep;
            }
            case 1:
                r.C++;
                if (r.C == 0x40) { r.A++; r.C = 0; }
                return Picture3D(r);
            case 2: return Rise3D(r);
            case 3: return Fall3D(r);
            case 4:
                r.B++;
                if (r.B == 0x40) { r.A++; r.B = 0xE000; }
                return Tail3D(r);
            default: return Fade3D(slot, r);
        }
    }

    // $03:9977: the column's pictures while it stands (state 1, and the end of state 2)
    private After Picture3D(ObjectRecord r)
    {
        ushort sx = r.X, sy = r.Y;
        r.Y = (ushort)(Perspective(r.Y >> 8) << 8);
        Base3D(r);
        r.B = (ushort)(r.B + 0x100);
        r.Y = (ushort)(r.Y - (r.B & 0x0F00));
        r.Vx = 0;
        bool carry;
        do { DrawColumn(r, 0xD7B7); carry = Column(r); } while (carry);
        r.Y = sy;
        r.X = sx;
        return After.Keep;
    }

    // state 2 ($03:99D7): the column swells; at the top it turns into the falling one (state 3, in the other lane)
    private After Rise3D(ObjectRecord r)
    {
        r.C = (ushort)(r.C + 0x0400);
        if (r.C >= 0xC000)
        {
            r.A++;
            r.B = (ushort)(Perspective(r.Y >> 8) << 8);
            r.X = (ushort)(r.X + Lane(r.X));
            r.Y = 0xB000;
            return Fall3D(r);
        }
        ushort sy = r.Y;
        r.Y = r.C;
        ushort sx = r.X;
        r.X = (ushort)(r.X + Lane(r.X));
        int s98 = 0;
        r.Vx = 0;
        int s9a = 0;
        int t = r.C - 0xA000;
        if (t >= 0)
        {
            s9a = (t & 0xF000) >> 12;
            Top3D(r);
        }
        while (true)
        {
            s9a++;
            int definition;
            if (s9a < 5)
            {
                if (s9a == 4) definition = 0xD7D3;
                else
                {
                    definition = s9a == 1 ? 0xD7E7 : s9a == 2 ? 0xD7E3 : 0xD7DF;
                    if ((_e.Clock & 0x10) != 0) definition += 0x18;
                }
            }
            else
            {
                s98 = s98 - 0x1000 & 0xFFFF;
                definition = (s98 & 0x3000) != 0 ? 0xD7DB : 0xD7D7;
            }
            DrawColumn(r, definition);
            if (!Column(r)) break;
        }
        r.X = sx;
        r.Y = sy;
        return Picture3D(r);
    }

    // state 3 ($03:9A9E): the falling column
    private After Fall3D(ObjectRecord r)
    {
        ushort sy = r.Y;
        r.B = (ushort)(r.B - 0x100);
        r.Y = r.B;
        if ((r.B & 0x8000) != 0)
        {
            r.A++;
            r.B = 0;
        }
        else
        {
            ushort sx = r.X;
            r.X = (ushort)(r.X + Lane(r.X));
            r.Vx = 0;
            int s9a = 0;
            bool carry;
            do
            {
                s9a++;
                DrawColumn(r, s9a == 1 ? 0xD7BF : s9a == 2 ? 0xD7BB : 0xD7B7);
                carry = Column(r);
            } while (carry);
            r.X = sx;
        }
        r.Y = sy;
        return Tail3D(r);
    }

    // $03:9AEF: the end of states 3 and 4: the foot
    private After Tail3D(ObjectRecord r)
    {
        r.C = (ushort)(r.C + 0x0400);
        int s98 = r.C;
        Top3D(r);
        ushort sy = r.Y;
        r.Y = (ushort)(r.Y + (r.C & 0x0F00));
        ushort sx = r.X;
        r.Vx = 0;
        bool carry;
        do
        {
            s98 = s98 + 0x1000 & 0xFFFF;
            DrawColumn(r, (s98 & 0x3000) == 0 ? 0xD7D7 : 0xD7DB);
            carry = Column(r);
        } while (carry);
        r.X = sx;
        r.Y = sy;
        return After.Keep;
    }

    // state 5 ($03:9B49): the column drains away; at the end it frees its $DC and itself
    private After Fade3D(int slot, ObjectRecord r)
    {
        Top3D(r);
        int t = r.B - 0x0400;
        r.B = (ushort)t;
        if (t < 0)
        {
            var dc = PoolBRecord(r.E);
            if (dc != null) { dc.Kind = 0; dc.Mode = 0; }
            return After.Free;
        }
        int s9a = ((r.B & 0xF000) >> 12) + 1;
        ushort sy = r.Y;
        int s98 = r.B;
        r.Y = (ushort)(r.Y + 0x0C00 - (r.B & 0x0C00));
        ushort sx = r.X;
        r.Vx = 0;
        while (--s9a != 0)
        {
            int definition;
            if (s9a < 4)
            {
                definition = s9a == 1 ? 0xD7C7 : s9a == 2 ? 0xD7CB : 0xD7CF;
                if ((_e.Clock & 0x10) != 0) definition += 0x24;
            }
            else if (s9a == 4) definition = 0xD7D3;
            else
            {
                s98 = s98 + 0x1000 & 0xFFFF;
                definition = (s98 & 0x3000) != 0 ? 0xD7DB : 0xD7D7;
            }
            DrawColumn(r, definition);
            Column(r);
        }
        r.X = sx;
        r.Y = sy;
        return After.Keep;
    }

    // ---- pool A $3E, $02:8542: a spark of the column: flies for +0E steps (with +10 set another picture) ----
    private After Step3E(int slot, ObjectRecord r)
    {
        _e.MoveWithVelocity(r, 0);
        if (r.Y >= 0xD000 || r.X >= 0x9000) return After.Free;
        r.A = (ushort)(r.A - 1);
        if ((r.A & 0x8000) != 0) return After.Free;
        Sprites?.DrawFirstFlat(r.B == 0 ? 0xD827 + (r.A & 0x0C) : 0xF676, r.X, r.Y);   // $02:B19B: flat Y, no perspective (M5 step 12z9: the sweep found it)
        return After.Keep;
    }

    // ---- type $96, $03:A0D8 / $03:A111: a burst of lava from a vent: it holds a base position (+0A, +0C) that moves with the scenery; waits 23 steps,
    // then 63 steps in which it is dangerous (hitbox) and its pictures climb ----
    private void Init96(ScriptRecord record)
    {
        int s = _e.PoolB.Allocate();
        if (s < 0) return;
        var r = _e.PoolB.Slots[s];
        r.Kind = (ushort)record.Type;
        r.Mode = 0;
        r.Size = 1;
        r.Hit = 0;
        r.Y = (ushort)((record.Argument & 0xFF) << 8);
        r.Vy = r.Y;
        r.X = (ushort)(((record.Argument >> 8 & 0xFF) << 8) >> 1);
        r.Vx = r.X;
        r.A = 0;
        r.B = 0;
    }

    private After Step96(int slot, ObjectRecord r)
    {
        r.X = r.Vx;
        r.Y = r.Vy;
        _e.MoveWithScenery(r);
        r.Vx = r.X;
        r.Vy = r.Y;
        if (r.Y >= 0xF000) return After.Free;
        if (r.A != 1)
        {
            r.Mode = 0;
            r.B++;
            Sprites?.DrawLarge(0xC107 + (r.B & 0x0C), r.X, r.Y);
            if (r.B == 0x17)
            {
                r.A++;
                r.B = 0;
                _e.Sounds.Add(0x28);
            }
            return After.Keep;
        }
        r.Mode = 0x0C06;
        r.B++;
        if (r.B == 0x40)
        {
            r.A = 0;
            r.B = 0;
            return After.Keep;
        }
        r.C = (ushort)(r.C + 1 >= 0x0C ? 0 : r.C + 1);
        r.D = (ushort)(r.D + 8);
        DrawFlame96(r);
        r.Y = (ushort)(r.Vy - ((r.B << 8 & 0xFFFF) >> 2));
        return After.Keep;
    }

    // $03:A198-$A1E1: the chain of fire: from the chimney (Y through the perspective, up by the age), one flame every $800 lines down the column
    // (up to 8, as many as the age / 8 + 1), each swung sideways on a turning angle (+14, +$0C a flame); the picture of each from $01:ED1D
    private void DrawFlame96(ObjectRecord r)
    {
        if (Sprites is not { } sprites) return;
        int index = (r.B >> 3) + ((r.C & 0x0C) << 1), angle = r.D;
        ushort y = (ushort)((Perspective(r.Y >> 8) << 8) - (r.B << 8));
        do
        {
            angle = angle + 0x0C & 0xFFFF;
            var (vx, vy) = _e.Tables.VelocityE129(angle);   // $02:BBC7
            sprites.DrawFlatAll(0xC107 + 4 * (_flame96[index] & 0xFF), (ushort)(r.X + vx), (ushort)(y + vy) >> 8);
            y = (ushort)(y + 0x0800);
            index--;
        } while ((index & 7) != 7);
    }

    // ---- type $A9 with its pool-A $3B, $03:9E01 / $03:9E5E, $02:85D6: a craft that comes down from the top toward the ship's side, and from step $80 to $BF
    // drops a bomb ($3B) every 4 steps, which follows it sideways ----
    private void InitA9(ScriptRecord record)
    {
        int s = _e.PoolB.Allocate();
        if (s < 0) return;
        var r = _e.PoolB.Slots[s];
        r.Kind = (ushort)record.Type;
        r.Mode = 0x0C06;
        r.Size = (byte)_e.ScaleHitPoints(0x10);
        r.Hit = 0;
        r.X = (ushort)(((record.Argument & 0xFF) << 8) >> 1);
        r.Y = 0;
        int v = (_e.Rng.Next() & 0x3F) + 0x40;
        r.Vx = (ushort)(r.X >= _e.Ship.X ? -v : v);
        r.Vy = 0x30;
        r.A = 0;
    }

    private After StepA9(int slot, ObjectRecord r)
    {
        _e.MoveWithVelocity(r, 0);
        if (r.Y >= 0xF000 || r.X >= 0x9000) return After.Free;
        bool hit = r.Hit != 0;
        if (EnemySystem.TakeDamage(r)) return _e.Die(slot, r);
        if (hit) _e.Sounds.Add(3);
        r.A++;
        if (r.A >= 0x80 && r.A < 0xC0 && (r.A & 3) == 0)
        {
            int a = _e.PoolA.Allocate();
            if (a >= 0)
            {
                var q = _e.PoolA.Slots[a];
                q.Kind = 0x3B;
                q.Mode = 3;
                q.X = r.X;
                q.Y = (ushort)(r.Y + 0x0800);
                q.Vx = 0;
                q.Vy = 0x0180;
                q.A = (ushort)_e.PoolB.AddressOf(slot);
            }
        }
        if (r.A is >= 0x60 and < 0x80) Sprites?.DrawLarge(0xC467 + (_e.Clock & 4), r.X, (ushort)(r.Y + 0x0600));   // $03:9F01: the hatch opening
        else if (r.A is >= 0x80 and < 0xC0) Sprites?.DrawLarge(0xC46F, r.X, (ushort)(r.Y + 0x0600));   // $03:9EC5: the hatch open, dropping bombs
        int d = 0xC457;
        if (r.Y >= 0x1000) d += 4;
        if (r.Y >= 0x2000) d += 4;
        if (r.Y >= 0x4000) d += 4;
        Draw(d, r);
        return After.Keep;
    }

    private After Step3B(int slot, ObjectRecord r)
    {
        _e.MoveWithVelocity(r, 0);
        if (r.Y >= 0xD000 || r.X >= 0x9000) return After.Free;
        if (r.A != 0)
        {
            var parent = PoolBRecord(r.A);
            if (parent != null && parent.Kind == 0xA9) r.X = parent.X;
            else r.A = 0;
        }
        Sprites?.DrawLarge(0xC47B, r.X, r.Y);
        return After.Keep;
    }

    // ---- type $A7, $03:9BE6 / $03:9C2D: a pod that climbs from the top, stops, turns toward the ship and fires aimed bullets (+10 of them, the angle
    // turning by $10 each), then drifts down ----
    private void InitA7(ScriptRecord record)
    {
        int s = _e.PoolB.Allocate();
        if (s < 0) return;
        var r = _e.PoolB.Slots[s];
        r.Kind = (ushort)record.Type;
        r.Mode = 0x0C06;
        r.Size = (byte)_e.ScaleHitPoints(2);
        r.Hit = 0;
        r.X = (ushort)(((record.Argument & 0xFF) << 8) >> 1);
        r.Y = 0;
        r.Vx = (ushort)((_e.Rng.Next() & 0x7F) - 0x40);
        r.Vy = 0x0200;
        r.A = 0;
        r.B = 0;
    }

    private After StepA7(int slot, ObjectRecord r)
    {
        _e.MoveWithVelocity(r, 0);
        if ((ushort)(r.X + 0x0800) >= 0xA000) return After.Free;
        if (r.Y >= 0xE000) return After.Free;
        if (EnemySystem.TakeDamage(r)) return _e.Die(slot, r);
        if (r.A == 1)
        {
            int carry = r.C >= 0x10 ? 1 : 0;
            r.C = (ushort)(r.C - 0x10);
            _e.Fire(r, carry, r.C & 0xFF);   // $02:C32A
            if (--r.B == 0)
            {
                r.A++;
                r.Vy = (ushort)(r.Vy + 2);
            }
        }
        else if (r.A == 2) r.Vy = (ushort)(r.Vy + 2);
        else
        {
            r.Vy = (ushort)(r.Vy - 8);
            if ((r.Vy & 0x8000) != 0)
            {
                r.A++;
                r.Vx = 0;
                r.Vy = 0;
                r.C = (ushort)(_e.AngleToShip(r) + 0x30);   // $02:BADB
                r.B = 5;
            }
        }
        // $03:9C9E: the sums for Y $0800/$1000/$2000 are never stored (those branches jump past STA $90 to $9CEC), so above Y $4000
        // the picture stays $C0DF (M5 step 12z9: the sweep found $C0E3-$C0EB drawn where the original draws $C0DF)
        int d = 0xC0DF;
        if (r.Y >= 0x4000) d = 0xC0EF;
        if (r.Y >= 0x6000) d += 8;
        if (r.Y >= 0x8000) d += 8;
        if (r.Y >= 0x4000 && (_e.Clock & 2) != 0) d += 4;   // $03:9CDC: lower down it alternates between two pictures
        Draw(d, r);
        return After.Keep;
    }

    // ---- type $DE with its parts (kind 1) and pool-A $40, $03:93A3 / $03:94DE, $02:860C: a big craft from the side with 4 + difficulty orbiting
    // gun parts; it enters (state 0), rises (1), and in state 2 fires a pair of $40 shots every 64 steps; the init also sets $0602 ----
    private void InitDE(ScriptRecord record)
    {
        int s = _e.PoolB.Allocate();
        if (s < 0) return;
        var r = _e.PoolB.Slots[s];
        r.Kind = (ushort)record.Type;
        r.Mode = 0x140A;
        r.Size = (byte)_e.ScaleHitPoints(0x80);
        r.Hit = 0;
        r.Y = 0xC000;
        int value;
        bool first = (record.Argument & 0xFF) == 0;
        if (first)
        {
            r.D = 0x6000;
            value = _e.Ship.X;
            _e.HScroll!.Quarter = (ushort)value;
        }
        else
        {
            r.D = 0x8000;
            value = _e.HScroll!.Quarter ^ 0x4000;
        }
        if ((value & 0x4000) != 0)
        {
            r.X = 0xF000;
            r.Vx = 0x0080;
        }
        else
        {
            r.X = 0x9000;
            r.Vx = 0xFF80;
        }
        r.Vy = 0xFF40;
        r.A = 0;
        r.B = 0;
        r.C = (ushort)(first ? 0x0610 : 0x0680);
        r.E = 0;
        var parts = new ushort[8];
        _parts[r.C] = parts;
        for (int k = 0; k < _e.Difficulty + 4; k++)
        {
            int p = _e.PoolB.Allocate();   // $03:9442
            if (p < 0) continue;
            var part = _e.PoolB.Slots[p];
            part.Kind = 1;
            part.Mode = 0x0C06;
            part.Size = (byte)_e.ScaleHitPoints(0x20);
            part.Hit = 0;
            part.X = r.X;
            part.Y = r.Y;
            part.A = _e.Rng.Next();
            part.B = _e.Rng.Next();
            parts[k] = (ushort)_e.PoolB.AddressOf(p);
        }
    }

    private ushort[] Parts(ObjectRecord r) => _parts.TryGetValue(r.C, out var a) ? a : [];

    // the parts turn into burst blasts ($03:94A8): the three offsets from the random state. The loop reaches $94A8 after two INYs, so its BEQ on the
    // part's address never skips: an empty entry (a destroyed part) draws its three numbers too and writes into the low direct page
    private void BlastParts(ObjectRecord r)
    {
        var parts = Parts(r);
        for (int k = 0; k < _e.Difficulty + 4; k++)
        {
            if (k < parts.Length && parts[k] != 0 && PoolBRecord(parts[k]) is { } part) _e.Explode(part, 2);
            else for (int d = 0; d < 3; d++) _e.Rng.Next();
        }
    }

    private After StepDE(int slot, ObjectRecord r)
    {
        _e.MoveWithVelocity(r, 0);
        if (r.Y >= 0xF000 || r.X >= 0xA000 && r.X < 0xE000)
        {
            BlastParts(r);
            return After.Free;
        }
        bool hit = r.Hit != 0;
        if (EnemySystem.TakeDamage(r))
        {
            BlastParts(r);
            return _e.Die(slot, r);
        }
        if (hit)
        {
            _e.Sounds.Add(3);
            if (r.E == 0 && r.Size < 0x20)
            {
                _e.Sounds.Add(0x39);
                r.E++;
                _e.AddScore(0x0100);
            }
        }
        switch (r.A)
        {
            case 1:
                r.B += 3;
                r.Vx = (ushort)_e.Tables.SineE529[r.B & 0xFF];
                if (r.Y < r.D)
                {
                    r.A++;
                    r.B = 0;
                    r.Vx = 0;
                    r.Vy = 0xFF80;
                }
                break;
            case 2:
                if (r.Size >= 0x20 && (r.B & 0x7F) == 0)
                {
                    _e.Sounds.Add(0x1B);
                    if (Shot40(r, 0x80, 8)) Shot40(r, 0x7F, 0xFFF8);
                }
                r.B += 2;
                r.Vx = (ushort)_e.Tables.SineE529[r.B + 0x40 & 0xFF];
                if (r.B == 0x0202)
                {
                    r.A++;
                    r.B = 0;
                    r.Vy = 0xFFC0;
                    r.Vx = (ushort)((r.X & 0x4000) == 0 ? 0x0080 : 0xFF80);
                }
                break;
            case 3: break;
            default:
                r.B++;
                if (r.B == 0x70)
                {
                    r.Vx = 0;
                    r.A++;
                    r.B = 0x40;
                }
                break;
        }
        PartsPass(r);
        DrawDE(r);
        return After.Keep;
    }

    // $03:964C-$96B0: the body by its hit points (below $20: $DAB7), in state 2 the muzzle flash for the last $20 steps of its $80 (one extra piece), then the
    // parts that are behind the body (+16 set: the rocks on the far half of their circle are drawn after it)
    private void DrawDE(ObjectRecord r)
    {
        int picture = 0xDAB7;
        if ((r.Size & 0xFF) >= 0x20)
        {
            picture = 0xDAA7;
            int c = r.B & 0x7F;
            if (r.A == 2 && c >= 0x60)
            {
                Sprites?.DrawLarge(c < 0x68 ? 0xDACF : c < 0x70 ? 0xDAD3 : c < 0x78 ? 0xDAD7 : 0xDADB, r.X, r.Y);
                picture = 0xDAAF;
            }
        }
        int clock = _e.Clock & 4;
        Draw(picture + clock, r);
        var parts = Parts(r);
        for (int k = 0; k < _e.Difficulty + 4 && k < parts.Length; k++)
            if (parts[k] != 0 && PoolBRecord(parts[k]) is { E: not 0 } p) Draw(0xDA8F + clock, p);
    }

    private bool Shot40(ObjectRecord r, int a, int b)
    {
        int s = _e.PoolA.Allocate();
        if (s < 0) return false;
        var q = _e.PoolA.Slots[s];
        q.Kind = 0x40;
        q.Mode = 3;
        q.X = r.X;
        q.Y = (ushort)(r.Y + 0x0400);
        q.Vx = 0;
        q.Vy = 0x0180;
        q.A = (ushort)a;
        q.B = (ushort)b;
        return true;
    }

    // $03:9624: every part, in order: damage, then its place on the two turning angles around the parent
    private void PartsPass(ObjectRecord parent)
    {
        var parts = Parts(parent);
        ushort px = parent.X, py = parent.Y;
        for (int k = 0; k < _e.Difficulty + 4 && k < parts.Length; k++)
        {
            if (parts[k] == 0 || PoolBRecord(parts[k]) is not { } p) continue;
            if (EnemySystem.TakeDamage(p))
            {
                _e.Explode(p, 2);   // $03:96B7
                parts[k] = 0;
                _e.AddScore(0x30);
                continue;
            }
            p.A = (ushort)(p.A + 4);
            p.X = (ushort)((ushort)_e.Tables.SineE329[p.A & 0xFF] * 4 + px);
            int second = (ushort)_e.Tables.SineE329[p.A + 0xC0 & 0xFF];
            p.B = (ushort)(p.B + 4);
            int a = ((ushort)_e.Tables.SineE329[p.B & 0xFF] << 1 & 0xFFFF) + second & 0xFFFF;
            p.Y = (ushort)(a + py);
            if ((a & 0x8000) != 0) p.E = 1;
            else
            {
                Draw(0xDA8F + (_e.Clock & 4), p);
                p.E = 0;
            }
        }
    }

    // ---- pool A $40, $02:860C: a shot of $DE: wavers sideways on its angle ----
    private After Step40(int slot, ObjectRecord r)
    {
        _e.MoveWithVelocity(r, 0);
        if (r.Y >= 0xF000) return After.Free;
        r.A = (ushort)(r.A + r.B);
        r.Vx = (ushort)_e.Tables.SineE129[r.A & 0xFF];
        int frame = _frames40[r.A >> 4 & 0x0F] & 0xFF;   // $01:DD05, by the sway angle
        if (frame == 0x0A) frame += _e.Clock >> 1 & 1;
        Draw(0xDABF + frame * 4, r);
        return After.Keep;
    }

    // ---- type $A8, $03:9CF6 / $03:9D27: an emitter (+10 = 0: stands in the scenery, waits +0E steps, then every step has a 1 in 64 chance (one draw)
    // of throwing a $A8 seed) and the seed (+10 = 1: a lobbed blob, hit points 2 scaled, that falls and ends after $90 steps) ----
    private void InitA8(ScriptRecord record)
    {
        int s = _e.PoolB.Allocate();
        if (s < 0) return;
        var r = _e.PoolB.Slots[s];
        r.Kind = (ushort)record.Type;
        r.Mode = 0;
        r.Size = 0;
        r.Hit = 0;
        r.Y = 0;
        r.X = (ushort)(((record.Argument & 0xFF) << 8) >> 1);
        r.A = (ushort)(record.Argument >> 8 & 0xFF);
        r.B = 0;
    }

    private After StepA8(int slot, ObjectRecord r)
    {
        if (r.B == 0)
        {
            _e.MoveWithScenery(r);   // $02:AEE9
            if (r.Y >= 0xF000) return After.Free;
            if (r.A != 0) { r.A--; return After.Keep; }
            if ((_e.Rng.Next() & 0x3F) != 0) return After.Keep;
            int s = _e.PoolB.Allocate();
            if (s < 0) return After.Keep;
            var c = _e.PoolB.Slots[s];
            c.Kind = 0xA8;
            c.Mode = 0x0C06;
            c.Size = (byte)_e.ScaleHitPoints(2);
            c.Hit = 0;
            c.Y = r.Y;
            c.X = r.X;
            c.Vx = (ushort)((_e.Rng.Next() & 0x7F) - 0x40);
            c.Vy = (ushort)((_e.Rng.Next() & 0x3F) + 0xFE00);
            c.A = 0;
            c.B = 1;
            return After.Keep;
        }
        _e.MoveWithVelocity(r, 0);   // $02:AF18
        if (r.Y >= 0xF000 || r.X >= 0x9000) return After.Free;
        if (EnemySystem.TakeDamage(r)) return _e.Die(slot, r);
        r.Vy = (ushort)(r.Vy + 8);
        r.A++;
        if (r.A >= 0x90) return After.Free;
        if (r.A >= 0x80)
        {
            r.Mode = 0;
            r.Vy = 0xFF80;
            Sprites?.DrawLarge(0xC453, r.X, r.Y);
            return After.Keep;
        }
        int a = r.A;
        if (a >= 0x40) a = (-a & 0xFFFF) + 0x7F;
        Sprites?.DrawLarge(0xC433 + ((a >> 1) & 0x1C), r.X, r.Y);
        return After.Keep;
    }

    // $04:FCE4: the BG1 tilemap word address of a picture (the row from the script position, the column from +10)
    private static ushort Fce4(int a, ObjectRecord r)
    {
        a = (a + 0xF0) & 0x1FF;
        int a2 = (a << 2) & 0xFFFF;
        int a4 = 0x03E0 - (a2 & 0x03FF) & 0xFFFF;
        a4 = a4 + (a2 & 0x0400) & 0xFFFF;
        a4 = a4 + (r.B >> 2) & 0xFFFF;
        return (ushort)a4;
    }

    // $01:EB5B: the wait before the next picture of type $9C, by its picture count
    private static readonly byte[] Wait9C = [0x01, 0x01, 0x01, 0x30, 0x30, 0x01, 0x01, 0x40];
    // $01:EB50: the first angle of the $D5 pods, by their count
    private static readonly byte[] AngleD5 = [0x00, 0x55, 0xAA];

    private readonly IReadOnlyList<int> _frames40;   // $01:DD05
    private readonly IReadOnlyList<int> _flame96;   // $01:ED1D
    private readonly IReadOnlyList<int> _crackOffsets;   // $1B:FC52: per picture the row offset ($A4) and X offset ($A2)
    private ushort _counter0850, _counter0854;   // $0850 numbers $9C and $97 (not wrapped), $0854 the $D5 pods (0-2)

    // ---- type $9C, $02:D723 / $02:D774: a vent in the scenery: no hitbox, never dies; its pictures are tiles written into BG1 ($02:F7EB: not ported,
    // the picture is step 12ac's), and while it waits it throws a $D5 pod ($02:D3EF) when its count is 4 ----
    private void Init9C(ScriptRecord record)
    {
        int s = _e.PoolB.Allocate();
        if (s < 0) return;
        var r = _e.PoolB.Slots[s];
        r.Kind = (ushort)record.Type;
        r.Mode = 0;
        r.Size = 0;
        r.Hit = 0;
        r.X = (ushort)((record.Argument & 0xFF) << 8);
        r.Y = 0;
        r.A = 0;
        r.C = 0x20;
        r.D = 0;
        r.E = _counter0850++;
        r.B = (ushort)((record.Argument & 0xFF) - 8);
        r.Vy = Fce4(record.TriggerWord + 0x28, r);
    }

    private After Step9C(int slot, ObjectRecord r)
    {
        _e.MoveWithScenery(r);   // $02:AEE9
        if (r.Y >= 0xF000) return After.Free;
        if (r.A == 0)
        {
            if ((r.D & 7) == 4 && (r.C & 0x0F) == 0 && r.Y >= 0x3800) MakeD5(r);
            if (--r.C != 0) return After.Keep;
            r.A++;
            r.C = Wait9C[r.D & 7];
            r.D++;
            return After.Keep;
        }
        if ((_e.Clock & 7) == (r.E & 7))
        {
            r.A = 0;
            _e.DrawTileStream(_e.TileStreamWord(0xFDE4 + 2 * (r.D - 1 & 7)), r.Vy);   // $02:D7D1: the picture at the word kept in +0C
        }
        return After.Keep;
    }

    // $02:D3EF: a $D5 pod above the parent: first angle by the count $0854, aimed up by $0800; the parent's +16 bit 0 picks its turning way
    private void MakeD5(ObjectRecord parent)
    {
        int s = _e.PoolB.Allocate();
        if (s < 0) return;
        var d = _e.PoolB.Slots[s];
        d.Kind = 0xD5;
        d.Mode = 0x0C06;
        d.Size = (byte)_e.ScaleHitPoints(8);
        d.Hit = 0;
        d.X = parent.X;
        d.Y = (ushort)(parent.Y - 0x0800);
        d.A = 0;
        d.B = 0x20;
        d.E = (ushort)(parent.E & 1);
        d.C = AngleD5[_counter0854];
        var (vx, vy) = _e.Tables.VelocityE129(d.C);   // $02:BBC7
        d.Vy = vy;
        d.Vx = (ushort)(vx << 1);
        if (++_counter0854 == 3) _counter0854 = 0;
    }

    // ---- types $97, $37 and $56: a crack in the ground that lets a lava worm out (docs/stage5-findings.md section 12). The worm's 14 trail points
    // live in five 96-byte blocks outside the pools ($0620 + $60 x k: kind, count, then x, y, heading per point); $0852 counts the worms found
    // at each $97 init (it is never taken back down: only reset when it reaches 2 or more), $0856 numbers the blocks 0-2, $0850 the cracks ----
    private sealed class Block
    {
        public ushort Kind, Index;
        public readonly ushort[] X = new ushort[14], Y = new ushort[14], C = new ushort[14];
    }

    private const int BlockFirst = 0x0620, BlockSize = 0x60;
    private readonly Block[] _blocks = Enumerable.Range(0, 5).Select(_ => new Block()).ToArray();
    private ushort _counter0852, _counter0856;

    private Block? BlockOf(ushort head)
    {
        int k = (head - 4 - BlockFirst) / BlockSize;
        return k >= 0 && k < _blocks.Length ? _blocks[k] : null;
    }

    // $02:D5BC
    private void Init97(ScriptRecord record)
    {
        foreach (var b in _blocks) if (b.Kind == 0x37) _counter0852++;
        if ((short)_counter0852 >= 2) { _counter0852 = 0; return; }
        int s = _e.PoolB.Allocate();
        if (s < 0) return;
        var r = _e.PoolB.Slots[s];
        r.Kind = (ushort)record.Type;
        r.Mode = 0;
        r.Size = 0;
        r.Hit = 0;
        r.Vx = (ushort)(record.Argument >> 8 & 0xFF);
        r.X = (ushort)((record.Argument & 0xFF) << 8);
        r.Y = 0;
        r.C = 0xA0;
        r.A = 0;
        r.D = 0;
        r.E = (ushort)record.TriggerWord;
        if ((r.Vx & 0x80) == 0) return;
        r.D = _counter0850++;
        r.B = (ushort)(r.X >> 8 | r.X << 8);
        r.E = Fce4(record.TriggerWord, r);
    }

    // $02:D642: waits $A0 steps; then writes its BG1 tiles (not ported) and, when done, lets a worm out and dies
    private After Step97(int slot, ObjectRecord r)
    {
        _e.MoveWithScenery(r);   // $02:AEE9
        if (r.Y >= 0xF000) return After.Free;
        if (r.A == 0)
        {
            if (--r.C == 0) r.A++;
            return After.Keep;
        }
        if ((r.Vx & 0x80) == 0)
        {
            if ((_e.Clock & 7) != r.D) return After.Keep;
            int k = r.Vx != 0 ? r.D + 8 : r.D;
            int x = r.X + ((k & 1) == 0 ? 0xE000 : 0) & 0xFFFF;
            r.B = (ushort)(x >> 8 | x << 8);
            // the picture: the row from +16 + the table's offset ($04:FCE4 reads +10, set above), the stream by $1D:FDC4 + 2k ($02:F7EB)
            _e.DrawTileStream(_e.TileStreamWord(0xFDC4 + 2 * k), Fce4((short)(r.E + (short)_crackOffsets[2 * k]), r));
            r.D++;
            if (r.D != 8) return After.Keep;
        }
        else
        {
            if ((_e.Clock & 0x0F) != (r.D & 0x0F)) return After.Keep;
            _e.DrawTileStream(_e.TileStreamWord(0xFF38 + 2 * (r.Vx & 1)), r.E);   // $02:D707: at the word kept in +16
        }
        MakeWorm(r);
        return _e.Die(slot, r);
    }

    // $02:F37A: a $37 worm at the crack (below it by $2000 and $0C00 right when the crack has bit 7; else on it), with a free block for its trail
    private void MakeWorm(ObjectRecord p)
    {
        if ((short)_counter0852 >= 3) return;
        int s = _e.PoolB.Allocate();
        if (s < 0) return;
        var w = _e.PoolB.Slots[s];
        w.Kind = 0x37;
        w.Mode = 0x0C06;
        w.Size = (byte)_e.ScaleHitPoints(0x18);
        w.Hit = 0;
        w.Vy = 0;
        w.C = 0;
        w.E = 0;
        w.D = 0;
        w.B = 0;
        if ((p.Vx & 0x80) != 0)
        {
            w.Y = (ushort)(p.Y + 0x2000);
            w.X = (p.Vx & 1) == 0 ? p.X : (ushort)(p.X + 0x0C00);
        }
        else
        {
            w.X = p.X;
            w.Y = p.Y;
        }
        w.Vx = 0;
        int k = Array.FindIndex(_blocks, b => b.Kind == 0);   // $02:F448: the first block whose first word is 0
        // block 1 is $0680, where a craft $DE with argument byte 3 set keeps its parts list ($03:9421; StepDE): its first word, a part's
        // address until that part dies, takes the block (hard: frame 88,338; the list stays after the craft is gone)
        if (k == 1 && _parts.TryGetValue(0x0680, out var list) && list[0] != 0) k = Array.FindIndex(_blocks, 2, b => b.Kind == 0);
        if (k < 0) { w.Kind = 0; return; }
        w.A = (ushort)(BlockFirst + BlockSize * k + 4);
        var a = _blocks[k];
        a.Kind = 0x37;
        a.Index = _counter0856;
        if (++_counter0856 == 3) _counter0856 = 0;
        for (int i = 0; i < 14; i++) { a.X[i] = w.X; a.Y[i] = w.Y; a.C[i] = w.C; }
    }

    private static int Turn(int heading, int target, int rate)   // $02:BBA0
    {
        if (heading == target) return heading;
        return ((heading - target) & 0x80) != 0 ? heading + rate & 0xFF : heading - rate & 0xFF;
    }

    private static int Abs16(int d) { d &= 0xFFFF; return (d & 0x8000) != 0 ? -d & 0xFFFF : d; }

    // $02:F605: another worm within $1000 of this one (in both high bytes) turns this one away by 4 and flags the other; a flag on this one is just cleared
    private int Avoid(ObjectRecord r)
    {
        if ((r.D & 0x8000) != 0) { r.D = 0; return r.C; }
        int heading = r.C;
        for (int i = 0; i < _e.PoolB.Count; i++)
        {
            var o = _e.PoolB.Slots[i];
            if (o.Kind != 0x37 || o == r) continue;
            if (Abs16((o.X & 0xFF00) - (r.X & 0xFF00)) >= 0x1000 || Abs16((o.Y & 0xFF00) - (r.Y & 0xFF00)) >= 0x1000) continue;
            heading = (o.D & 0xFF) < r.C ? heading + 4 & 0xFF : heading - 4 & 0xFF;
            o.D |= 0x8000;
            return heading;
        }
        return heading;
    }

    // $02:F579: turns toward the ship by 2 a step (not while locked: +10 set, +16 counts 8 steps down), keeps off other worms, and moves by 1.25 of
    // the heading's x and 0.75 of its y; once near the ship, or after $100 steps, it locks its heading for 8 steps at a time
    private void Steer(ObjectRecord r)
    {
        bool turn = true;
        if (r.B != 0)
        {
            r.E--;
            if (r.E != 0) turn = false; else r.B = 0;
        }
        if (turn) r.C = (ushort)Turn(r.C & 0xFF, _e.AngleToShip(r) & 0xFF, 2);
        r.C = (ushort)Avoid(r);
        var (vx, vy) = _e.Tables.VelocityE129(r.C);   // $02:BBC7
        r.X = (ushort)(r.X + vx + ((short)vx >> 2));
        r.Y = (ushort)(r.Y + ((short)vy >> 1) + ((short)vy >> 2));
        bool lockIt = (short)(r.Vy - 0x100) >= 0
            || Abs16(r.X - _e.Ship.X) < 0x1000 && Abs16(r.Y - _e.Ship.Y) < 0x1000;
        if (lockIt) { r.B = 1; r.E = 8; }
    }

    // $02:F45F: the worm: steers, takes damage (destroyed: it breaks into the $56 pieces), keeps its trail (the head point every fourth step at
    // its block's phase, the others following), and is given up at the bottom or the sides
    private After Step37(int slot, ObjectRecord r)
    {
        r.Vy++;
        Steer(r);
        bool hit = r.Hit != 0;
        if (EnemySystem.TakeDamage(r))
        {
            var d = BlockOf(r.A);
            if (d != null) d.Kind = 0x56;
            r.Kind = 0x56;
            r.Mode = 0;
            r.B = 0;
            r.C = 0;
            _e.AddScore(0x0120);
            _e.Sounds.Add(0x23);
            return _e.Explode(r, 6);   // $02:BD1E
        }
        if (hit) _e.Sounds.Add(3);
        var a = BlockOf(r.A);
        if (r.Vy >= 0x0100 && (ushort)(r.X + 0x0800) >= 0xA000 || r.Y >= 0xD000)
        {
            if (a != null) a.Kind = 0;
            return After.Free;
        }
        if (a == null) return After.Keep;
        Draw(0xBD67 + (r.C + 8 & 0xF0) / 4, r);
        if ((_e.Clock & 3) == a.Index) { a.X[0] = r.X; a.Y[0] = r.Y; a.C[0] = r.C; }
        for (int i = 2; i <= 12; i += 2) Sprites?.DrawShip(0xBDA7 + (a.C[i] + 8 & 0xF0) / 4, a.X[i], a.Y[i]);   // $02:F4D9-$F516: the body, every second point of the trail
        r.D |= r.C;
        if ((_e.Clock & 3) != a.Index) return After.Keep;
        for (int i = 13; i >= 1; i--) { a.X[i] = a.X[i - 1]; a.Y[i] = a.Y[i - 1]; a.C[i] = a.C[i - 1]; }
        return After.Keep;
    }

    // $02:F6BE: the pieces of a destroyed worm fly off along their headings ($01:E529: x2 and the table's own double on y); one draw each step per
    // piece still on the screen (its picture); the record is given up when all 13 have left
    private After Step56(int slot, ObjectRecord r)
    {
        var a = BlockOf(r.A);
        if (a == null) return After.Keep;
        if (r.C == 13) { a.Kind = 0; return After.Free; }
        ushort sx = r.X, sy = r.Y;
        for (int i = 0; i < 13; i++)
        {
            if (a.C[i] == 0xFFFF) continue;
            var (vx, vy) = _e.VelocityBullet(a.C[i] & 0xFF);   // $02:BBEF
            a.X[i] = (ushort)(a.X[i] + (vx << 1));
            r.X = a.X[i];
            a.Y[i] = (ushort)(a.Y[i] + (vy << 1));
            r.Y = a.Y[i];
            if (r.Y >= 0xF000 || r.X >= 0x9000) { r.C++; a.C[i] = 0xFFFF; }
            Sprites?.DrawShip(0xBDA7 + (_e.Rng.Next() & 0x3C), a.X[i], a.Y[i]);   // $02:F718: a random picture of the body
        }
        r.X = sx;
        r.Y = sy;
        return After.Keep;
    }

    // ---- type $50 with its pool-A $06 and $24, $03:A224 / $03:A26C: a wall of flame that crosses the screen with the scenery. The script type makes no
    // pool-B record: it makes the pool-A $06 (its position is kept in +0A/+0C, the picture's in +06/+08; +10 = the variant, +0E the age). The $06 makes a
    // pool-A $24 beside it (kept in +12) and, for 88 steps, places that one on a spot that moves with its age (two draws a step) ----
    private void Init50(ScriptRecord record)
    {
        int s = _e.PoolA.Allocate();   // $02:AE71
        if (s < 0) return;
        var r = _e.PoolA.Slots[s];
        r.Kind = 6;
        r.Mode = 0;
        r.Size = 0;
        r.Hit = 0;
        r.Vy = (ushort)((record.Argument & 0xFF) << 8);
        int high = record.Argument >> 8 & 0xFF;
        r.Vx = (ushort)((high << 8) >> 1);
        r.B = (ushort)(high & 1);
        _e.Sounds.Add(r.B != 0 ? 0x29 : 0x2A);
        r.A = 0;
        r.C = 0;
    }

    // $01:ED35: which of the four spots the $24 takes at each eighth of the age (0: none), the second 11 for the variant; $01:ED4B: the spots (x, y)
    private static readonly byte[] Spot06 = [0, 1, 1, 1, 0, 0, 0, 2, 2, 2, 0, 0, 3, 3, 3, 0, 0, 0, 4, 4, 4, 0];
    private static readonly int[] SpotX06 = [0x1C00, 0xDC00, 0xEC00, 0x2C00];

    private After Step06(int slot, ObjectRecord r)
    {
        if (r.C == 0)
        {
            int s = _e.PoolA.Allocate();   // $02:AE71
            if (s >= 0)
            {
                r.C = (ushort)_e.PoolA.AddressOf(s);
                var c = _e.PoolA.Slots[s];
                c.Kind = 0x24;
                c.Mode = 0;
            }
        }
        r.Vx = (ushort)(r.Vx + _e.Offsets.ShiftX);
        r.Vy = (ushort)(r.Vy + _e.Offsets.ShiftY);
        if (r.Vy >= 0xE000) return End06(r);
        r.A++;
        if ((r.A & 0x78) == 0x58) return End06(r);
        int picture = (r.A & 0x78) >> 1;
        if (r.B != 0) picture += 0x2C;
        var child = ChildOf(r);
        if (child != null)
        {
            int v = Spot06[picture >> 2];
            if (v == 0)
            {
                child.Mode = 0;
                child.Size = 0;
                child.Hit = 0;
            }
            else
            {
                child.X = (ushort)((_e.Rng.Next() & 0x07FF) - 0x0400 + SpotX06[v - 1] + r.X);
                child.Y = (ushort)((_e.Rng.Next() & 0x03FF) - 0x0200 + 0xF000 + r.Y);
                child.Mode = 3;
            }
        }
        r.X = r.Vx;
        r.Y = r.Vy;
        Draw(0xA96F + picture, r);   // $02:AFC8: all the pieces
        return After.Keep;
    }

    private ObjectRecord? ChildOf(ObjectRecord r)
    {
        int offset = r.C - _e.PoolA.FirstAddress;
        return r.C != 0 && offset >= 0 && offset % ObjectPool.RecordSize == 0 && offset / ObjectPool.RecordSize < _e.PoolA.Count
            ? _e.PoolA.Slots[offset / ObjectPool.RecordSize]
            : null;
    }

    private After End06(ObjectRecord r)
    {
        if (ChildOf(r) is { } child) { child.Kind = 0; child.Mode = 0; }
        return After.Free;
    }

    // ---- type $E1 with its pool-A $42 and $41, $03:C99B / $03:CA2F: stage 3's gun pod ($DF, Stage3Types.StepDF) as stage 5 uses it: it takes the last
    // free pool-B record, comes in from above on a flame (a $42 that lasts $20 steps), and then wanders over the ground tiles 1-$11F of BG1
    // ($04:B70C reads the RAM tilemap): on any other tile it keeps the scenery's motion alone and stops to choose a new heading ----

    private void InitE1(ScriptRecord record)
    {
        int s = _e.PoolB.AllocateFromEnd();   // $03:FB14
        if (s < 0) return;
        var r = _e.PoolB.Slots[s];
        int low = record.Argument & 0xFF, high = record.Argument >> 8 & 0xFF;
        r.Kind = (ushort)record.Type;
        int v = ((2 * low - _e.ScrollPixels) & 0xFFFF) >> 1;
        r.X = (ushort)((v & 0xFF) << 8 | v >> 8);
        r.Vx = 0;
        r.A = 0;
        r.Y = (ushort)(high << 8);
        r.B = 1;
        r.D = (ushort)((high & 1) != 0 ? 1 : 0x100);
        r.Size = (byte)_e.ScaleHitPoints(0x10);
        r.Hit = 0;
        r.Vy = 0xFC80;   // stage 5 ($1E62 = 4): it rises into the picture, on a $42 flame
        int c = _e.SpawnBullet(0x42, r);   // $03:B203
        if (c >= 0)
        {
            var f = _e.PoolA.Slots[c];
            f.A = 0x20;
            f.Mode = 0;
        }
        r.E = 0xC147;
    }

    // $04:B70C: the BG1 tile number under the object (the RAM tilemap, 32 entries wide on this stage: the routine walks 64 entries a row of 8 lines, so
    // its second half is the next map row), by the scroll's halves $B8/$B9
    private int TileAt(ObjectRecord r)
    {
        if (_e.Ground == null) return 0;
        int row = ((r.Y >> 8) + _e.Offsets.GroundY & 0xFF) >> 3;
        int column = ((r.X >> 8) + _e.Offsets.GroundX & 0xFC) >> 2;
        row = row << 1 | column >> 5;
        column &= 31;
        return _e.Ground.EntryAt(column, row) & 0x03FF;
    }

    private After StepE1(int slot, ObjectRecord r)
    {
        if (r.A == 0)
        {
            _e.MoveWithVelocity(r, 0);   // $02:AF18
            if ((short)(r.Vy - 0x0200) < 0) { r.Vy = (ushort)(r.Vy + 0x20); Draw(r.E - 4 & 0xFFFF, r); }
            else
            {
                r.A += 2;
                r.Mode = 0x0C06;
                r.Vy = 0;
                r.B = 0x20;
                Draw(r.E, r);
            }
            r.D--;
            return After.Keep;
        }
        ushort x94 = (ushort)(r.X + _e.Offsets.ShiftX), y96 = (ushort)(r.Y + _e.Offsets.ShiftY);   // $03:CC38
        r.X = (ushort)(x94 + r.Vx);
        r.Y = (ushort)(y96 + r.Vy);
        int tile = TileAt(r);
        if (tile == 0 || tile >= 0x0120)   // $03:CC51: off the ground: the scenery's motion alone, and a new heading next step
        {
            r.X = x94;
            r.Y = y96;
            r.A = 2;
            r.B = 1;
        }
        bool hit = r.Hit != 0;
        if (EnemySystem.TakeDamage(r))
        {
            r.A = 0xFF;
            r.Vx = 0;
            r.Vy = 0;
            r.Mode = 0;
            return _e.Die(slot, r);
        }
        if (hit) _e.Sounds.Add(3);
        if (r.Y >= 0xD000) return After.Free;
        switch (r.A)
        {
            case 2:
                if (--r.B == 0)
                {
                    r.C = (ushort)((r.D & 0x8000) != 0 ? 0x80 : _e.Angle(r.X >> 8, r.Y >> 8, _aimEE68[7], _aimEE68[9]) + (_e.Rng.Next() & 0x3F) - 0x20);   // $03:CB13
                    (r.Vx, r.Vy) = _e.Tables.VelocityBBAE(r.C & 0xFF);   // $03:BDA7
                    r.A++;
                    r.B = 0x30;
                    goto case 3;
                }
                Draw(r.E + (r.B & 0x1C) + 0x10 & 0xFFFF, r);
                break;
            case 3:
                if (--r.B == 0)
                {
                    r.B = 0x20;
                    r.A--;
                    if ((r.D & 0x8000) == 0) FireE1(r);
                    r.Vx = 0;
                    r.Vy = 0;
                }
                Draw(r.E + (r.B & 0x0C) & 0xFFFF, r);
                break;
            default:
                if ((r.D & 0x8000) != 0) return _e.Explode(r, 1);   // $03:CA7C
                Draw(r.E + 0x3C & 0xFFFF, r);
                break;
        }
        r.D--;
        return After.Keep;
    }

    // $03:CB3E: a pool-A $41 aimed at the ship ($03:B56F), its speed along x doubled, sound $1E
    private void FireE1(ObjectRecord r)
    {
        int s = _e.SpawnBullet(0x41, r);
        if (s < 0) return;
        _e.Sounds.Add(0x1E);
        var b = _e.PoolA.Slots[s];
        b.Mode++;
        b.E = (ushort)_e.Angle(r.X >> 8, r.Y >> 8, _e.Ship.X >> 8, _e.Ship.Y >> 8);
        (b.Vx, b.Vy) = _e.Tables.VelocityBBAE(b.E & 0xFF);
        b.Vx = (ushort)(b.Vx << 1);
        b.A = 0;
    }

    // $03:CBD4: the pod's bullet: moves with its velocity, freed off screen
    private After Step41(int slot, ObjectRecord r)
    {
        _e.MoveWithVelocity(r, 0);
        if (r.Y >= 0xF000 || r.X >= 0x9000) return After.Free;
        Draw(0xC183 + ((r.E & 0x60) >> 3), r);
        return After.Keep;
    }

    // $03:CBFF: the flame: moves with the scenery for +0E steps
    private After Step42(int slot, ObjectRecord r)
    {
        _e.MoveWithScenery(r);
        if (--r.A == 0) return After.Free;
        Draw(0xC17B + ((r.A & 0x10) >> 2), r);
        return After.Keep;
    }
}
