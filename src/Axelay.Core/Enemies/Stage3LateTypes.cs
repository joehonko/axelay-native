using Axelay.Core.Objects;
using Axelay.Core.Stage;

namespace Axelay.Core.Enemies;

/// <summary>
/// Stage 3's types after the mid-boss (docs/stage3-findings.md section 13, M5 step 12h): $55 (the descending IRQ line and the
/// $DB pieces it drops), $54 with its $D5 child and pool-A $38 bullets, $D4. Record fields as in <see cref="Stage1Types"/>.
/// </summary>
public sealed class Stage3LateTypes
{
    private readonly EnemySystem _e;

    public Stage3LateTypes(EnemySystem enemies, bool bulletsOnly = false)
    {
        _e = enemies;
        if (bulletsOnly)
        {
            _e.RegisterBullet(0x38, Step38);   // stage 5 shares pool-A $38 ($02:D594) and the pod $D5 ($02:D459)
            _e.RegisterEnemy(0xD5, StepD5);
            return;
        }
        _e.RegisterInit(0x55, Init55);
        _e.RegisterEnemy(0x55, Step55);
        _e.RegisterInit(0x54, Init54);
        _e.RegisterEnemy(0x54, Step54);
        _e.RegisterEnemy(0xD5, StepD5);
        _e.RegisterBullet(0x38, Step38);
    }

    // ---- type $55, $05:EA17 / $05:EA38 ----

    // $05:EA17: a pool-B record (slot 0 when the pool is full), type from the script, no hitbox, X $4000, Y 0
    private void Init55(ScriptRecord record)
    {
        int s = _e.PoolB.Allocate();
        if (s < 0) s = 0;
        var r = _e.PoolB.Slots[s];
        r.Kind = (ushort)record.Type;
        r.Mode = 0;
        r.Size = 0;
        r.Hit = 0;
        r.Y = 0;
        r.X = 0x4000;
    }

    // $05:EA38: sinks by $40 a step (freed at $F000); the screen line of its Y ($01:E729, kept in +0E) at least 8 below the IRQ line
    // $0320 (32) sets $0602 (BG1's split); below Y $4000 it drops a $DB piece now and then (1 in 32 steps)
    private After Step55(int slot, ObjectRecord r)
    {
        r.Y += 0x40;
        if (r.Y >= 0xF000) return After.Free;
        r.A = (ushort)_e.Tables.Perspective[r.Y >> 8];
        const int Line = 32;   // $0320: the first IRQ's line (stage 3's palette request 9)
        int line = Math.Max(Line + 8, (int)r.A);
        _e.HScroll!.Quarter = (ushort)(line - Line);
        if (r.Y < 0x4000 || (_e.Rng.Next() & 0x1F) != 0) return After.Keep;
        int s = _e.PoolB.Allocate();
        if (s < 0) return After.Keep;
        var d = _e.PoolB.Slots[s];
        d.Kind = 0xDB;
        d.Mode = 0;
        d.Size = 2;
        d.Hit = 0;
        d.Y = r.Y;
        d.X = (ushort)((_e.Rng.Next() & 0x7F00) - 0x4000 + r.X);
        d.Vx = 0;
        d.Vy = 0x100;
        d.A = 3;
        d.B = 0x40;
        return After.Keep;
    }

    private SpriteList? Sprites => _e.Sprites;

    // ---- type $54, $02:D25E / $02:D32E (a pod that wobbles in, then drifts at an angle and fires) ----

    // $01:EB4C: the fire mask by difficulty
    private static readonly int[] FireMask = [0x7F, 0x3F, 0x1F, 0x0F];

    // $02:D25E: +16 = 1, no hitbox yet, X and Y from the argument (Y: its high byte with bit 0 cleared), +0A = $800 (the wobble),
    // +14 = $20 (steps before the wobble), +10 = the argument's high bit 0 (the drift's turn direction)
    private void Init54(ScriptRecord record)
    {
        int s = _e.PoolB.Allocate();
        if (s < 0) return;
        var r = _e.PoolB.Slots[s];
        r.Kind = 0x54;
        r.E = 1;
        r.Mode = 0;
        r.Size = 0;
        r.Hit = 0;
        int v = ((2 * (record.Argument & 0xFF) - _e.ScrollPixels) & 0xFFFF) >> 1;
        r.X = (ushort)((v & 0xFF) << 8 | v >> 8);
        r.Y = (ushort)((record.Argument >> 8 & 0xFE) << 8);
        r.A = 0;
        r.C = 0;
        r.Vx = 0x800;
        r.D = 0x20;
        r.B = (ushort)(record.Argument >> 8 & 1);
    }

    // $02:D32E: from state 1 on it fires by chance ($02:C327); state 0 wobbles on even steps (0 hit points yet), 1 arms it, 2 drifts
    private After Step54(int slot, ObjectRecord r)
    {
        if (r.A != 0 && (_e.Rng.Next() & FireMask[_e.Difficulty & 3]) == 0) _e.Fire(r);
        switch (r.A)
        {
            case 0: return Wobble(r);
            case 1:
                r.D = 0;
                r.A++;
                return Hold(slot, r);
            case 2: return Drift(slot, r);
            default: return After.Keep;
        }
    }

    // $02:D2AC
    private After Wobble(ObjectRecord r)
    {
        _e.MoveWithScenery(r);
        if (r.Y >= 0xF000) return After.Free;
        if ((_e.Clock & 1) != 0) return After.Keep;
        Sprites?.DrawShip(0xB407, r.X, r.Y);
        if (r.D != 0 && --r.D != 0) return After.Keep;
        ushort x = r.X;
        r.X = (ushort)(r.X + r.Vx + _e.Offsets.ShiftX);
        Sprites?.DrawShip(0xB407, r.X, r.Y);
        r.X = (ushort)(x - r.Vx + _e.Offsets.ShiftX);
        Sprites?.DrawShip(0xB407, r.X, r.Y);
        r.X = x;
        r.Vx -= 0x100;
        if (r.Vx != 0) return After.Keep;
        r.A++;
        r.Size = (byte)_e.ScaleHitPoints(0x10);
        r.Hit = 0;
        r.Mode = 0x0C06;
        return After.Keep;
    }

    // $02:D35E (state 1 body): moves with the scenery, damage, drawn
    private After Hold(int slot, ObjectRecord r)
    {
        _e.MoveWithScenery(r);
        if (r.Y >= 0xC400) return After.Free;
        if (EnemySystem.TakeDamage(r)) return _e.Die(slot, r);
        if (r.Hit != 0) { }
        Sprites?.DrawShip(0xB407, r.X, r.Y);
        return After.Keep;
    }

    // $02:D38F: drifts sideways by a quarter of the angle's x (the angle in +14 turns by 2 a step, the way +10 says)
    private After Drift(int slot, ObjectRecord r)
    {
        int vx = _e.Tables.VelocityBBAE(r.D & 0xFF).Vx;
        vx = (short)vx >> 1;
        vx = (short)vx >> 1;
        r.X = (ushort)(r.X + vx + _e.Offsets.ShiftX);
        r.Y = (ushort)(r.Y + _e.Offsets.ShiftY);
        if (r.Y >= 0xC400) return After.Free;
        bool hit = r.Hit != 0;
        if (EnemySystem.TakeDamage(r)) return _e.Die(slot, r);
        if (hit) _e.Sounds.Add(3);
        Sprites?.DrawShip(0xB407, r.X, r.Y);
        r.D = (ushort)(r.B != 0 ? r.D + 2 : r.D - 2);
        return After.Keep;
    }

    // ---- type $D5 ($02:D459, made by $D4) and pool A $38 ($02:D594) ----

    private After StepD5(int slot, ObjectRecord r)
    {
        switch (r.A)
        {
            case 0:
                r.Y = (ushort)(r.Y - 0x100 + _e.Offsets.ShiftY);
                if (r.Y >= 0xF000 || r.X >= 0x9000) return After.Free;
                if (EnemySystem.TakeDamage(r)) return _e.Die(slot, r);
                Sprites?.DrawShip(0xBDEB, r.X, r.Y);
                if (--r.B != 0) return After.Keep;
                r.A++;
                r.B = 0x20;
                return After.Keep;
            case 1:
                _e.MoveWithVelocity(r, 0);
                if (r.Y >= 0xF000 || r.X >= 0x9000) return After.Free;
                if (EnemySystem.TakeDamage(r)) return _e.Die(slot, r);
                Sprites?.DrawShip(0xBDEB, r.X, r.Y);
                r.C = (ushort)((r.E != 0 ? r.C - 2 : r.C + 2) & 0xFF);
                var (vx, vy) = _e.Tables.VelocityE129(r.C);   // $02:BBC7
                r.Vy = vy;
                r.Vx = (ushort)(vx << 1);
                if (--r.B != 0) return After.Keep;
                r.A++;
                r.B = 0x80;
                return After.Keep;
            default:
                _e.MoveWithScenery(r);
                if (r.Y >= 0xF000) return After.Free;
                if (EnemySystem.TakeDamage(r)) return _e.Die(slot, r);
                Sprites?.DrawShip(0xBDEF + (_e.Clock & 4), r.X, r.Y);
                if (--r.B != 0) return After.Keep;
                for (int n = 0; n < 8; n++)   // $02:D55D: eight bullets round it, at $20 steps of angle from $01:EB53
                {
                    int s = _e.PoolA.Allocate();
                    if (s < 0) continue;
                    var b = _e.PoolA.Slots[s];
                    b.Kind = 0x38;
                    b.Mode = 1;
                    b.X = r.X;
                    b.Y = r.Y;
                    b.C = (ushort)(n * 0x20);
                    (b.Vx, b.Vy) = _e.Tables.VelocityE129(n * 0x20);
                }
                _e.Sounds.Add(5);
                return _e.Explode(r, 3);   // $02:BD0B
        }
    }

    private After Step38(int slot, ObjectRecord r)
    {
        _e.MoveWithVelocity(r, 0);
        if (r.Y >= 0xF000 || r.X >= 0x9000) return After.Free;
        Sprites?.DrawLarge(0xBDF7 + (r.C >> 3), r.X, r.Y);
        return After.Keep;
    }
}
