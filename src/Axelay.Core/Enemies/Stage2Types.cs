using Axelay.Core.Objects;
using Axelay.Core.Stage;

namespace Axelay.Core.Enemies;

/// <summary>
/// Stage 2's enemy and bullet types (docs/stage2-findings.md section 12), ported one by one in order of appearance and checked by
/// the stage 2 replay (Stage2StageRunReplayTests). Side view ($5C = 0): drawn flat ($02:B143 and its kin), the explosions are
/// $11/$13/$15/$BB (<see cref="EnemySystem.UseSideView"/>). Record fields as in <see cref="Stage1Types"/>.
/// </summary>
public sealed class Stage2Types
{
    private readonly EnemySystem _e;
    private readonly IReadOnlyList<int> _children83, _frames17, _turns7B, _blocksA5, _beam81, _frames0F, _arm85, _moves7C;

    /// <param name="sharedOnly">Stage 6 (M5 step 12ai): only the types every side-view stage shares, the aimed bullet $01 and the debris $3A (stage 2's other pool-B types share numbers with stage 6's).</param>
    public Stage2Types(EnemySystem enemies, bool sharedOnly = false)
    {
        _e = enemies;
        if (sharedOnly)
        {
            _e.RegisterBullet(EnemySystem.AimedBulletSide, Step01);
            _e.RegisterBullet(0x3A, Step3A);
            _e.RegisterEnemy(0x45, Step45);   // stage 6: the smoke (M5 step 12ak)
            _e.RegisterEnemy(0xBB, StepBB);   // stage 6: the final boss's blasts (M5 step 12al2)
            _frames17 = _frames0F = _children83 = _turns7B = _blocksA5 = _beam81 = _arm85 = _moves7C = [];
            Boss = new Stage2Boss(enemies);
            return;
        }
        _e.RegisterInit(0x83, Init83);
        _e.RegisterEnemy(0x83, Step83);
        _e.RegisterEnemy(0x36, Step36);
        _e.RegisterInit(0x7D, Init7D);
        _e.RegisterEnemy(0x7D, Step7D);
        _e.RegisterEnemy(0xBB, StepBB);
        _e.RegisterInit(0x86, Init86);
        _e.RegisterEnemy(0x86, Step86);
        _e.RegisterInit(0x7A, Init7A);
        _e.RegisterEnemy(0x7A, Step7A);
        _e.RegisterInit(0x17, Init17);
        _e.RegisterEnemy(0x17, Step17);
        _frames17 = enemies.Data.Table("frames17");
        _e.RegisterBullet(EnemySystem.AimedBulletSide, Step01);
        _e.RegisterBullet(0x0C, Step0C);
        _e.RegisterBullet(0x0F, Step0F);
        _e.RegisterBullet(0x3A, Step3A);
        _frames0F = enemies.Data.Table("frames0F");
        _children83 = enemies.Data.Table("children83");
        _e.RegisterInit(0x7B, Init7B);
        _e.RegisterEnemy(0x7B, Step7B);
        _turns7B = enemies.Data.Table("turns7B");
        _e.RegisterInit(0xA5, InitA5);
        _e.RegisterEnemy(0xA5, StepA5);
        _blocksA5 = enemies.Data.Table("blocksA5");
        _e.RegisterInit(0x81, Init81);
        _e.RegisterEnemy(0x81, Step81);
        _beam81 = enemies.Data.Table("beam81");
        _e.RegisterInit(0x85, Init85);
        _e.RegisterEnemy(0x85, Step85);
        _arm85 = enemies.Data.Table("arm85");
        _e.RegisterInit(0x79, Init79);
        _e.RegisterEnemy(0x79, Step79);
        _e.RegisterInit(0x27, Init27);
        _e.RegisterEnemy(0x27, Step27);
        _e.RegisterInit(0x7C, Init7C);
        _e.RegisterEnemy(0x7C, Step7C);
        _moves7C = enemies.Data.Table("moves7C");
        _e.RegisterEnemy(0x45, Step45);
        _e.RegisterInit(0xA3, InitA3);
        _e.RegisterEnemy(0xA3, StepA3);
        _e.RegisterInit(0x75, Init75);
        _e.RegisterEnemy(0x75, Step75);
        Boss = new Stage2Boss(enemies);
    }

    /// <summary>The boss, type $71 (M5 step 8).</summary>
    public Stage2Boss Boss { get; }

    private SpriteList? Sprites => _e.Sprites;

    // ---- pool B ----

    // type $83, $03:C021: kind 4 (placement 5: from the right at vx -$C0, Y from the script), or with the argument's bit 15 kind
    // $0E (placement 1: X from the script) entering from the top (vy $140) or, with bit 14, from below (Y $E000, vy -$80), at vx
    // $10; it carries (argument high byte & 3) + 1 children ($36) in +12 (count) and +14 (as made)
    private void Init83(ScriptRecord record)
    {
        bool fromAbove = (record.Argument & 0x8000) != 0;
        int s = _e.CreateOfKind(fromAbove ? 0x0E : 0x04, record);
        if (s < 0) return;
        var r = _e.PoolB.Slots[s];
        if (fromAbove)
        {
            if ((record.Argument & 0x4000) != 0) { r.Y = 0xE000; r.Vy = 0xFF80; }
            else r.Vy = 0x0140;
            r.Vx = 0x0010;
        }
        r.C = r.D = (ushort)((record.Argument >> 8 & 3) + 1);
        r.A = 0;
    }

    // $03:C076: sound 3 when a hit leaves it alive; vy eases to 0 by 4 a step once past the middle (Y $6000 going down, $8000
    // going up); then vx rises by 3 a step, and once it is not negative a child drops off every 8 steps (vy stopped each time);
    // drawn $A34F with its children still aboard ($A363 at $01:EEF9's offsets)
    private After Step83(int slot, ObjectRecord r)
    {
        bool hit = r.Hit != 0;
        if (EnemySystem.TakeDamage(r)) return Die83(slot, r);
        if (hit) _e.Sounds.Add(3);
        _e.MoveWithVelocity(r, 1);   // $02:BC3F leaves the carry set unless it died ($00:9C0E keeps the flags)
        if (r.Y >= 0xF000 || r.X >= 0x9000) return After.Free;
        if (Ease83(r))
        {
            r.Vx += 3;
            if ((short)r.Vx >= 0 && r.C != 0 && (_e.Clock & 7) == 0)
            {
                int c = Spawn36(r);
                if (c >= 0)
                {
                    var child = _e.PoolB.Slots[c];
                    child.Mode = 0x080A;
                    child.Size = 2;
                    child.Hit = 0;
                    child.B = 0;
                    _e.Sounds.Add(0x36);
                }
                r.Vy = 0;
            }
        }
        Sprites?.DrawFlatAll(0xA34F, r.X, r.Y >> 8);
        if (r.C != 0)
        {
            for (int k = r.C; k > 0; k--)
            {
                int offset = _children83[k];
                ushort x = (ushort)(((r.X >> 8) + (offset & 0xFF) & 0xFF) << 8 | r.X & 0xFF);
                Sprites?.DrawFlatAll(0xA363, x, (r.Y >> 8) + (offset >> 8) & 0xFF);
            }
            _e.Scratch9A = 0;   // the loop counts $9A down
        }
        return After.Keep;
    }

    // true when vy is (or just became) 0 or crossed it: the vx and children part runs
    private static bool Ease83(ObjectRecord r)
    {
        if (r.Vy == 0) return true;
        if ((short)r.Vy < 0)
        {
            if (r.Y >= 0x8000) return false;
            r.Vy += 4;
            return (short)r.Vy >= 0;
        }
        if (r.Y < 0x6000) return false;
        r.Vy -= 4;
        return (short)r.Vy < 0;
    }

    // $03:C05F: destroyed, it lets go of the children still aboard (not hittable, +10 = $20 steps until they blow up), then dies
    private After Die83(int slot, ObjectRecord r)
    {
        while (r.C != 0)
        {
            int c = Spawn36(r);
            if (c < 0) break;
            _e.PoolB.Slots[c].B = 0x20;
        }
        return _e.Die(slot, r);
    }

    // $03:C1A3 with $03:B21A: a child ($36) at the carrier's offset for the count (+12, then counted down), hitbox word $EEF9 (0),
    // +0E = $FFFF, +10 = the count, the carrier's +14 and vx, vy = twice the offset's Y byte (sign-extended, from $9C << 1)
    private int Spawn36(ObjectRecord parent)
    {
        int s = _e.PoolB.Allocate();   // $02:AEAD
        if (s < 0) return -1;
        var n = _e.PoolB.Slots[s];
        int offset = _children83[parent.C];
        EnemySystem.PlaceAt(n, parent, offset);
        n.Kind = 0x36;
        n.Mode = (ushort)_children83[0];
        n.A = 0xFFFF;
        n.B = parent.C;
        parent.C--;
        n.D = parent.D;
        n.Vx = parent.Vx;
        int high = (offset << 1 & 0xFFFF) >> 8, sign = (offset & 0x8000) != 0 ? 0xFF00 : 0;
        n.Vy = (ushort)((sign | high) << 1);
        return s;
    }

    // type $36, $03:C142: let go (not hittable) it counts +10 down and blows up at 0; dropped (hittable) it speeds up to the left
    // (vx - 8 a step), and blows up when destroyed or on a wall ($04:B786); drawn $A363, with a flame ($A353.., $A35B..) from
    // +10 = $10 on while hittable
    private After Step36(int slot, ObjectRecord r)
    {
        if (r.Mode == 0)
        {
            if (--r.B == 0) return SmallBlast(r);   // $02:BCC4
        }
        else r.Vx += 0xFFF8;
        if (EnemySystem.TakeDamage(r)) return Blow36(slot, r);
        _e.MoveWithVelocity(r, 1);
        if (EnemySystem.OffSideScreen(r)) return After.Free;
        if (_e.SideGroundAt(r)) return Blow36(slot, r);
        Sprites?.DrawFlatAll(0xA363, r.X, r.Y >> 8);
        if (r.Mode != 0)
        {
            r.B++;
            if (r.B >= 0x10)
                Sprites?.DrawFlatAll(r.B < 0x1C ? 0xA353 + (r.B & 0x0C) : 0xA35B + (r.B & 4), r.X, r.Y >> 8);
        }
        return After.Keep;
    }

    // $03:C12C: with +14 below 3 (a carrier of one or two) a shockwave of radius $20, else a small blast; no score
    private After Blow36(int slot, ObjectRecord r) =>
        r.D < 3 ? _e.BecomeShockwave(slot, r, 0x20) : SmallBlast(r);

    // type $7D, $02:D888: its own init (not $03:B613): the script's type, X $8800 (past the right edge), Y = the argument's low
    // byte as the high byte ($02:D800), hitbox $0C06, 2 hit points (scaled), vx -($100 + a random byte), vy 0, state 0
    private void Init7D(ScriptRecord record)
    {
        int s = _e.PoolB.Allocate();   // $02:AEAD
        if (s < 0) return;
        var r = _e.PoolB.Slots[s];
        r.Kind = (ushort)record.Type;
        r.X = 0x8800;
        r.Y = (ushort)((record.Argument & 0xFF) << 8);
        r.Mode = 0x0C06;
        r.Size = (byte)_e.ScaleHitPoints(2);
        r.Hit = 0;
        r.Vx = (ushort)-((_e.Rng.Next() & 0xFF) + 0x100);
        r.Vy = 0;
        r.A = 0;
    }

    // $02:D8BD: flies in from the right slowing down (vx + 8 up to -$18), then sinks (vy $40) through frames $A2F7.., waits $10
    // steps (sound $1E), fires a stream of pool-A $0C (one every 4 counts, $A307..), waits $10 steps, turns away
    // ($A313..) and speeds off to the right (vx + $10). States in +0E, counter +10; drawn flat
    private After Step7D(int slot, ObjectRecord r)
    {
        _e.MoveWithVelocity(r, 0);   // the pool loop's type x 3 addition leaves no carry
        if (EnemySystem.OffSideScreen(r)) return After.Free;
        if (EnemySystem.TakeDamage(r)) return _e.Die(slot, r);
        int definition;
        switch (r.A)
        {
            case 0:
                r.Vx += 8;
                definition = 0xA2F3;
                if (r.Vx >= 0xFFE8) { r.A++; r.B = 0; r.Vy = 0x40; }
                break;
            case 1:
                r.B++;
                definition = 0xA2F7 + (r.B >> 1 & 0x0C);
                if (definition == 0xA303) { r.A++; r.B = 0x10; }
                break;
            case 2:
                definition = 0xA303;
                if (--r.B == 0) { r.A++; r.B = 0; _e.Sounds.Add(0x1E); }
                break;
            case 3:
                r.B++;
                definition = 0xA307 + (r.B & 0x0C);
                if (definition == 0xA313) { definition = 0xA303; r.A++; r.B = 0x10; r.Vx = 0x40; }
                if ((r.B & 3) == 0) Fire7D(r);
                break;
            case 4:
                definition = 0xA303;
                if (--r.B == 0) { r.A++; r.B = 0; }
                break;
            case 5:
                r.B++;
                definition = 0xA313 + (r.B >> 1 & 0x0C);
                if (definition == 0xA31F) { r.A++; r.B = 0x10; r.Vy = 0; }
                break;
            default:   // 6
                r.Vx += 0x10;
                definition = 0xA31F;
                break;
        }
        Sprites?.DrawFlatAll(definition, r.X, r.Y >> 8);
        return After.Keep;
    }

    // $02:D98D: a pool-A $0C at its place (hitbox word 1, 1 hit point), vx -$200
    private void Fire7D(ObjectRecord r)
    {
        int s = _e.PoolA.Allocate();   // $02:AE71
        if (s < 0) return;
        var b = _e.PoolA.Slots[s];
        b.Kind = 0x0C;
        b.Mode = 1;
        b.Size = 1;
        b.Hit = 0;
        b.X = r.X;
        b.Y = r.Y;
        b.Vx = 0xFE00;
        b.Vy = 0;
    }

    // type $BB, $02:C7D0: $7D's explosion (kind 9, 24 steps), frames $8CC9.. by the timer
    private After StepBB(int slot, ObjectRecord r)
    {
        _e.MoveWithScenery(r);
        if (EnemySystem.OffSideScreen(r) || --r.Vx == 0) return After.Free;
        Sprites?.DrawFlatAll(0x8CC9 + ((r.Vx & 3) << 2), r.X, r.Y >> 8);
        return After.Keep;
    }

    // type $86, $03:C4DD: kind $0B (placement 3: from the right edge, Y from the script), +0E = the script's word at +4 (the
    // argument's high byte and the next record's position low byte), heading +10 = $C0 (left), +12 = 1 (turns at once), vx -$80
    private void Init86(ScriptRecord record)
    {
        int s = _e.CreateOfKind(0x0B, record);
        if (s < 0) return;
        var r = _e.PoolB.Slots[s];
        r.A = (ushort)((record.Argument >> 8 & 0xFF) | (_e.Script!.FollowingTriggerWord & 0xFF) << 8);
        r.B = 0xC0;
        r.C = 1;
        r.Vx = 0xFF80;
        r.Vy = 0;
    }

    // $03:C4FE: a darting mine. Hittable, it rides on the scenery and may fire ($02:C2E9); every $20 steps it turns toward the
    // point (X high $40, Y high $70) of the fixed record $01:EE68 by at most $40 ($03:B56A, $02:BB12) and darts: not hittable, its
    // goal (+14/+16) runs ahead at the new velocity ($02:BBAE x 2) for $20 steps while it trails behind by the velocity shifted by
    // the clock's trailing zeros (+ 1, at least 4), both drawn; at the end it stands on the goal, hittable again ($140A)
    private After Step86(int slot, ObjectRecord r)
    {
        if (EnemySystem.TakeDamage(r)) return _e.Die(slot, r);
        if (r.Mode == 0)
        {
            int ox = r.Vx, oy = r.Vy;
            r.D += r.Vx;
            r.E += r.Vy;
            if (--r.C == 0)
            {
                r.Mode = 0x140A;
                r.C = 0x20;
                ox = oy = 0;
            }
            else
                for (int clock = _e.Clock | 8; ; clock >>= 1)
                {
                    ox <<= 1;
                    oy <<= 1;
                    if ((clock & 1) != 0) break;
                }
            r.X = (ushort)(r.D - ox);
            r.Y = (ushort)(r.E - oy);
            Sprites?.DrawFlatAll(0xA32B + (_e.Clock & 4), r.D, r.E >> 8);   // $03:C5CC on the goal (+0E as the record)
        }
        else
        {
            _e.MoveWithScenery(r);   // $02:AEE9
            if (r.Y >= 0xF000 || r.X >= 0x9000) return After.Free;
            _e.MaybeFire(r);
            if (--r.C == 0)
            {
                int turn = (sbyte)(_e.Angle(r.X >> 8, r.Y >> 8, 0x40, 0x70) - r.B);
                turn = Math.Clamp(turn, -0x40, 0x40);
                r.B = (ushort)(r.B & 0xFF00 | (r.B + turn) & 0xFF);
                var (vx, vy) = _e.Tables.VelocityBBAE(r.B & 0xFF);
                r.Vx = (ushort)(vx << 1);
                r.Vy = (ushort)(vy << 1);
                r.Mode = 0;
                r.C = 0x20;
                r.D = (ushort)((r.Vx << 3) + r.X);
                r.E = (ushort)((r.Vy << 3) + r.Y);
            }
        }
        Sprites?.DrawFlatAll(0xA32B + (_e.Clock & 4), r.X, r.Y >> 8);   // $03:C5CC
        return After.Keep;
    }

    // type $7A, $02:D9E9: its own init (the script's type, X $8800, Y from the argument, $02:D800): hit points 1, direction +12 =
    // argument bit 0, variant +14 = argument high byte & 3 (hitbox $2406, $1606 for 1, $1C06 for 2-3), state 0, first wait +10 =
    // twice the argument's high byte
    private void Init7A(ScriptRecord record)
    {
        int s = _e.PoolB.Allocate();   // $02:AEAD
        if (s < 0) return;
        var r = _e.PoolB.Slots[s];
        r.Kind = (ushort)record.Type;
        r.X = 0x8800;
        r.Y = (ushort)((record.Argument & 0xFF) << 8);
        r.Size = 1;
        r.Hit = 0;
        r.C = (ushort)(record.Argument & 1);
        r.D = (ushort)(record.Argument >> 8 & 3);
        r.A = 0;
        r.B = (ushort)((record.Argument >> 8 & 0xFF) << 1);
        r.Mode = r.D switch { 0 => 0x2406, 1 => 0x1606, _ => 0x1C06 };
    }

    // $02:DA39: a sliding gate, never destroyed (its damage is never taken): rides on the scenery; waits +10 steps, then for $7C
    // steps (sound $17) moves every other step $80 down (+12 = 1) or up, back the same way for $7C more ($1F at the end), and
    // waits $FFFF. Variant 1 jumps by $100 each move instead (Y ^ $100), 2-3 move half as far; drawn $A223/$A323 by the
    // direction
    private After Step7A(int slot, ObjectRecord r)
    {
        _e.MoveWithScenery(r);   // $02:AEE9
        if (EnemySystem.OffSideScreen(r)) return After.Free;
        switch (r.A)
        {
            case 1:
                if (--r.B == 0) { Next7A(r); break; }
                if ((r.B & 1) == 0) Slide7A(r, r.C != 0 ? 0x0080 : 0xFF80);
                break;
            case 2:
                if (--r.B == 0)
                {
                    r.A = 0;
                    r.B = 0xFFFF;
                    _e.Sounds.Add(0x1F);
                    break;
                }
                if ((r.B & 1) == 0) Slide7A(r, r.C == 0 ? 0x0080 : 0xFF80);
                break;
            default:
                if (--r.B == 0) Next7A(r);
                break;
        }
        int definition = (r.D == 0 ? 0xA223 : 0xA323) + ((r.C ^ 1) << 2);
        Sprites?.DrawFlatAll(definition, r.X, r.Y >> 8);
        return After.Keep;
    }

    // $02:DA58: the next state, $7C steps, sound $17
    private void Next7A(ObjectRecord r)
    {
        r.A++;
        r.B = 0x7C;
        _e.Sounds.Add(0x17);
    }

    // $02:DA7E: one move by the variant
    private static void Slide7A(ObjectRecord r, int dy)
    {
        if (r.D == 1) { r.Y ^= 0x0100; return; }
        if (r.D != 0) dy = (short)dy >> 1;
        r.Y = (ushort)(r.Y + dy);
    }

    // type $17, $02:DAEE: its own init ($02:D800 placement), hitbox $0C06, 4 hit points (scaled), +0E = the argument's high byte
    // bit 0 (mounted on the ceiling: the other frame set), not a child (+12 = 0)
    private void Init17(ScriptRecord record)
    {
        int s = _e.PoolB.Allocate();   // $02:AEAD
        if (s < 0) return;
        var r = _e.PoolB.Slots[s];
        r.Kind = (ushort)record.Type;
        r.X = 0x8800;
        r.Y = (ushort)((record.Argument & 0xFF) << 8);
        r.Mode = 0x0C06;
        r.Size = (byte)_e.ScaleHitPoints(4);
        r.Hit = 0;
        r.A = (ushort)(record.Argument >> 8 & 1);
        r.B = 0;
        r.C = 0;
    }

    // $02:DB1A: a gun turret. Alone it rides on the scenery; as a child (+12 = its parent's address, type $A5's) it sits at the
    // parent's place plus its velocity (+0A/+0C as an offset), freed past X $E000. Sound 3 when a hit leaves it alive; may fire
    // ($02:C2E9); drawn by the angle to the ship ($02:BAF4, 16 directions through $01:EB63) from $A2C7 or (+0E set) $A2A3, a
    // child's sprite one priority lower
    private After Step17(int slot, ObjectRecord r)
    {
        if (r.C != 0)
        {
            var parent = _e.PoolB.Slots[(r.C - _e.PoolB.FirstAddress) / ObjectPool.RecordSize];
            r.Y = (ushort)(parent.Y + r.Vy);
            r.X = (ushort)(parent.X + r.Vx);
            if (r.X >= 0xE000) return After.Free;
        }
        else
        {
            _e.MoveWithScenery(r);   // $02:AEE9
            if (EnemySystem.OffSideScreen(r)) return After.Free;
        }
        bool hit = r.Hit != 0;
        if (EnemySystem.TakeDamage(r)) return _e.Die(slot, r);
        if (hit) _e.Sounds.Add(3);
        _e.MaybeFire(r);
        int frame = _frames17[(_e.AngleToShipSide(r) + 8 & 0xF0) >> 4];
        Sprites?.DrawFirstFlat((r.A != 0 ? 0xA2A3 : 0xA2C7) + (frame << 2), r.X, r.Y);
        if (r.C != 0) Sprites?.LowerLastPriority();
        return After.Keep;
    }

    // type $7B, $02:DB9F: its own init: hitbox $0C06, 2 hit points (scaled), +14 = the argument (bit 0: from the left edge, X $F800
    // at vx $C0, else from the right, X $8800 at vx -$C0; bit 1: on the ceiling, Y $1D00, else on the floor, Y $C100), state 0
    // with a first walk of $20 + a random 0-$3F steps
    private void Init7B(ScriptRecord record)
    {
        int s = _e.PoolB.Allocate();   // $02:AEAD
        if (s < 0) return;
        var r = _e.PoolB.Slots[s];
        r.Kind = (ushort)record.Type;
        r.Mode = 0x0C06;
        r.Size = (byte)_e.ScaleHitPoints(2);
        r.Hit = 0;
        r.D = (ushort)record.Argument;
        bool fromLeft = (record.Argument & 1) != 0;
        r.X = fromLeft ? (ushort)0xF800 : (ushort)0x8800;
        r.Vx = fromLeft ? (ushort)0x00C0 : (ushort)0xFF40;
        r.Y = (record.Argument & 2) != 0 ? (ushort)0x1D00 : (ushort)0xC100;
        r.Vy = 0;
        r.A = 0;
        r.B = (ushort)((_e.Rng.Next() & 0x3F) + 0x20);
    }

    // $02:DC09: a walker with a gun, on the floor or (+14 bit 1) the ceiling. A player object near it (four records a step,
    // alternately the first and the last four) makes it jump ($21 steps, state 4). States in +0E: 0 walks (+10 steps, turning at
    // walls and edges), 1 raises the gun from the table's angle by its step (+12), 2 turns it toward the ship (or back down: walks
    // again), 3 holds $10 steps and fires at 8 ($02:C327), then turns back; 5 falls until it lands (records other code makes)
    private After Step7B(int slot, ObjectRecord r)
    {
        if (EnemySystem.OffSideScreen(r)) return After.Free;
        if (EnemySystem.TakeDamage(r)) return _e.Die(slot, r);
        if (r.A is not (4 or 5) && ShotNear7B(r)) { r.A = 4; r.C = 0x21; }
        bool ceiling = (r.D & 2) != 0;
        switch (r.A)
        {
            case 0: return Walk7B(r, ceiling);
            case 1:
                _e.MoveWithScenery(r);   // $02:AEE9
                r.B += r.C;
                if ((r.B + 0x40 & 0x7F) == 0) { r.C = (ushort)-r.C; r.A++; }
                break;
            case 2:
                _e.MoveWithScenery(r);
                if ((r.B & 0xFC) == (_e.AngleToShipSide(r) & 0xFC)) { r.A++; r.C = 0x10; break; }
                r.B += r.C;
                if ((r.B + 0x40 & 0x7F) == 0) { r.A = 0; r.B = (ushort)((_e.Rng.Next() & 0x3F) + 0x20); }
                break;
            case 3:
                _e.MoveWithScenery(r);
                if (--r.C == 0)
                {
                    r.B = (ushort)(((r.B + 0x40) ^ 0xFF) + 1 - 0x40);
                    r.C = (_e.Rng.Next() & 1) != 0 ? (ushort)4 : (ushort)0xFFFC;
                    r.A--;
                }
                else if (r.C == 8) _e.Fire(r);
                break;
            case 5: return Fall7B(r);
            default: return Jump7B(r, ceiling);
        }
        // $02:DDD1: the gun's frame by its angle from the vertical ((+10 + $40) as a signed byte, made positive, / $1A)
        int angle = (byte)(r.B + 0x40);
        if ((angle & 0x80) != 0) angle = -angle & 0xFF;
        Sprites?.DrawFirstFlat((ceiling ? 0xA26F : 0xA23B) + (angle / 0x1A << 2), r.X, r.Y);
        return After.Keep;
    }

    // $02:DC2E: a player object with a hitbox inside the box from (X high - $20, Y high - $0A), $20 wide and $14 high (8-bit
    // differences with the borrows the original leaves: the first record's X with the carry of the Y subtraction)
    private bool ShotNear7B(ObjectRecord r)
    {
        if (_e.Players is not { } players) return false;
        int left = (r.X >> 8) - 0x20 & 0xFF, top = (r.Y >> 8) - 0x0A;
        int carry = top >= 0 ? 1 : 0;
        top &= 0xFF;
        int first = (_e.Clock & 1) != 0 ? 0 : 24;
        for (int k = 0; k < 4; k++, carry = 0)
        {
            var p = players.Slots[first + k];
            if ((p.Mode & 0xFF) == 0) continue;
            if (((p.X >> 8) - left - (1 - carry) & 0xFF) >= 0x20) continue;
            if (((p.Y >> 8) - top - 1 & 0xFF) < 0x14) return true;
        }
        return false;
    }

    // $02:DE13: walks (+10 steps, then state 1 with the gun's angle and step from the table by +14), the Y low byte cleared;
    // turns at a wall 8 to either side or where the floor (ceiling) 8 below (above) ends
    private After Walk7B(ObjectRecord r, bool ceiling)
    {
        int carry = 0;
        if (--r.B == 0)
        {
            r.A++;
            carry = r.D >> 15;   // the ASL that makes the table index
            int index = r.D << 1 & 0xFFFF;
            // arguments $1001/$1003 (at 27,798) index past the table into work RAM ($0B75, $0B79), bytes not known: 0 (Hypothesis;
            // they leave the screen within 3 steps in the capture, long before their first walk ends)
            r.B = (ushort)(index < _turns7B.Count ? _turns7B[index] : 0);
            r.C = (ushort)(index < _turns7B.Count ? _turns7B[index + 1] : 0);
        }
        _e.MoveWithVelocity(r, carry);   // $02:AF18
        r.Y &= 0xFF00;
        if (_e.GroundBeside(r, 8) || _e.GroundBeside(r, 0xF8) || !_e.GroundAhead(r, ceiling ? 0xF8 : 8)) r.Vx = (ushort)-r.Vx;
        r.E++;
        Sprites?.DrawFirstFlat((ceiling ? 0xA283 : 0xA24F) + (r.E & 0x0C) + ((r.D & 1) << 4), r.X, r.Y);
        return After.Keep;
    }

    // $02:DCB2: the jump: +12 counts down from $21 (at 0 it walks again, $10 + a random 0-$3F steps), Y moves by (+12 - $10) x
    // $40 (away from the floor or ceiling first) plus vy, X with the scenery and $20 to the left, as one carry chain
    private After Jump7B(ObjectRecord r, bool ceiling)
    {
        if (--r.C == 0)
        {
            r.A = 0;
            r.B = (ushort)((_e.Rng.Next() & 0x3F) + 0x10);
        }
        int rise = r.C - 0x10 & 0xFFFF;
        if (!ceiling) rise = -rise & 0xFFFF;
        int carry = rise >> 10 & 1;   // the sixth ASL's carry
        int y = r.Y + (rise << 6 & 0xFFFF) + carry;
        y = (y & 0xFFFF) + r.Vy + (y >> 16);
        r.Y = (ushort)y;
        int x = r.X + _e.Offsets.ShiftX + (y >> 16);
        r.X = (ushort)((x & 0xFFFF) - 0x20 - (1 - (x >> 16)));
        r.E++;
        Sprites?.DrawFirstFlat((ceiling ? 0xA283 : 0xA24F) + ((r.E & 6) << 1) + ((r.D & 1) << 4), r.X, r.Y);
        return After.Keep;
    }

    // $02:DE99: falls $100 a step (X with the scenery and the carry 1 the dispatch left) until the floor 7 below; freed at Y $F000
    private After Fall7B(ObjectRecord r)
    {
        int x = r.X + _e.Offsets.ShiftX + 1;
        r.X = (ushort)x;
        r.Y = (ushort)(r.Y + 0x100 + (x >> 16));
        if (r.Y >= 0xF000) return After.Free;
        if (_e.GroundAhead(r, 7)) r.A = 0;
        r.E++;
        Sprites?.DrawFirstFlat(0xA24F + (r.E & 0x0C), r.X, r.Y);
        return After.Keep;
    }

    // type $A5, $03:C5DB: a sliding block of the mode-2 band (BG1's columns, not sprites). Kind 3 (placement 6), X $B000, and
    // by the argument's high byte & $7F an entry of $01:EF35: vy (0: as the record held it), hitbox, band value (+0A low byte)
    // and +16 = the hitbox's half width & $FC / 2 (the columns it covers). With the high byte's bit 7 it hangs on the last $A5
    // made ($0606): Y = its Y + the script's word at +2, its vy, and +0E's high byte $FF (it writes no band). +0E's low byte
    // counts the $A5 made on the stage ($0608). Then the entry's list of $17 turrets: kind 8, at the block's place plus the
    // word (X) and its bytes swapped (Y) as +0A/+0C, +0E = that Y offset's sign, +12 = the block's address
    private void InitA5(ScriptRecord record)
    {
        int s = _e.CreateOfKind(3, record);
        if (s < 0) return;
        var r = _e.PoolB.Slots[s];
        r.X = 0xB000;
        r.Vx = 0;
        r.A = 0;
        int high = record.Argument >> 8 & 0xFF;
        if ((high & 0x80) != 0)
        {
            var last = Record(_lastA5);
            r.Y = (ushort)((record.Type | (record.Argument & 0xFF) << 8) + last.Y);
            r.Vy = last.Vy;
            r.A = 0xFFFF;
        }
        _countA5 = (_countA5 + 1) & 0xFF;
        r.A = (ushort)(r.A & 0xFF00 | _countA5);
        int entry = (high & 0x7F) * 4;
        if (_blocksA5[entry] != 0) r.Vy = (ushort)_blocksA5[entry];
        r.Vx = (ushort)_blocksA5[entry + 3];
        r.Mode = (ushort)_blocksA5[entry + 1];
        r.E = (ushort)((r.Mode & 0xFC) >> 1);
        _lastA5 = _e.PoolB.AddressOf(s);
        for (int k = (_blocksA5[entry + 2] - BlocksA5Address) / 2; _blocksA5[k] != 0; k++)
        {
            int c = _e.CreateOfKind(8, record);   // $03:B613 kind 8: hitbox $0C06, 4 hit points, placement 7 (nothing)
            if (c < 0) break;
            var child = _e.PoolB.Slots[c];
            int offset = _blocksA5[k], swapped = (offset & 0xFF) << 8 | offset >> 8;
            child.Kind = 0x17;
            child.Vx = (ushort)offset;
            child.Vy = (ushort)swapped;
            child.A = (ushort)(swapped >> 15);
            child.B = 0;
            child.X = 0xE000;
            child.Y = 0;
            child.C = (ushort)_lastA5;
        }
    }

    private const int BlocksA5Address = 0xEF35;
    private int _countA5, _lastA5 = EnemySystem.PoolBFirst;   // $0608, $0606

    // $03:C67B: moves ($03:C67B), crushes what is inside it every 8 steps ($03:C6D0) and, unless it hangs on another block, writes
    // the band ($03:C71F); never hit, not drawn
    private After StepA5(int slot, ObjectRecord r)
    {
        if (MoveA5(r)) return After.Free;
        if (((r.A ^ _e.Clock) & 7) == 0) CrushA5(r);
        if ((r.A & 0x8000) == 0) BandA5(r);
        return After.Keep;
    }

    // $03:C71F: +16 words of the band table from the column under X (+ BG1's scroll & 7, in 4-pixel steps; X from $C000 on counts
    // as left of the screen) back by +16 bytes: $2000 | (the band value - Y high byte) & $FF, BG1's vertical scroll in those
    // columns. Words outside the table ($063E-$067F) land in other work RAM: not kept (Hypothesis: unused there)
    private void BandA5(ObjectRecord r)
    {
        int at = ((_e.ScrollPixels & 7) << 7) + r.X & 0xFC00;
        int column = at >= 0xC000 ? 0x8000 | (0xFF00 | at >> 8) >> 1 : at >> 9;
        int address = 0x063E + column - r.E & 0xFFFF;
        ushort value = (ushort)(0x2000 | ((r.Vx & 0xFF) - (r.Y >> 8) & 0xFF));
        int count = r.E;
        do
        {
            int index = (address - 0x063E) / 2;
            if (address >= 0x063E && index < _e.BandTable.Length) _e.BandTable[index] = value;
            address += 2;
        } while (--count != 0);
    }

    // type $A3, $03:C7A9: a crusher between two columns of blocks. Each column ($03:C7EF; X $8000, then $C000) is 7 blocks of kind
    // $10 from the script's word at +2 upward by $1000, each linked (+10) to the one below (the first to none), +12 = 0, +0C = 0,
    // +0E = 0, +14 = $1000 (its height). Then the head, kind 7: X $A000, Y $3800 above where a next block would be, vx $18 (the
    // band value), +0E = 1, +10/+12 = the two columns' top blocks, +14 = $4800, +16 = $10 (the band's columns)
    private void InitA3(ScriptRecord record)
    {
        int y = record.Type | (record.Argument & 0xFF) << 8;
        int top1 = ColumnA3(record, 0x8000, ref y);
        y = record.Type | (record.Argument & 0xFF) << 8;
        int top2 = ColumnA3(record, 0xC000, ref y);
        int s = _e.CreateOfKind(7, record);
        if (s < 0) return;
        var r = _e.PoolB.Slots[s];
        r.X = 0xA000;
        r.Y = (ushort)(y - 0x3800);
        r.Vx = 0x18;
        r.A = 1;
        r.B = (ushort)top2;
        r.C = (ushort)top1;
        r.Vy = 0;
        r.D = 0x4800;
        r.E = 0x10;
    }

    // $03:C7EF: one column of 7 blocks; returns the top one's address (0 if none was made), y left $1000 above it
    private int ColumnA3(ScriptRecord record, int x, ref int y)
    {
        int below = 0;
        for (int k = 0; k < 7; k++)
        {
            int s = _e.CreateOfKind(0x10, record);
            if (s < 0) break;
            var r = _e.PoolB.Slots[s];
            r.Y = (ushort)y;
            y = y - 0x1000 & 0xFFFF;
            r.X = (ushort)x;
            r.A = 0;
            r.B = (ushort)below;
            r.C = 0;
            r.Vy = 0;
            r.D = 0x1000;
            below = _e.PoolB.AddressOf(s);
        }
        return below;
    }

    // $03:C843. A block or head with no hit points left waits +16 steps, then dies ($02:BC56); one without a hitbox waits, then is
    // freed. A block right of X $8000 cannot be hurt (its damage byte cleared); a hit pushes it right by $20 (sound 3). Both fall
    // $70 a step (+0C = $70) onto the highest of what is below them (the blocks linked by +10/+12 less their own height +14,
    // skipping dead ones, or the floor: $D000 for a block, $C000 for the head), the head with sound $21 on landing. A block rides on
    // the scenery, loses its hitbox at X $E000 and is drawn $A2EF. The head crushes every 8 steps ($03:C6D0), rides on the scenery,
    // is freed at X $D000-$DFFF, paints the band tilemap when its Y crosses an $800 row and writes the band ($03:C71F, as $A5)
    private After StepA3(int slot, ObjectRecord r)
    {
        if (r.Size == 0 && r.Hit == 0) return --r.E != 0 ? After.Keep : _e.Die(slot, r);
        if (r.Mode == 0) return --r.E != 0 ? After.Keep : After.Free;
        if (r.A == 0)
        {
            if (r.X >= 0x8000) r.Hit = 0;
            else if (r.Hit != 0)
            {
                if (EnemySystem.TakeDamage(r)) { r.Mode = 0; r.Size = 0; r.E = 2; }
                r.X += 0x20;
                _e.Sounds.Add(3);
            }
        }
        int row = r.Y & 0xF800;
        int ground = BelowA3(r, ref r.B), other = BelowA3(r, ref r.C);
        if (other < ground) ground = other;
        if (r.Y < ground)
        {
            r.Vy = 0x70;
            r.Y += 0x70;
        }
        else if (r.Vy != 0)
        {
            if (r.A != 0) _e.Sounds.Add(0x21);
            r.Vy = 0;
        }
        if (r.A == 0)
        {
            r.X += _e.Offsets.ShiftX;
            if (r.X >= 0xE000) { r.Mode = 0; r.E = 2; }
            Sprites?.DrawFlatAll(0xA2EF, r.X, r.Y >> 8);
            return After.Keep;
        }
        if ((_e.Clock & 7) == 0) CrushA5(r);
        r.X += _e.Offsets.ShiftX;
        if ((ushort)(r.X - 0xD000) < 0x1000) return After.Free;
        if ((r.Y & 0xF800) != row) ShaftA3(r);
        BandA5(r);
        return After.Keep;
    }

    // $03:C975: the top of what is below along a link (dead blocks are unlinked on the way), less the record's own height +14
    private int BelowA3(ObjectRecord r, ref ushort link)
    {
        while (link != 0)
        {
            var below = Record(link);
            if (below.Size != 0 || below.Hit != 0) return (ushort)(below.Y - r.D);
            link = below.B;
        }
        return (ushort)(((r.A & 1) != 0 ? 0xC000 : 0xD000) - r.D);
    }

    // $03:C906: the head's shaft, a row of 16 band tilemap entries (VRAM $3800, $04:B817 for the address: the row $2800 - Y, the
    // column at X - $2000 with BG1's scroll) of tiles $0DCC.. 4 wide, by the tile row
    private void ShaftA3(ObjectRecord r)
    {
        int tileRow = (0x28 - (r.Y >> 8 & 0xF8) & 0xFF) + _e.ScrollPosition & 0xFF;
        int v = (((r.X - 0x2000) & 0xFFFF) >> 7) + _e.ScrollPixels;
        int address = 0x3800 + ((v >> 8 & 1) << 10) + ((v & 0xFF) >> 3) + (tileRow << 2) & 0xFFFF;
        int first = 0x0DCC + (((address + 0x60) & 0x60) >> 1);
        for (int i = 0; i < 16; i++) _e.BandTileWrites.Add((address + i & 0xFFFF, (ushort)(first + (i & 3))));
    }

    // type $75, $03:D528: scenery, from the last free record ($02:AE61): X $8000, Y = the argument's low byte << 8, +0E = its
    // picture ($9F7B + 4 x the argument's high byte; 3: $EFC9). Nothing else is written (no hitbox once a freed record held none)
    private void Init75(ScriptRecord record)
    {
        int s = _e.PoolB.AllocateFromEnd();
        if (s < 0) return;
        var r = _e.PoolB.Slots[s];
        r.Kind = (ushort)record.Type;
        r.Y = (ushort)((record.Argument & 0xFF) << 8);
        r.X = 0x8000;
        int high = record.Argument >> 8 & 0xFF;
        r.A = (ushort)(high == 3 ? 0xEFC9 : 0x9F7B + 4 * high);
    }

    // $03:D568: rides on the scenery ($02:AEE9), freed at X $C000-$EFFF, drawn +0E (flat, $02:B143). (+0E = 0 would draw $EFC9's
    // pieces through $02:B2B2; the init never leaves 0 there)
    private After Step75(int slot, ObjectRecord r)
    {
        _e.MoveWithScenery(r);
        if (r.X >= 0xC000 && r.X < 0xF000) return After.Free;
        Sprites?.DrawFlatAll(r.A, r.X, r.Y >> 8);
        return After.Keep;
    }

    // type $81, $03:BDB8: kind $0F (placement 3), +16 = the argument's high byte bit 0 (vx -$80, else -$20), vy $100 toward the
    // middle (up from below Y $8000), +10 = the argument's high byte (steps until its beam), +12 = 1, no beam yet (+14 = 0)
    private void Init81(ScriptRecord record)
    {
        int s = _e.CreateOfKind(0x0F, record);
        if (s < 0) return;
        var r = _e.PoolB.Slots[s];
        int high = record.Argument >> 8 & 0xFF;
        r.E = (ushort)(high & 1);
        r.Vx = (high & 1) != 0 ? (ushort)0xFF80 : (ushort)0xFFE0;
        r.Vy = ((0x8000 - r.Y) & 0x8000) != 0 ? (ushort)0xFF00 : (ushort)0x0100;
        r.A = 0;
        r.B = (ushort)high;
        r.C = 1;
        r.D = 0;
    }

    // $03:BE36: an emitter that rides on the scenery until +10 runs out, then sends out its beam (a second $81 record, +0E bit 15:
    // <see cref="Beam81"/>) at its own velocity. Once the beam stands (its vy 0) the emitter is hittable (sound 3 when a hit leaves
    // it alive), moves at its velocity between the beam's ends (+08 and +12 of the beam), and after +10 more steps fires one
    // pool-A $0F at the ship. Drawn $A2EB (flat)
    private After Step81(int slot, ObjectRecord r)
    {
        if ((r.A & 0x8000) != 0) return Beam81(r);
        if (r.D == 0)
        {
            if (--r.B == 0)
            {
                SendBeam81(r);
                r.B = 0x20;
            }
            _e.MoveWithScenery(r);   // $02:AEE9
        }
        else if (Record(r.D) is var beam && beam.Vy != 0) _e.MoveWithScenery(r);
        else
        {
            bool hit = r.Hit != 0;
            if (EnemySystem.TakeDamage(r)) return Die81(slot, r, beam);
            if (hit) _e.Sounds.Add(3);
            _e.MoveWithVelocity(r, 1);   // $02:BC3F leaves the carry set while it lives
            if (--r.B == 0)
            {
                r.A = (ushort)((_e.Rng.Next() & 0x3F) + 0x20);
                Fire0F(r);
            }
            if (r.Y < beam.Y || r.Y >= beam.C) Reverse81(r, r);
        }
        if (EnemySystem.OffSideScreen(r)) return After.Free;
        Sprites?.DrawFlatAll(0xA2EB, r.X, r.Y >> 8);
        return After.Keep;
    }

    // the record at a work-RAM address (pool A or B; anything else, never seen in the capture, reads as an empty record)
    private ObjectRecord Record(int address)
    {
        foreach (var pool in new[] { _e.PoolB, _e.PoolA })
        {
            int k = (address - pool.FirstAddress) / ObjectPool.RecordSize;
            if (address >= pool.FirstAddress && k < pool.Count) return pool.Slots[k];
        }
        return new ObjectRecord();
    }

    // $03:BDFD with $03:B21A: the beam, a record of its type at its place (the offset word +12 of $01:EEF5, hitbox word 0) with its
    // velocity: +10 = 8 segments, +14/+16 = 0 (the segment's step, grown by the velocity), +0E = $8000 | its frame (x 8 by +16 bit
    // 0, x 4 when vx and vy differ in sign); the emitter's +14 = the beam's address
    private void SendBeam81(ObjectRecord r)
    {
        int s = _e.PoolB.Allocate();   // $02:AEAD
        if (s < 0) return;
        var n = _e.PoolB.Slots[s];
        EnemySystem.PlaceAt(n, r, _beam81[r.C]);
        n.Kind = r.Kind;
        n.Mode = (ushort)_beam81[0];
        r.C--;
        n.Vx = r.Vx;
        n.Vy = r.Vy;
        n.B = 8;
        n.D = 0;
        n.E = 0;
        r.D = (ushort)_e.PoolB.AddressOf(s);
        int differ = ((n.Vx ^ n.Vy) & 0x8000) != 0 ? 1 : 0;
        n.A = (ushort)(0x8000 | ((r.E & 1) << 1 | differ) << 2);
    }

    // $03:BFB8: the other record's velocity becomes this one's turned around
    private static void Reverse81(ObjectRecord r, ObjectRecord other)
    {
        other.Vx = (ushort)-r.Vx;
        other.Vy = (ushort)-r.Vy;
    }

    // $03:BECA: destroyed: a small blast at its place ($03:D612, type $11 + $5C, timer $14), and it becomes a second beam that
    // runs back from the far end (the beam's +0E, X = the beam's + 8 x its step, Y = its +12, the step turned around), both
    // beams 4 segments, not hittable, moving away from each other; then the death ($02:BC56; no explosion of its own)
    private After Die81(int slot, ObjectRecord r, ObjectRecord beam)
    {
        int s = _e.PoolB.Allocate();   // $02:AEAD
        if (s >= 0)
        {
            var b = _e.PoolB.Slots[s];
            b.Kind = (ushort)(0x11 + (_e.SideView ? 0 : 1));
            b.Mode = 0;
            b.Vx = 0x14;
            b.X = r.X;
            b.Y = r.Y;
        }
        r.A = beam.A;
        r.X = (ushort)((beam.D << 3) + beam.X);
        r.Y = beam.C;
        r.D = (ushort)-beam.D;
        r.E = (ushort)-beam.E;
        if ((r.Vy & 0x8000) != 0) Reverse81(r, r);
        Reverse81(r, beam);
        r.B = beam.B = 4;
        r.Mode = beam.Mode = 0;
        return _e.Die(slot, r);
    }

    // $03:BF18: a beam: while it moves (vy not 0) its segment step (+14/+16) grows by the velocity; it rides on the scenery and
    // is freed past the side bounds or while the step's Y is below $80 either way. +10 segments are drawn ($A377 + +0E's low
    // byte, first piece flat), each one step further; where the last one reaches a ground tile ($04:B786) the beam stands (a
    // beam already not hittable is freed instead): +12 = the far end's Y; reaching up, the record moves to the far end and the
    // step turns around (+12 = the old Y); reaching down +12 = the far end's Y
    private After Beam81(ObjectRecord r)
    {
        if (r.Vy != 0)
        {
            r.E += r.Vy;
            r.D += r.Vx;
        }
        _e.MoveWithScenery(r);   // $02:AEE9
        if (EnemySystem.OffSideScreen(r)) return After.Free;
        int length = (r.E & 0x8000) != 0 ? -r.E & 0xFFFF : r.E;
        if (length < 0x80) return After.Free;
        _end81.X = r.X;
        _end81.Y = r.Y;
        int count = r.B == 0 ? 0x10000 : r.B;
        do
        {
            _end81.X += r.D;
            _end81.Y += r.E;
            Sprites?.DrawFirstFlat((r.A & 0xFF) + 0xA377, _end81.X, _end81.Y);
        } while (--count != 0);
        if (!_e.SideGroundAt(_end81)) return After.Keep;
        if (r.Mode == 0) return After.Free;
        r.Vx = r.Vy = 0;
        if (_end81.Y >= r.Y) r.C = _end81.Y;   // BCS $BFB2 skips the TYA: the far end's Y
        else
        {
            r.C = r.Y;
            r.Y = _end81.Y;
            r.X = _end81.X;
            r.D = (ushort)-r.D;
            r.E = (ushort)-r.E;
        }
        return After.Keep;
    }

    private readonly ObjectRecord _end81 = new();   // the direct-page record $8C

    // $03:B203 with $03:B56F: a pool-A $0F at the emitter's place (+02 one more than the slot held), aimed at the ship ($02:BB12,
    // velocity $02:BBAE), +14 = $8000, +16 = its frame list $EF19
    private void Fire0F(ObjectRecord r)
    {
        int s = _e.PoolA.Allocate();   // $02:AE71
        if (s < 0) return;
        var b = _e.PoolA.Slots[s];
        b.Kind = 0x0F;
        b.X = r.X;
        b.Y = r.Y;
        b.Mode++;
        var (vx, vy) = _e.Tables.VelocityBBAE(_e.Angle(b.X >> 8, b.Y >> 8, _e.Ship.X >> 8, _e.Ship.Y >> 8));
        b.Vx = vx;
        b.Vy = vy;
        b.D = 0x8000;
        b.E = 0xEF19;
    }

    // type $85, $03:C1CC: kind 5 (placement 4, aimed: its velocity is overwritten), X $8F00 (past the right edge), still, +10 =
    // +14 = the argument's high byte (+10: steps to the first tentacle, +14: its sway's phase), +12 = 4 tentacles to make
    private void Init85(ScriptRecord record)
    {
        int s = _e.CreateOfKind(5, record);
        if (s < 0) return;
        var r = _e.PoolB.Slots[s];
        r.A = 0;
        r.B = r.D = (ushort)(record.Argument >> 8 & 0xFF);
        r.C = 4;
        r.X = 0x8F00;
        r.Vx = r.Vy = 0;
    }

    // $03:C389: the head of a tentacled creature (+0E bit 15: a tentacle, <see cref="Tentacle85"/>). Hittable (sound 3 when a hit
    // leaves it alive); every 4 steps vy = $01:E129's sine of +14 / 4 (+14 counts up), it moves at its velocity; at X $C000-$CFFF
    // it stops being hittable and is freed $20 steps later. While tentacles are left to make, every +10 steps the next one grows
    // out at its offset ($01:EF03) with a small blast ($03:D612), the ones still to come drawn at their offsets; after the last,
    // vy 0 and +10 = $40. Drawn $A337 (flat)
    private After Step85(int slot, ObjectRecord r)
    {
        if ((r.A & 0x8000) != 0) return Tentacle85(slot, r);
        if (r.Mode == 0) return --r.B == 0 ? After.Free : After.Keep;   // $03:C376
        bool hit = r.Hit != 0;
        if (EnemySystem.TakeDamage(r)) { r.Size = 0; return _e.Die(slot, r); }   // $03:C370
        if (hit) _e.Sounds.Add(3);
        r.D++;
        int carry = 1;   // $02:BC3F's carry while it lives
        if ((r.D & 3) == 0)
        {
            short sine = (short)_e.Tables.SineE129[r.D & 0xFF];
            carry = sine >> 1 & 1;   // the second ROR's carry
            r.Vy = (ushort)(sine >> 2);
        }
        _e.MoveWithVelocity(r, carry);
        if ((ushort)(r.X - 0xC000) < 0x1000) { r.Mode = 0; r.B = 0x20; return After.Keep; }   // $03:C37E
        Sprites?.DrawFlatAll(0xA337, r.X, r.Y >> 8);
        if (r.C == 0) return After.Keep;
        if (--r.B == 0)
        {
            GrowTentacle85(r);
            if (r.C == 0)
            {
                r.Vy = 0;
                r.B = 0x40;
                return After.Keep;
            }
            r.B = 8;
        }
        // $03:C3D9: the tentacles still to come, at their offsets (the scratch record $8C)
        for (int count = r.C; count > 0; count--)
        {
            EnemySystem.PlaceAt(_end81, r, Arm85Word(2 * count));
            Sprites?.DrawFlatAll(Arm85Word(8 + 2 * count), _end81.X, _end81.Y >> 8);
        }
        return After.Keep;
    }

    // a word of the table $01:EF03 (bytes): the hitbox (0), the tentacles' offsets from the head by count (2 x count), their tips'
    // frames ($EF0B + 2 x count)
    private int Arm85Word(int at) => _arm85[at] | _arm85[at + 1] << 8;

    // $03:C402 with $03:B21A: a tentacle record of the head's type at its offset, hitbox $140A, +10 = the count it was made for,
    // vx = (the byte at $EF14 + count) x $100 + 1 (high byte: its first angle, low byte: its length step), +0E = $FF00 (state 0),
    // $40 hit points, +12 = $28, +14 = the head's address, +16 = 8 (steps left when the head is gone); a small blast there
    private void GrowTentacle85(ObjectRecord r)
    {
        int s = _e.PoolB.Allocate();   // $02:AEAD
        if (s < 0) return;
        var n = _e.PoolB.Slots[s];
        EnemySystem.PlaceAt(n, r, Arm85Word(2 * r.C));
        n.Kind = r.Kind;
        n.Mode = (ushort)Arm85Word(0);
        n.B = r.C;
        r.C--;
        n.Vx = (ushort)(_arm85[0x11 + n.B] << 8 | 1);
        n.A = 0xFF00;
        n.Size = 0x40;
        n.Hit = 0;
        n.C = 0x28;
        n.D = (ushort)HeadAddress(r);
        n.E = 8;
        BlastAt(n);
    }

    private int HeadAddress(ObjectRecord r) => _e.PoolB.AddressOf(Array.IndexOf(_e.PoolB.Slots, r));

    // $03:D612: a small blast ($11 + $5C, timer $14) in a new pool-B record at the record's place
    private void BlastAt(ObjectRecord at)
    {
        int s = _e.PoolB.Allocate();   // $02:AEAD
        if (s < 0) return;
        var b = _e.PoolB.Slots[s];
        b.Kind = (ushort)(0x11 + (_e.SideView ? 0 : 1));
        b.Mode = 0;
        b.Vx = 0x14;
        b.X = at.X;
        b.Y = at.Y;
    }

    // $03:C218: a tentacle: 8 segments from its place on the head, each turned by +0C x 2 more than the last from the first angle
    // (+0A high byte) and +0A low byte long ($02:BAA4 sines through the multiplier, $03:C1F3), the record itself at the tip.
    // States (+0E low byte; ground under the tip moves on one): 0 aims the sway at the ship (vy 0 or -1 by the side, +12 low byte
    // $20), 1 grows (+0A low byte up to $7F), 2 sways and may fire ($02:C2E9) until hit, 3 shrinks to 0 and starts again; vy eases
    // by $0C a step within $400. With the head gone it is not hittable and loses a segment every other step (+16) with blasts.
    // Hittable: 2 hit points' worth per hit as any (sound 3); destroyed, or at 0 hit points, it ends in a small blast (sound 6)
    private After Tentacle85(int slot, ObjectRecord r)
    {
        bool hitNow = false;
        int left = 0;   // $98
        if (r.Size == 0 && r.Hit == 0) return BlastSound6(r);
        if (r.Hit != 0)
        {
            if (EnemySystem.TakeDamage(r)) { r.Mode = 0; r.Size = 0; left = 1; }
            hitNow = true;
            _e.Sounds.Add(3);
        }
        if (_e.SideGroundAt(r)) r.A++;
        switch (r.A & 0xFF)
        {
            case 0:
                r.C = (ushort)(r.C & 0xFF00 | 0x20);
                int toShip = _e.Angle(r.X >> 8, r.Y >> 8, _e.Ship.X >> 8, _e.Ship.Y >> 8) - (r.Vx >> 8);
                r.Vy = (toShip & 0x80) != 0 ? (ushort)0xFFFF : (ushort)0;
                r.A = (ushort)(r.A & 0xFF00 | (r.A + 1) & 0xFF);
                break;
            case 1:
                r.Vx = (ushort)(r.Vx & 0xFF00 | (r.Vx + 1) & 0xFF);
                if ((r.Vx & 0x80) != 0) { r.Vx = (ushort)(r.Vx & 0xFF00 | (r.Vx - 1) & 0xFF); r.A = (ushort)(r.A & 0xFF00 | (r.A + 1) & 0xFF); }
                break;
            case 2:
                if (hitNow) r.A = (ushort)(r.A & 0xFF00 | (r.A + 1) & 0xFF);
                _e.MaybeFire(r);
                break;
            default:
                r.Vx = (ushort)(r.Vx & 0xFF00 | (r.Vx - 1) & 0xFF);
                if ((r.Vx & 0x80) != 0) { r.Vx &= 0xFF00; r.A &= 0xFF00; }
                break;
        }
        r.Vy = EaseVy85(r.Vy);
        var head = Record(r.D);
        int stepsLeft = 0;   // $96
        if (head.Size == 0 && head.Hit == 0)
        {
            r.Mode = 0;
            if ((_e.Clock & 1) == 0 && --r.E == 0) return BlastSound6(r);
            stepsLeft = 8 - r.E;
            left = 1;
        }
        else if (head.Mode == 0) return After.Free;   // $03:C214
        EnemySystem.PlaceAt(r, head, Arm85Word(2 * r.B));
        int angle = r.Vx & 0xFF00, turn = r.Vy << 1 & 0xFFFF;   // $9C, $9A
        for (int segment = 8; segment > 0; segment--)
        {
            bool draw = true;
            if (--left == 0)
            {
                if (r.Mode == 0)
                {
                    left++;
                    if (r.Size == 0 && r.Hit == 0) BlastAt(r);
                    else if (--stepsLeft == 0) { if ((_e.Clock & 1) == 0) BlastAt(r); }
                    else if (stepsLeft > 0) draw = false;
                }
            }
            if (draw) Sprites?.DrawFlatAll(0xA33B, r.X, r.Y >> 8);
            int dx = EnemySystem.Multiply((ushort)_e.Tables.SineE329[angle >> 8], r.Vx & 0xFF) << 2 & 0xFFFF;
            r.X = (ushort)(r.X + ((short)dx >> 1));
            int dy = EnemySystem.Multiply((ushort)_e.Tables.SineE329[(angle >> 8) + 0xC0 & 0xFF], r.Vx & 0xFF) << 2;
            r.Y = (ushort)(r.Y + dy);
            angle = angle + turn & 0xFFFF;
        }
        if (r.Y >= 0xF000) r.A++;
        Sprites?.DrawFlatAll(Arm85Word(8 + 2 * r.B), r.X, r.Y >> 8);
        return After.Keep;
    }

    // $03:C209: sound 6 and a small blast in place ($02:BCC4)
    private After BlastSound6(ObjectRecord r)
    {
        _e.Sounds.Add(6);
        return SmallBlast(r);
    }

    // $03:C284: vy grows away from 0 by $0C (computed on vy x 2 with $18); past $400 either way its sign bit flips instead
    private static ushort EaseVy85(ushort vy)
    {
        int sign = vy >> 15, doubled = vy << 1 & 0xFFFF;
        if (sign == 0)
        {
            int t = doubled + 0x18 & 0xFFFF;
            if ((t & 0x8000) == 0 && t >= 0x800) return (ushort)(vy ^ 0x8000);
            return (ushort)(t >> 1);
        }
        int u = doubled - 0x18 & 0xFFFF;
        if ((u & 0x8000) != 0 && u < 0xF800) return (ushort)(vy ^ 0x8000);
        return (ushort)(0x8000 | u >> 1);
    }

    // type $79, $02:D817: the planet band's controller (no hitbox, not drawn; with the pool full it takes record 0): +0E = the
    // argument (the stage position where the band ends). It sets request $0B (the band's IRQs), BG1's scroll in the band ($0602 =
    // $1E20, $0604 = $1E22), the rows the BG1 fetch keeps ($0830/$0832 = $200/$C00: the band's picture stays) and colour 0
    private void Init79(ScriptRecord record)
    {
        int s = _e.PoolB.Allocate();   // $02:AEAD
        var r = _e.PoolB.Slots[s < 0 ? 0 : s];
        r.Kind = (ushort)record.Type;
        r.Mode = 0;
        r.Size = 0;
        r.Hit = 0;
        r.A = (ushort)record.Argument;
        if (_e.SideGround is { } ground) (ground.ProtectFrom, ground.ProtectTo) = (0x200, 0xC00);
        _e.Script!.PaletteRequest = SideViewPicture.PlanetRequest;
        if (_e.Picture is { } picture)
        {
            picture.SplitWord = _e.ScrollPixels;
            picture.BandVScroll = _e.ScrollPosition;
        }
        _e.Palette.Load(0, [0x24A5]);
    }

    // $02:D85B: the band's BG1 scroll moves one pixel every 8 steps; at the end position the request, colour 0 and the kept rows
    // ($FFFF/0: none) are cleared and it is freed
    private After Step79(int slot, ObjectRecord r)
    {
        if ((_e.Clock & 7) == 0 && _e.Picture is { } picture) picture.SplitWord++;
        if (_e.Scroll!.Bg1.StagePosition < r.A) return After.Keep;
        _e.Script!.PaletteRequest = 0;
        _e.Palette.Load(0, [0]);
        if (_e.SideGround is { } ground) (ground.ProtectFrom, ground.ProtectTo) = (-1, 0);
        return After.Free;
    }

    // type $27, $03:C44D: a flock of 8 (kind 6, placement 3 each, while the pool has room): vx $40 - n x $40 for n = 8 down to 1,
    // vy 0, state 0, +10 = $30 + a random 0-$0F steps
    private void Init27(ScriptRecord record)
    {
        for (int n = 8; n > 0; n--)
        {
            int s = _e.CreateOfKind(6, record);
            if (s < 0) return;
            var r = _e.PoolB.Slots[s];
            r.Vy = 0;
            r.Vx = (ushort)(0x40 - (n << 6));
            r.A = 0;
            r.B = (ushort)((_e.Rng.Next() & 0x0F) + 0x30);
        }
    }

    // $03:C486: flies at its vx for +10 steps, stops for $20, then falls (vy + $10 a step); destroyed, or on a ground tile
    // ($04:B786), it dies; freed at Y $F000 or X $9000. Drawn $A2EB (flat)
    private After Step27(int slot, ObjectRecord r)
    {
        switch (r.A)
        {
            case 0:
                if (--r.B != 0) break;
                r.Vx = 0;
                r.B = 0x20;
                r.A++;
                goto case 1;
            case 1:
                if (--r.B == 0) { r.A++; r.Vy += 0x10; }
                break;
            default:
                r.Vy += 0x10;
                break;
        }
        if (EnemySystem.TakeDamage(r)) return _e.Die(slot, r);
        _e.MoveWithVelocity(r, 1);   // $02:BC3F's carry while it lives
        if (r.Y >= 0xF000 || r.X >= 0x9000) return After.Free;
        if (_e.SideGroundAt(r)) return _e.Die(slot, r);
        Sprites?.DrawFlatAll(0xA2EB, r.X, r.Y >> 8);
        return After.Keep;
    }

    // type $7C, $02:DED1: its own init ($02:D800 placement), hitbox $121A, $30 hit points (scaled), state 0, and the move list by
    // the argument's high byte ($01:EB7B: entries of vx, vy, steps; +10 = the next entry's address)
    private void Init7C(ScriptRecord record)
    {
        int s = _e.PoolB.Allocate();   // $02:AEAD
        if (s < 0) return;
        var r = _e.PoolB.Slots[s];
        r.Kind = (ushort)record.Type;
        r.X = 0x8800;
        r.Y = (ushort)((record.Argument & 0xFF) << 8);
        r.Mode = 0x121A;
        r.Size = (byte)_e.ScaleHitPoints(0x30);
        r.Hit = 0;
        r.A = 0;
        NextMove7C(r, Moves7C(0xEB7B + 2 * (record.Argument >> 8 & 0xFF)));
    }

    // a word of the table $01:EB7B-$EBA2 by its address
    private int Moves7C(int address) => _moves7C[(address - 0xEB7B) >> 1];

    // the move list entry at +10 (or the given address): vx, vy, steps (+12); +10 moves on
    private void NextMove7C(ObjectRecord r, int address)
    {
        r.Vx = (ushort)Moves7C(address);
        r.Vy = (ushort)Moves7C(address + 2);
        r.C = (ushort)Moves7C(address + 4);
        r.B = (ushort)(address + 6);
    }

    // $02:DF15: a carrier. It moves by its list (sound 3 when a hit leaves it alive) and every $20 steps drops a $7B walker
    // ($02:E053, falling: state 5); drawn $A22B and its flame $A22F/$A233. Destroyed it scores 200 ($04:B55E, no $02:BC56), sound
    // $45, three large blasts beside it ($15 + $5C at X - $1000, X, X + $1000, timers $18/$20/$28) and becomes a wreck (+0E = 1,
    // not hittable, vx -$10, vy $40) drawn $A237 that throws a $45 every 4 steps. Freed at X $9000-$BFFF or Y from $F000
    private After Step7C(int slot, ObjectRecord r)
    {
        _e.MoveWithVelocity(r, 0);   // the pool loop's type x 3 addition leaves no carry
        if (r.X >= 0x9000 && r.X < 0xC000 || r.Y >= 0xF000) return After.Free;
        if (r.A != 0) return Wreck7C(r);
        bool hit = r.Hit != 0;
        if (EnemySystem.TakeDamage(r))
        {
            r.Vx = 0xFFF0;
            r.Vy = 0x40;
            r.A++;
            r.Mode = 0;
            _e.Sounds.Add(0x45);
            foreach (var (dx, timer) in new[] { (0xF000, 0x18), (0, 0x20), (0x1000, 0x28) })
            {
                int s = _e.PoolB.Allocate();   // $02:AEAD
                if (s < 0) break;
                var b = _e.PoolB.Slots[s];
                b.X = (ushort)(dx + r.X);
                b.Kind = (ushort)(0x15 + (_e.SideView ? 0 : 1));
                b.Mode = 0;
                b.Y = r.Y;
                b.Vx = (ushort)timer;
            }
            _e.AddScore(0x0200);
            return Wreck7C(r);
        }
        if (hit) _e.Sounds.Add(3);
        if (--r.C == 0) NextMove7C(r, r.B);
        Sprites?.DrawFlatAll(0xA22B, r.X, r.Y >> 8);
        r.E++;
        Sprites?.DrawFlatAll(0xA22F + (r.E & 4), r.X, r.Y >> 8);
        if ((r.E & 0x1F) == 0) Drop7B(r);
        return After.Keep;
    }

    // $02:E004: the wreck, drawn $A237; every 4 steps a $45 at X + $1700, Y + $400 (vx a random 0-$FF, vy -$100, +0E = $1C)
    private After Wreck7C(ObjectRecord r)
    {
        Sprites?.DrawFlatAll(0xA237, r.X, r.Y >> 8);
        if ((++r.E & 3) != 0) return After.Keep;
        int s = _e.PoolB.Allocate();   // $02:AEAD
        if (s < 0) return After.Keep;
        var d = _e.PoolB.Slots[s];
        d.Kind = 0x45;
        d.Mode = 0;
        d.Size = 0;
        d.Hit = 0;
        d.X = (ushort)(r.X + 0x1700);
        d.Y = (ushort)(r.Y + 0x400);
        d.Vx = (ushort)(_e.Rng.Next() & 0xFF);
        d.Vy = 0xFF00;
        d.A = 0x1C;
        return After.Keep;
    }

    // $02:E053: a $7B walker below it (X + $C00, its Y; hitbox $0C06, 2 hit points scaled, +14 = 1, vx $C0, vy 0), falling
    // (state 5) with a first walk of $20 + a random 0-$3F
    private void Drop7B(ObjectRecord r)
    {
        int s = _e.PoolB.Allocate();   // $02:AEAD
        if (s < 0) return;
        var w = _e.PoolB.Slots[s];
        w.Kind = 0x7B;
        w.Mode = 0x0C06;
        w.Size = (byte)_e.ScaleHitPoints(2);
        w.Hit = 0;
        w.D = 1;
        w.X = (ushort)(r.X + 0x0C00);
        w.Vx = 0xC0;
        w.Y = r.Y;
        w.Vy = 0;
        w.A = 5;
        w.B = (ushort)((_e.Rng.Next() & 0x3F) + 0x20);
    }

    // type $45, $02:C6B7: the wreck's smoke (made by type $7C's wreck): moves at its velocity (carry 0), +0E counts down to its
    // end, frames $8C3D - (+0E & $FC) (first piece flat); no bounds check
    private After Step45(int slot, ObjectRecord r)
    {
        _e.MoveWithVelocity(r, 0);
        if (--r.A == 0) return After.Free;
        Sprites?.DrawFirstFlat(0x8C3D - (r.A & 0xFC), r.X, r.Y);
        return After.Keep;
    }

    // $03:C67B: type $A5's movement: with vy's bit 0 set it turns back past Y $A800 (going up) or $D000 (going down);
    // X moves with the scenery only, Y with the scenery and vy. True when it leaves (X - $C000 below $400: freed).
    private bool MoveA5(ObjectRecord r)
    {
        if ((r.Vy & 1) != 0 && ((r.Vy & 0x8000) != 0 ? r.Y < 0xA800 : r.Y >= 0xD000)) r.Vy = (ushort)-r.Vy;
        r.X += _e.Offsets.ShiftX;
        r.Y = (ushort)(r.Y + _e.Offsets.ShiftY + r.Vy);
        return (ushort)(r.X - 0xC000) < 0x400;
    }

    // $03:C6D0: type $A5 crushes what is inside its box (half width +02, half height +03, high bytes, its own record
    // too): pool-A records with a hitbox are freed, pool-B records take $80 damage. Every 8 steps ((+0E ^ $D6) & 7 = 0).
    private void CrushA5(ObjectRecord r)
    {
        foreach (var (pool, poolA) in new[] { (_e.PoolA, true), (_e.PoolB, false) })
            foreach (var other in pool.Slots)
            {
                if (other.Mode == 0) continue;
                if (Distance(r.X, other.X) >= (r.Mode & 0xFF) || Distance(r.Y, other.Y) >= r.Mode >> 8) continue;
                if (poolA) { other.Kind &= 0xFF00; other.Mode = 0; }   // the type's low byte and +02/+03
                else other.Hit = 0x80;
            }
    }

    // |high byte difference| as an 8-bit signed value (EOR #$FF; INC for a negative one)
    private static int Distance(ushort a, ushort b)
    {
        int d = (a >> 8) - (b >> 8) & 0xFF;
        return (d & 0x80) != 0 ? -d & 0xFF : d;
    }

    // ---- pool A ----

    // type $01, $02:8456: the side view's aimed bullet ($5C + 1): ends on a ground tile (checked every other step, $02:8C2C),
    // off screen, or when it hits; drawn as $02's frames, flat ($02:B276)
    private After Step01(int slot, ObjectRecord r)
    {
        if (((_e.PoolA.AddressOf(slot) ^ _e.Offsets.Alternate) & 8) != 0 && _e.SideGroundUnderShot(r)) return After.Free;
        _e.MoveWithVelocity(r, 0);
        if (r.Y >= 0xF000 || r.X >= 0x9000) return After.Free;
        r.A++;
        Sprites?.DrawBulletFlat(0xDFD5 + (r.A & 4), r.X, r.Y, carry: 0);
        return After.Keep;
    }

    // type $0C, $02:8A9A: type $7D's stream shot: as $01 it ends on a ground tile (every other step, $02:8C2C) and moves, freed
    // past the side bounds (X + $800 from $A000); drawn $A333 (first piece flat, $02:B19B)
    private After Step0C(int slot, ObjectRecord r)
    {
        if (((_e.PoolA.AddressOf(slot) ^ _e.Offsets.Alternate) & 8) != 0 && _e.SideGroundUnderShot(r)) return After.Free;
        _e.MoveWithVelocity(r, 0);
        if (EnemySystem.OffSideScreen(r)) return After.Free;
        Sprites?.DrawFirstFlat(0xA333, r.X, r.Y);
        return After.Keep;
    }

    // type $0F, $03:BFCB: type $81's shot: moves (carry 0), freed at Y $F000 or X $9000, +10 counts the steps. Drawn by +14: below 0
    // (as $81 makes it) a bare 8x8 piece flat from the frame list +16 by +10 ($02:B272: the definition is the word there), 0 the
    // definition +16, above 0 +16 and the next by +10 (flat, $02:B143)
    private After Step0F(int slot, ObjectRecord r)
    {
        _e.MoveWithVelocity(r, 0);
        if (r.Y >= 0xF000 || r.X >= 0x9000) return After.Free;
        r.B++;
        if ((r.D & 0x8000) != 0) Sprites?.DrawBulletFlat(_frames0F[((r.B << 2 & 0x0C) + r.E - Frames0FAddress) >> 1], r.X, r.Y, carry: 0);
        else Sprites?.DrawFlatAll(r.D == 0 ? r.E : (r.B << 2 & 4) + r.E, r.X, r.Y >> 8);
        return After.Keep;
    }

    private const int Frames0FAddress = 0xEF19;

    // type $3A, $02:8339: the ship's explosion debris, as on the top view (20 steps, a 6-frame spin $DF3D..) but drawn 8x8 flat
    // ($02:B2CB with $5C = 0)
    private After Step3A(int slot, ObjectRecord r)
    {
        _e.MoveWithVelocity(r, 0);
        if (r.Y >= 0xF000 || r.X >= 0x9000) return After.Free;
        if (++r.B == 0x14) return After.Free;
        r.C = (ushort)(r.C + 1 >= 6 ? 0 : r.C + 1);
        Sprites?.DrawSmallFlat(0xDF3D + (r.C << 1 & 0x0C), r.X, r.Y, firstPieceOnly: true);
        return After.Keep;
    }

    // $02:BCC4: a small blast in place (no sound)
    private After SmallBlast(ObjectRecord r)
    {
        r.Kind = _e.Explosion(EnemySystem.SmallExplosion);
        r.Mode = 0;
        r.Vx = 0x1C;
        return After.Keep;
    }
}
