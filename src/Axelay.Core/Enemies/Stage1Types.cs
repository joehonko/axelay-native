using Axelay.Core.Objects;
using Axelay.Core.Stage;

namespace Axelay.Core.Enemies;

/// <summary>
/// Stage 1's enemy and bullet types (docs/enemy-findings.md section 1), ported one by one and checked by the stage replay
/// (EnemyReplayTests). Each registers its per-step code (and the script init where the script creates it) with the
/// <see cref="EnemySystem"/>. Record fields: +06/+08 X/Y, +0A/+0C velocity (vx/vy), +0E.. per type (A-E).
/// </summary>
public sealed class Stage1Types
{
    private readonly EnemySystem _e;
    private readonly IReadOnlyList<int> _frames88;
    private readonly IReadOnlyList<int> _ring4C, _delay4C;
    private readonly IReadOnlyList<int> _chain87;
    private readonly IReadOnlyList<int> _fort2CChunks, _fort2CShots, _pods65;
    private readonly IReadOnlyList<int> _sweep84, _ring60, _timer8D, _shot8D, _drop4F;
    private readonly IReadOnlyList<int> _tiles8CFrames, _tiles8C, _fire8C, _shot8C, _angles8C, _timer2B, _debris8E;

    public Stage1Types(EnemySystem enemies)
    {
        _e = enemies;
        _frames88 = enemies.Data.Table("frames88");
        _e.RegisterBullet(EnemySystem.AimedBullet, StepAimedBullet);
        _e.RegisterBullet(0x3A, StepDebris);
        _e.RegisterBullet(0x10, StepBomb);
        _e.RegisterBullet(0x28, StepGroundBullet);
        _e.RegisterBullet(0x1B, StepLobbed);
        _e.RegisterInit(0x88, Init88);
        _e.RegisterEnemy(0x88, Step88);
        _e.RegisterInit(0xA0, InitA0);
        _e.RegisterEnemy(0xA0, StepA0);
        _e.RegisterInit(0xA1, InitA1);
        _e.RegisterEnemy(0xA1, StepA1);
        _e.RegisterInit(0x76, Init76);
        _e.RegisterEnemy(0x76, Step76);
        _e.RegisterInit(0x4C, Init4C);
        _e.RegisterEnemy(0x4C, Step4C);
        _e.RegisterInit(0x87, Init87);
        _e.RegisterEnemy(0x87, Step87);
        _chain87 = enemies.Data.Table("chain87");
        _e.RegisterInit(0x2C, Init2C);
        _e.RegisterEnemy(0x2C, Step2C);
        _e.RegisterInit(0x64, Init64);
        _e.RegisterEnemy(0x64, Step64);
        _e.RegisterEnemy(0x65, Step65);
        _fort2CChunks = enemies.Data.Table("fort2CChunks");
        _fort2CShots = enemies.Data.Table("fort2CShots");
        _pods65 = enemies.Data.Table("pods65");
        _ring4C = [.. enemies.Data.Table("ring4CFirst"), .. enemies.Data.Table("ring4COrder")];
        _delay4C = enemies.Data.Table("ring4CDelay");
        _e.RegisterInit(0xA2, InitA2);
        _e.RegisterEnemy(0xA2, StepA2);
        _e.RegisterInit(0x84, Init84);
        _e.RegisterEnemy(0x84, Step84);
        _sweep84 = enemies.Data.Table("sweep84");
        _e.RegisterInit(0x60, Init60);
        _e.RegisterEnemy(0x60, Step60);
        _ring60 = enemies.Data.Table("ring60Step");
        _e.RegisterInit(0x8D, Init8D);
        _e.RegisterEnemy(0x8D, Step8D);
        _timer8D = enemies.Data.Table("timer8D");
        _shot8D = enemies.Data.Table("shot8D");
        _e.RegisterInit(0x77, Init77);
        _e.RegisterEnemy(0x77, Step77);
        _e.RegisterInit(0x4F, Init4F);
        _e.RegisterEnemy(0x4F, Step4F);
        _drop4F = enemies.Data.Table("drop4F");
        _e.RegisterBullet(0x26, Step26);
        _e.RegisterInit(0x8C, Init8C);
        _e.RegisterEnemy(0x8C, Step8C);
        _e.RegisterEnemy(0x8E, Step8E);
        _e.RegisterBullet(0x2B, Step2B);
        _tiles8CFrames = enemies.Data.Table("tiles8CFrames");
        _tiles8C = enemies.Data.Table("tiles8C");
        _fire8C = enemies.Data.Table("fire8C");
        _shot8C = enemies.Data.Table("shot8C");
        _angles8C = enemies.Data.Table("angles8C");
        _timer2B = enemies.Data.Table("timer2B");
        _debris8E = enemies.Data.Table("debris8E");
        MidBoss = new MidBoss(enemies);
        FinalBoss = new FinalBoss(enemies);
    }

    /// <summary>The mid-boss (type $2B).</summary>
    public MidBoss MidBoss { get; }

    /// <summary>The final boss (type $3A, pool B).</summary>
    public FinalBoss FinalBoss { get; }

    private SpriteList? Sprites => _e.Sprites;

    // ---- pool A ----

    // type $02, $02:850C: the aimed bullet; ends on a ground tile (not on stage index 4), off screen, or when it hits
    private After StepAimedBullet(int slot, ObjectRecord r)
    {
        int carry = 0;   // stage 1: the CMP of the stage index leaves no carry
        if (_e.StageIndex != 4)
        {
            if (_e.OverGround(r)) return After.Free;   // $02:8C9E (it also skips the record whose address is $BA: never in the captures)
        }
        else carry = 1;
        _e.MoveWithVelocity(r, carry);
        if (r.Y >= 0xD000 || r.X >= 0x9000) return After.Free;
        r.A++;
        Sprites?.DrawBullet(0xDFD5 + (r.A & 4), r.X, r.Y, carry: 0);   // after the CMP #$9000 that let it through: no carry
        return After.Keep;
    }

    // type $3A, $02:8339: debris (the ship's explosion and others): drifts for 20 updates with a 6-frame spin ($DF3D..)
    private After StepDebris(int slot, ObjectRecord r)
    {
        _e.MoveWithVelocity(r, 0);   // the pool loop's type x 3 addition leaves no carry
        if (r.Y >= 0xF000 || r.X >= 0x9000) return After.Free;
        if (++r.B == 0x14) return After.Free;
        r.C = (ushort)(r.C + 1 >= 6 ? 0 : r.C + 1);
        Sprites?.DrawSmall(0xDF3D + (r.C << 1 & 0x0C), r.X, r.Y, firstPieceOnly: true);   // top view: $02:B5C7
        return After.Keep;
    }

    // type $10, $03:D3DB: a falling bomb (type $87's segments): velocity plus the sideways scenery shift, no vertical one;
    // drawn from +16, animated when +10 holds a frame mask
    private After StepBomb(int slot, ObjectRecord r)
    {
        r.X = (ushort)(r.X + r.Vx + _e.Offsets.ShiftX);
        r.Y = (ushort)(r.Y + r.Vy);
        if (r.Y >= 0xF000 || r.X >= 0x9000) return After.Free;
        int definition = r.E;
        if (r.B != 0) definition = (++r.C & r.B) + r.E;
        Sprites?.DrawLargeAll(definition, r.X, r.Y);
        return After.Keep;
    }

    // type $28, $03:BB79: a ground bullet; every fourth update it checks the ground under it ($04:B732) and bursts on it
    private After StepGroundBullet(int slot, ObjectRecord r)
    {
        _e.MoveWithVelocity(r, 0);
        if (r.Y >= 0xF000 || r.X >= 0x9000) return After.Free;
        if ((++r.A & 3) == 0 && (_e.GroundAt(r) & 1) != 0) { _e.SmallBlastAt(r); return After.Free; }
        Sprites?.DrawShip(r.E, r.X, r.Y);
        return After.Keep;
    }

    // type $1B, $03:EA04: a lobbed bullet: falls faster each step (vy + 2), bursts when its timer (+0E) runs out
    private After StepLobbed(int slot, ObjectRecord r)
    {
        int vy = r.Vy + 2;
        r.Vy = (ushort)vy;
        _e.MoveWithVelocity(r, vy >> 16);
        if (--r.A == 0) { _e.SmallBlastAt(r); return After.Free; }
        Sprites?.DrawLarge(0x9313 + (r.A & 0x0C), r.X, r.Y);
        return After.Keep;
    }

    // type $26, $03:BB38: type $8D's shot: falls at its vy and sways, vx = half the sine of +0E (counted up each step, starting
    // from the shooter's Y high byte and $00 or $80); every eighth count it bursts on any ground byte ($04:B732, $03:D612)
    private After Step26(int slot, ObjectRecord r)
    {
        r.A++;
        int sine = _e.Tables.SineE129[r.A & 0xFF];   // $02:BA55
        r.Vx = (ushort)((short)sine >> 1);
        _e.MoveWithVelocity(r, sine & 1);   // the halving's ROR leaves bit 0 in the carry
        if (r.Y >= 0xF000) return After.Free;
        if ((r.A & 7) == 0 && _e.GroundAt(r) != 0) { _e.SmallBlastAt(r); return After.Free; }
        Sprites?.DrawShip(0x9257 + (_e.Clock << 2 & 0x0C), r.X, r.Y);   // $02:AFC8
        return After.Keep;
    }

    // ---- pool B ----

    // type $88, $03:B972: kind $0D (placed from the script's X), flying down and slowing (vy $2E0, -8 per step) toward the
    // middle (vx = ($4000 - X) >> 7)
    private void Init88(ScriptRecord record)
    {
        int s = _e.CreateOfKind(0x0D, record);
        if (s < 0) return;
        var r = _e.PoolB.Slots[s];
        r.Vx = (ushort)((short)(0x4000 - r.X) >> 7);
        r.Vy = 0x02E0;
    }

    // $03:B99B: once it turns back up it may fire each step; drawn by direction and height
    private After Step88(int slot, ObjectRecord r)
    {
        if (EnemySystem.TakeDamage(r)) return _e.Die(slot, r);
        int vy = r.Vy + 0xFFF8;
        int carry = vy >> 16;
        r.Vy = (ushort)vy;
        if ((short)r.Vy < 0) carry = _e.MaybeFire(r);
        _e.MoveWithVelocity(r, carry);
        if (r.Y >= 0xF000) return After.Free;
        int definition = ((r.Vx ^ r.Vy) & 0x8000) != 0 ? 0x91E3 : 0x91FB;
        definition += r.Y >= 0xA000 ? (_e.Clock & 4) + 0x10 : _frames88[r.Y >> 13];
        Sprites?.DrawShip(definition, r.X, r.Y);
        return After.Keep;
    }

    // type $A0, $03:BBA5: one record makes a formation: 16 tries of kind 0; of each eight tries, 0-3 and 6-7 stay (Y $4000,
    // $6000, $8000, $A000, then 0 and $2000, X = Y / 1024; every try with bit 3 of the countdown set is mirrored to the right and turns the
    // other way); the rest are freed at once. They hold still against the scenery (vy = -$7C / 2) and turn on a sine.
    private void InitA0(ScriptRecord record)
    {
        for (int countdown = 16; countdown > 0; countdown--)
        {
            int s = _e.CreateOfKind(0, record);
            if (s < 0) return;
            var r = _e.PoolB.Slots[s];
            int y = (ushort)((((0x10 - countdown) & 7) << 13) + 0x4000);   // 16 bits: tries 6 and 7 wrap to Y 0 and $2000
            if (y >= 0xC000) { r.Free(); continue; }
            r.Y = (ushort)y;
            r.X = (ushort)(y >> 10);
            r.C = 0x926B;   // definition
            r.B = 0xFF40;   // turn: angle $40 (low byte), 255 turning updates (high byte)
            if ((countdown & 8) != 0)
            {
                r.C = 0x9283;
                r.B = 0xFFC0;
                r.X = (ushort)(0x8000 - r.X);
            }
            r.Vy = (ushort)((short)(ushort)-_e.Offsets.ShiftY >> 1);
            r.A = 0;        // updates on screen
        }
    }

    // $03:BC1A: on even steps it turns (vx = sine(angle) / 2, angle + 1); gone after $300 updates on screen or off screen
    private After StepA0(int slot, ObjectRecord r)
    {
        int carry;
        if ((_e.Clock & 1) != 0) carry = 1;
        else if (r.B >> 8 == 0) carry = 0;
        else
        {
            int angle = (r.B + 1) & 0xFF;
            r.B = (ushort)(((r.B >> 8) - 1 & 0xFF) << 8 | angle);
            int sine = _e.Tables.SineE129[angle];
            r.Vx = (ushort)(sine >> 1);
            carry = sine & 1;
        }
        _e.MoveWithVelocity(r, carry);
        bool counting = true;
        if (r.A == 0)
        {
            if (r.Y >= 0xF000) return After.Free;
            if ((ushort)(r.X + 0x800) >= 0xA000) counting = false;
        }
        if (counting)
        {
            r.A++;
            if (r.A >= 0x300 || r.Y >= 0xF000 || r.X >= 0x9000) return After.Free;
        }
        if (EnemySystem.TakeDamage(r)) return _e.Die(slot, r);
        Sprites?.DrawLargeAll(r.C, r.X, r.Y);
        return After.Keep;
    }

    // type $A1, $03:B58F: kind $0A, sideways at $C0 (to the left when bit 0 of the script's high argument byte is set), vy 0
    private void InitA1(ScriptRecord record)
    {
        int s = _e.CreateOfKind(0x0A, record);
        if (s < 0) return;
        var r = _e.PoolB.Slots[s];
        r.B = 0x80;   // +10 and +12: set but not read by its step
        r.A = 1;      // step counter
        r.C = 0x20;
        r.Vx = (record.Argument >> 8 & 1) != 0 ? (ushort)0xFF40 : (ushort)0x00C0;
        r.Vy = 0;
    }

    // $03:B5C4: on screen (X below $8000) it may fire every 16 steps when the ship is within $1000 sideways, and speeds up
    // downward (vy + 1); drawn in two frames by the clock's bit 2
    private After StepA1(int slot, ObjectRecord r)
    {
        if (EnemySystem.TakeDamage(r)) return _e.Die(slot, r);
        int carry = 1;   // what the damage check leaves when it survives
        if ((r.X & 0x8000) == 0)
        {
            if ((++r.A & 0x0F) == 0)
            {
                int dx = (short)(ushort)(_e.Ship.X - r.X);
                if ((ushort)Math.Abs(dx) < 0x1000) _e.MaybeFire(r);
            }
            int vy = r.Vy + 1;
            carry = vy >> 16;
            r.Vy = (ushort)vy;
        }
        _e.MoveWithVelocity(r, carry);
        if (r.Y >= 0xF000) return After.Free;
        Sprites?.DrawShip(0x9427 + (_e.Clock & 4), r.X, r.Y);
        return After.Keep;
    }

    // type $76, $05:E936 (no common init): rises from the bottom ($E000) $3000 to the side of the ship, drifting back
    // toward it ($80 sideways; from the right when the script's argument is not 0), vy -$400
    private void Init76(ScriptRecord record)
    {
        int s = _e.PoolB.Allocate();
        if (s < 0) return;
        var r = _e.PoolB.Slots[s];
        r.Kind = (ushort)record.Type;
        r.Mode = 0x0C06;
        r.Size = (byte)_e.ScaleHitPoints(2);
        r.Y = 0xE000;
        bool right = (record.Argument & 0xFFFF) != 0;
        r.X = (ushort)(right ? _e.Ship.X + 0x3000 : _e.Ship.X - 0x3000);
        r.Vx = right ? (ushort)0xFF80 : (ushort)0x0080;
        r.Vy = 0xFC00;
    }

    // $05:E988: the climb slows by $10 a step; when it stops, it turns toward the ship (aimed $20 above it, the angle
    // mirrored into the lower half) and flies on at that velocity; three frames by the climb speed
    private After Step76(int slot, ObjectRecord r)
    {
        _e.MoveWithVelocity(r, 0);   // the pool loop's type x 3 addition leaves no carry
        if (r.Y >= 0xF000) return After.Free;
        bool hit = r.Hit != 0;
        if (EnemySystem.TakeDamage(r)) return _e.Die(slot, r);
        if (hit) _e.Sounds.Add(3);
        int definition = 0x91CB;
        if ((r.Vy & 0x8000) != 0)
        {
            r.Vy += 0x10;
            if (r.Vy == 0)
            {
                int angle = _e.Angle(r.X >> 8, r.Y >> 8, _e.Ship.X >> 8, (_e.Ship.Y >> 8) - 0x20 & 0xFF);
                int d = (sbyte)(byte)(angle - 0x40);
                (r.Vx, r.Vy) = _e.Tables.VelocityE129(Math.Abs(d) + 0x40 & 0xFF);
            }
            else definition = r.Vy >= 0xFF00 ? 0x91C7 : 0x91C3;
        }
        Sprites?.DrawShip(definition, r.X, r.Y);
        return After.Keep;
    }

    // type $4C, $05:E62B: a ring of 17 around the ship ($96 counts from $FFFF to $0F; the 17th fits only when the pool has room: at normal
    // it never did in the capture, M6 step 9 found it at easy) (no common init): angle index n from the ring table, angle n x 16,
    // placed at (sine x 64, cosine x 64) from the ship; state 0 for $11 steps
    private void Init4C(ScriptRecord record)
    {
        for (int i = 0; i < _ring4C.Count; i++)
        {
            int s = _e.PoolB.Allocate();
            if (s < 0) return;
            var r = _e.PoolB.Slots[s];
            r.Kind = 0x4C;
            r.Mode = 0x0C06;
            r.Size = (byte)_e.ScaleHitPoints(2);
            int n = _ring4C[i];
            r.C = (ushort)(n * 16 + 0x80);   // the angle it moves at
            // $02:BBDA: 2 x table[a], 4 x table[(a ^ $80) + $40] ($01:E129)
            int a = n * 16;
            int sx = _e.Tables.SineE129[a & 0xFF], sy = _e.Tables.SineE129[((a ^ 0x80) + 0x40) & 0xFF] << 2;
            r.X = (ushort)((sx << 6) + _e.Ship.X);
            r.Y = (ushort)((sy << 4) + _e.Ship.Y);
            r.A = 0;                         // state
            r.D = _e.Ship.X;                 // the ship's position last step
            r.E = _e.Ship.Y;
            r.B = (ushort)(_delay4C[n] << 8 | 0x11);   // low byte: steps left in the state; high byte: the fall delay
        }
    }

    // $05:E6D0: 0 out at its angle, 1 hold, 2 swing back, 3 wait its delay then fall; in states 0-2 it follows the ship
    private After Step4C(int slot, ObjectRecord r)
    {
        if (EnemySystem.TakeDamage(r)) return _e.Die(slot, r);
        switch (r.A)
        {
            case 1: Follow4C(r); Count4C(r, 0x42); break;
            case 2:
            {
                Follow4C(r);
                Count4C(r, 0x40);
                // $02:BBEF: vx = table[a], vy = 2 x table[(a ^ $80) + $40] ($01:E529)
                int a = r.C & 0xFF;
                int vx = _e.Tables.SineE529[a], vy = (short)(ushort)(_e.Tables.SineE529[((a ^ 0x80) + 0x40) & 0xFF] << 1);
                r.X = (ushort)(r.X + (vx >> 1));
                r.Y = (ushort)(r.Y + (vy >> 2));
                break;
            }
            case 3:
                if (r.B >> 8 != 0) { r.B = (ushort)(r.B - 0x100); break; }
                r.Y += 0x200;
                if (r.Y >= 0xF000) return After.Free;
                break;
            default:
            {
                Follow4C(r);
                Count4C(r, 0x50);
                var (vx, vy) = _e.Tables.VelocityE129(r.C);
                r.X = (ushort)(r.X + (vx << 1));
                r.Y = (ushort)(r.Y + vy);
                break;
            }
        }
        Sprites?.DrawLarge(0x9277, r.X, r.Y);
        return After.Keep;
    }

    // $05:E6A3: moves by half the ship's sideways move and a quarter of its vertical move since the last step
    private void Follow4C(ObjectRecord r)
    {
        r.X = (ushort)(r.X + ((short)(ushort)(_e.Ship.X - r.D) >> 1));
        r.D = _e.Ship.X;
        r.Y = (ushort)(r.Y + ((short)(ushort)(_e.Ship.Y - r.E) >> 2));
        r.E = _e.Ship.Y;
    }

    // the state's step counter (low byte of +10): at 0 the next state starts with <paramref name="next"/> steps
    private static void Count4C(ObjectRecord r, int next)
    {
        int left = (r.B - 1) & 0xFF;
        if (left == 0) { r.A++; left = next; }
        r.B = (ushort)(r.B & 0xFF00 | left);
    }

    // ---- type $2C: a ground fortress drawn in BG1 (with its chunks $64, pods $65, fires $66) ----

    private int TableWord(IReadOnlyList<int> t, int offset) => t[offset] | t[offset + 1] << 8;

    // $03:E875: kind $0A, then its own hitbox ($1012) and hit points ($18, not scaled); +10 = its BG1 tilemap address;
    // the stage section mode becomes $2C
    private void Init2C(ScriptRecord record)
    {
        int s = _e.CreateOfKind(0x0A, record);
        if (s < 0) return;
        var r = _e.PoolB.Slots[s];
        r.Mode = 0x1012;
        r.Size = 0x18;
        r.Hit = 0;
        r.B = (ushort)_e.TilemapAddress((ushort)((r.X & 0xFF80) - 0x1000), 0xF000);
        _e.SectionMode = 0x2C;
    }

    // $03:E973
    private After Step2C(int slot, ObjectRecord r)
    {
        if (r.Mode == 0) return Wreck2C(slot, r);
        if (r.Y >= 0x4000 && r.Y < 0xB000 && r.Hit != 0)
        {
            if (EnemySystem.TakeDamage(r)) { r.C = 5; r.Mode = 0; }   // destroyed: 5 steps of wrecking
            _e.Sounds.Add(3);
        }
        _e.MoveWithScenery(r);
        if (r.Y >= 0xF000) return After.Free;
        int before;
        if (r.A == 0)
        {
            if ((_e.Rng.Next() & 0x6F) != 0) return After.Keep;
            before = r.A = 0x20;
        }
        else before = r.A;
        r.A--;
        if ((before & 7) != 0 || r.Y >= 0xD000) return After.Keep;
        // two ground bullets ($28), angles $A0 and $60, at its offsets
        foreach (var (angle, k) in new[] { (0xA0, 0), (0x60, 1) })
        {
            var b = FireGroundBullet(r, angle);
            if (b == null) { r.A = 0; break; }
            EnemySystem.PlaceAt(b, r, TableWord(_fort2CShots, 2 * k));
        }
        return After.Keep;
    }

    // $03:EB11: a ground bullet ($28) at the object, flying at the angle, drawn by its direction; null (the carry set) when the
    // object is past the right edge (X >= $8000) or pool A has no room
    private ObjectRecord? FireGroundBullet(ObjectRecord from, int angle)
    {
        if ((from.X & 0x8000) != 0) return null;
        int s = _e.SpawnBullet(0x28, from);
        if (s < 0) return null;
        var b = _e.PoolA.Slots[s];
        (b.Vx, b.Vy) = _e.Tables.VelocityBBAE(angle & 0xFF);
        b.E = (ushort)(0x929B + ((angle + 7 & 0xF0) >> 2));
        b.B = 0;
        return b;
    }

    // $03:E8A4: while wrecked: fires now and then (on the lower half of the screen), erases 3 more tilemap rows of itself and
    // throws a chunk ($64) each step; after 5 steps it dies (score, explosion), throwing 4 lobbed bullets on the lower half
    private After Wreck2C(int slot, ObjectRecord r)
    {
        if ((r.Y & 0x8000) != 0 && (_e.Clock & 7) == 0) _e.FireOrBlast(r);
        for (int row = 0; row < 3; row++) _e.TileWrites.Add((r.B + 0x20 * row & 0xFFFF, 0x12, 0x0000));   // $03:E786 (A = $1203) -> $03:EBCB
        r.B += 0x60;
        int s = _e.PoolB.Allocate();
        if (s >= 0)
        {
            var c = _e.PoolB.Slots[s];
            c.Kind = 0x64;
            c.A = 0x20;      // steps before it can be hit
            c.Size = 4;
            c.Hit = 0;
            int offset = TableWord(_fort2CChunks, 2 * r.C);
            EnemySystem.PlaceAt(c, r, offset);
            c.Vy = (ushort)(((short)(ushort)offset >> 5) + 0x30);
            c.Vx = (ushort)((short)(ushort)((offset & 0xFF) << 8 | _e.Scratch9A >> 8) >> 5);   // $9B: a leftover byte
            c.B = 1;
            c.D = 0;
            c.E = 0;
        }
        if (--r.C != 0) return After.Keep;
        if ((r.Y & 0x8000) != 0)
            for (int k = 4; k > 0; k--)
            {
                int b = _e.SpawnBullet(0x1B, r);
                if (b < 0) break;
                var l = _e.PoolA.Slots[b];
                l.Mode = 0;
                (l.Vx, l.Vy) = _e.Tables.VelocityBBAE((k << 6) + 0x18 & 0xFF);
                int vy = l.Vy;
                l.Vy = (ushort)((short)l.Vy >> 1);
                l.Y = (ushort)(l.Y + (vy << 1) + (vy >> 15 & 1));
                l.X = (ushort)(l.X + (l.Vx << 2) + (l.Vx >> 14 & 1));
                l.A = (ushort)(k << 4);
            }
        return _e.Die(slot, r);
    }

    private void Init64(ScriptRecord record)
    {
        int s = _e.PoolB.Allocate();
        if (s < 0) return;
        var r = _e.PoolB.Slots[s];
        r.Kind = (ushort)record.Type;
        r.Mode = 0x0808;
        r.Size = (byte)_e.ScaleHitPoints(0x20);
        r.Hit = 0;
        int v = ((2 * (record.Argument & 0xFF) - _e.ScrollPixels) & 0xFFFF) >> 1;
        r.X = (ushort)((v & 0xFF) << 8 | v >> 8);
        r.C = (ushort)(record.Argument >> 8);   // 0: one look, else the other
        r.Y = 0;
        r.Vy = 0x20;
        r.Vx = 0;
        r.A = 0;
        r.B = 1;
        r.D = 0;
        r.E = 0;
    }

    // $05:E06A: a hitbox after +0E steps (chunks); moves; spins one way, and the other (twice as fast) while being hit; when
    // destroyed a burst (type $14, no score) and 2 pods ($65; 4 on the harder settings)
    private After Step64(int slot, ObjectRecord r)
    {
        if (r.Mode == 0 && --r.A == 0) r.Mode = 0x0C06;
        int baseDefinition = r.C != 0 ? 0x92FB : 0x9307;
        _e.MoveWithVelocity(r, 0);
        if (r.Y >= 0xF000 || r.X >= 0x9000) return After.Free;
        if (r.Hit == 0)
        {
            Sprites?.DrawShip(baseDefinition + ((r.B & 0x18) >> 1), r.X, r.Y);
            if (++r.B == 0x18) r.B = 1;
            return After.Keep;
        }
        if (!EnemySystem.TakeDamage(r))
        {
            _e.Sounds.Add(0x0C);
            r.Y -= 0x100;
            Sprites?.DrawShip(baseDefinition + ((r.B & 0x18) >> 1), r.X, r.Y);
            if (--r.B == 0 || --r.B == 0) r.B = 0x17;
            return After.Keep;
        }
        _e.Sounds.Add(0x27);
        r.Kind = EnemySystem.BurstExplosion;
        r.Mode = 0;
        r.Vx = 0x14;
        r.B = _e.BurstOffset();
        r.C = _e.BurstOffset();
        r.D = _e.BurstOffset();
        int pods = _e.Difficulty >= 2 ? 4 : 2;
        for (int k = 0; k < pods; k++) Pod65(r, k);
        return After.Keep;
    }

    // $05:E15D: pod k of a destroyed $64
    private void Pod65(ObjectRecord parent, int k)
    {
        int s = _e.PoolB.Allocate();
        if (s < 0) return;
        var p = _e.PoolB.Slots[s];
        p.Kind = 0x65;
        p.Size = (byte)_e.ScaleHitPoints(0x0A);
        p.Hit = 0;
        p.E = 0x0100;
        p.B = 4;
        p.A = 0;
        p.C = 0x13;
        p.Y = (ushort)(TableWord(_pods65, 4 * k) + parent.Y);
        p.X = (ushort)(TableWord(_pods65, 4 * k + 2) + parent.X);
        (p.Vx, p.Vy) = _e.Tables.VelocityBBAE(_pods65[0x10 + 4 * k]);
        p.D = (ushort)k;
    }

    // type $65, $05:E1C4: flies out for 4 updates without a hitbox, then turns ($01:F950 + k) and can be hit
    private After Step65(int slot, ObjectRecord r)
    {
        _e.MoveWithVelocity(r, 0);
        if (r.Y >= 0xF000 || r.X >= 0x9000) return After.Free;
        if (r.Hit != 0)
        {
            if (EnemySystem.TakeDamage(r)) return _e.Die(slot, r);
            _e.Sounds.Add(0x0C);
        }
        Sprites?.DrawLarge(0x9313 + (r.C & 0x1C), r.X, r.Y);
        if (r.A == 0 && --r.B == 0)
        {
            r.A++;
            var (vx, vy) = _e.Tables.VelocityBBAE(_pods65[0x14 + r.D]);
            r.Vx = vx;
            r.Vy = (ushort)((short)vy >> 1);
            r.Mode = 0x0C06;
        }
        if (--r.C == 0) r.C = 0x13;
        return After.Keep;
    }

    // ---- type $87: a chain ship rising from below (head, two segments that drop bombs, a shadow) ----

    private int Word87(int offset) => _chain87[offset] | _chain87[offset + 1] << 8;   // a word of $01:EED6 + offset

    // $03:B6DD: the head, from the end of the pool; X from the script's low argument byte, a timer from its high byte;
    // it loads its colours ($04:EAF7 -> palette buffer $2360, $21 bytes)
    private void Init87(ScriptRecord record)
    {
        int s = _e.PoolB.AllocateFromEnd();
        if (s < 0) return;
        var r = _e.PoolB.Slots[s];
        r.Kind = 0x87;
        r.Size = 0x30;
        r.Vx = 0;
        r.Vy = (ushort)(0xFF20 - _e.Offsets.ShiftY);
        r.X = (ushort)(((record.Argument & 0xFF) - _e.ScrollPixels & 0x7F) << 8);
        r.Y = 0xE000;
        r.A = 0;
        r.B = (ushort)((record.Argument >> 8) * 4);   // steps before it turns down
        r.C = 2;                                     // segments still to make
        _e.PaletteCopies.Add((0x04EAF7, 0x160, 0x21));
        _e.Palette.LoadItems(_e.Data.Table("paletteCopy87"));                // $03:B721, the same copy as sub-command $26
    }

    private After Step87(int slot, ObjectRecord r) => (r.A & 0x80) != 0 ? Segment87(slot, r) : Head87(slot, r);

    // $03:B733
    private After Head87(int slot, ObjectRecord r)
    {
        if (r.C != 0)
        {
            if (r.Y < 0x6000)
            {
                int s = MakeSegment87(r);
                if (s >= 0)
                {
                    var n = _e.PoolB.Slots[s];
                    n.C = 0;
                    n.D = (ushort)_e.PoolB.AddressOf(slot);
                    n.E = 0;
                }
                if (r.C == 0) r.Vy = 0xFFA0;
            }
        }
        else
        {
            if ((short)(ushort)(r.Vy + _e.Offsets.ShiftY) < 0) r.Vy += (ushort)((_e.Offsets.ShiftY << 1 & 0xFFFF) >> 8);
            if (--r.B == 0) r.Vy = 0x60;
        }
        if ((r.X & 0x8000) != 0)
        {
            int v = (ushort)(0x4000 - r.X);
            r.D = (ushort)(v << 8 & 0xFF00 | v >> 8);
        }
        r.D++;
        r.Vx = (ushort)(_e.Tables.SineE129[r.D & 0xFF] >> 1);
        bool hit = r.Hit != 0;
        if (EnemySystem.TakeDamage(r)) return _e.Die(slot, r);
        if (hit) _e.Sounds.Add(3);
        _e.MoveWithVelocity(r, 1);   // the damage check (or the hit sound, which keeps the flags) leaves the carry set
        if (r.Y >= 0xE000) return After.Free;
        if (r.Mode == 0 && r.Y >= 0x80FF)
        {
            // still rising from below: shaded by height, no hitbox yet
            int t = (r.Y >> 8) - 0x80 & 0xFF;
            if ((t & 0x80) != 0) t = 0;
            else
            {
                t = t << 1 & 0xFF;
                if ((t & 0x80) != 0) t = 0x7F;
            }
            _e.Shade = t;
            Sprites?.DrawShip(0x9213, r.X, r.Y);
        }
        else
        {
            if (r.Mode == 0)
            {
                r.Mode = 0x140A;
                _e.Shade = 0;
            }
            Sprites?.DrawShip(0x921B + (_e.Clock & 4), r.X, r.Y);
            for (int k = r.C; k > 0; k--)   // $03:B94A: the segments still waiting, at their places
            {
                var (x, y) = SegmentPlace87(r, k);
                Sprites?.DrawLargeAll(0x9223, x, y);
            }
        }
        if ((_e.Clock & 1) != 0)
            Sprites?.DrawShip(0x8C25 + (_e.Clock << 1 & 0x0C), (ushort)(r.X - (r.Vx << 2)), (ushort)(r.Y + 0x800));
        return After.Keep;
    }

    // $03:B243: segment k's place: the head's X with the table's low byte added to its high byte, Y high + the high byte
    // (the low byte of Y stays what the record held)
    private (ushort X, ushort Y) SegmentPlace87(ObjectRecord head, int k)
    {
        int offset = Word87(1 + 2 * k);
        ushort x = (ushort)(((head.X >> 8) + (offset & 0xFF) & 0xFF) << 8 | head.X & 0xFF);
        ushort yHigh = (ushort)((head.Y >> 8) + (offset >> 8) & 0xFF);
        return (x, (ushort)(yHigh << 8));
    }

    // $03:B21A: the next segment (from the pool's pointer): at its place, the head's type, hitbox $01:EED7, index = the count
    private int MakeSegment87(ObjectRecord head)
    {
        int s = _e.PoolB.Allocate();
        if (s < 0) return -1;
        var n = _e.PoolB.Slots[s];
        var (x, y) = SegmentPlace87(head, head.C);
        n.X = x;
        n.Y = (ushort)(y | n.Y & 0xFF);
        n.Kind = head.Kind;
        n.Mode = (ushort)Word87(1);
        n.A = 0xFFFF;
        n.B = head.C;
        head.C--;
        return s;
    }

    // $03:B84D: a segment swings with the head's angle (scaled by a sway between $70 and $7F); every 16 steps, 4 times, then
    // it drops a bomb (pool A type $10)
    private After Segment87(int slot, ObjectRecord r)
    {
        var head = _e.PoolB.Slots[(r.D - _e.PoolB.FirstAddress) / ObjectPool.RecordSize];
        if (head.Mode == 0)   // $02:BCC4: the head is gone (or not hittable yet): a small blast, no score
        {
            r.Kind = EnemySystem.SmallExplosion;
            r.Mode = 0;
            r.Vx = 0x1C;
            return After.Keep;
        }
        int a = (head.B + ((r.B & 1) == 0 ? 0x40 : 0)) << 1 & 0xFFFF;
        var (vx, vy) = _e.Tables.VelocityE329(a);
        int sway = r.E & 0x7F;
        ushort dy = EnemySystem.Multiply((ushort)(vy << 2), sway);
        int sum = dy + head.Y;
        r.Y = (((sum >> 16) + (dy >> 15)) & 1) != 0 ? (ushort)0xE000 : (ushort)sum;   // past the 16-bit range: hidden
        ushort dx = EnemySystem.Multiply((ushort)(vx << 3), sway);
        r.X = (ushort)(dx + head.X + Word87(2 * r.B));
        // the sway: +16 between $70 and $7F, its direction in bit 7 of +17
        int e = r.E & 0xFF, dir = r.E >> 8;
        bool flip;
        if ((dir & 0x80) == 0) { e = e + 1 & 0xFF; flip = (e & 0x80) != 0; if (flip) e = e - 1 & 0xFF; }
        else { e = e - 1 & 0xFF; flip = e < 0x70; }
        if (flip) dir ^= 0x80;
        r.E = (ushort)(dir << 8 | e);

        bool bombStep, drawCharge = true;
        if ((r.C & 0xFF00) == 0)
        {
            bombStep = (r.Vx & 0x2C) == 0;
            if (!bombStep) drawCharge = false;   // $03:B8C8: straight to the segment's own frame
        }
        else
        {
            int c = r.C - 1 & 0xFF;
            r.C = (ushort)(r.C & 0xFF00 | c);
            bombStep = c == 0;
        }
        if (bombStep)
        {
            int round = (r.C >> 8) + 1 & 0xFF;
            r.C = (ushort)(round << 8 | 0x10);
            if (round >= 4)
            {
                int s = _e.PoolA.Allocate();   // $03:B203
                if (s >= 0)
                {
                    var b = _e.PoolA.Slots[s];
                    b.Kind = 0x10;
                    b.X = r.X;
                    b.Y = r.Y;
                    b.Mode++;
                    b.Vx = 0;
                    b.Vy = 0x280;
                    if ((ushort)(b.Y + 0x400) >= b.Y) b.Y += 0x400;
                    b.E = 0x9237;
                    b.B = 0;
                    _e.Sounds.Add(0x1E);
                }
                r.C = 0;
                drawCharge = false;
            }
        }
        if (drawCharge && (_e.Clock & 1) == 0)
            Sprites?.DrawLargeAll(0x922B + ((r.C >> 8 & 3) << 2), r.X, (ushort)(r.Y + 0x400));
        Sprites?.DrawLargeAll(0x9223 + (_e.Clock & 4), r.X, r.Y);
        return After.Keep;
    }

    // type $84, $03:EA26: kind $0A, a ground crawler starting to the left (vx -$60); +14 is its heading (low byte the angle,
    // bit 15 and bit 7 flipped together every 64 blocked steps), +12 = 1 is not read by its step
    private void Init84(ScriptRecord record)
    {
        int s = _e.CreateOfKind(0x0A, record);
        if (s < 0) return;
        var r = _e.PoolB.Slots[s];
        r.Vx = 0xFFA0;
        r.Vy = 0;
        r.A = 0;      // sweep steps left
        r.C = 1;
        r.D = 0x0080;
    }

    // $03:EA4A: by chance (the random number's high byte 0) it starts a sweep of ground bullets ($01:F0F7 steps by difficulty);
    // it walks while the ground 8 units ahead is of kind 2, else it stays, turns its heading toward the ship (or away, by the
    // heading's bit 15) and takes the heading's velocity; drawn by the clock, $10 further on while blocked
    private After Step84(int slot, ObjectRecord r)
    {
        if (r.A == 0)
        {
            if ((_e.Rng.Next() & 0xFF) == 0)
            {
                r.A = (ushort)_sweep84[_e.Difficulty];
                r.E = r.D;   // the sweep's angle starts at the heading
            }
        }
        else
        {
            int before = r.A--;
            if ((before & 1) == 0)
            {
                r.E += 2;
                int word = (r.E & 0xFF) << 8 | r.D >> 8;   // the word at +15
                if ((word - 0x4000 & 0x8000) == 0) FireGroundBullet(r, r.E & 0xFF);   // angles $40-$BF only
            }
        }
        if (EnemySystem.TakeDamage(r)) return _e.Die(slot, r);
        int look = 0;
        ushort x1 = (ushort)(r.X + _e.Offsets.ShiftX), y1 = (ushort)(r.Y + _e.Offsets.ShiftY);
        ushort y2 = (ushort)(y1 + r.Vy);
        r.X = (ushort)(x1 + r.Vx);
        r.Y = (ushort)(y2 + 0x800);
        int ground = _e.GroundAt(r);   // $04:B732
        r.Y = y2;
        if (ground != 2)
        {
            look = 0x10;
            r.X = x1;
            r.Y = y1;
            int angle = _e.Angle(r.X >> 8, r.Y >> 8, _e.Ship.X >> 8, _e.Ship.Y >> 8);   // $03:B56F
            if ((r.D & 0x8000) != 0) angle ^= 0x80;
            int heading = r.D & 0xFF;
            heading = heading + (((angle - heading) & 0x80) != 0 ? -1 : 1) & 0xFF;
            r.D = (ushort)(r.D & 0xFF00 | heading);
            (r.Vx, r.Vy) = _e.Tables.VelocityBBAE(heading);   // $03:BDA7
            if (++r.B >= 0x40)
            {
                r.B = 0;
                r.D ^= 0x8080;
            }
        }
        if (r.Y >= 0xF000) return After.Free;
        Sprites?.DrawShip(0x92DB + (_e.Clock & 0x0C) + look, r.X, r.Y);
        return After.Keep;
    }

    // type $A2, $03:BC7A: kind $0A, nothing else set (it rides on the scenery)
    private void InitA2(ScriptRecord record) => _e.CreateOfKind(0x0A, record);

    // $03:BC8B: sound 3 when a hit leaves it alive; destroyed, it becomes a shockwave ($A6) instead of an explosion
    private After StepA2(int slot, ObjectRecord r)
    {
        if (r.Hit != 0)
        {
            if (EnemySystem.TakeDamage(r)) return _e.BecomeShockwave(slot, r, 0x40);
            _e.Sounds.Add(3);
        }
        _e.MoveWithScenery(r);   // $02:AEE9
        if (r.Y >= 0xF000) return After.Free;
        Sprites?.DrawLargeAll(0x9373 + (_e.Clock & 4), r.X, r.Y);
        return After.Keep;
    }


    // type $60, $05:E826: its own init (not $03:B613): hitbox $0C06, 16 hit points (scaled), X from the argument as placement
    // mode 8 computes it, Y = 0, no velocity, +0E = 0 (not triggered)
    private void Init60(ScriptRecord record)
    {
        int s = _e.PoolB.Allocate();   // $02:AEAD
        if (s < 0) return;
        var r = _e.PoolB.Slots[s];
        r.Kind = (ushort)record.Type;
        r.Mode = 0x0C06;
        r.Size = (byte)_e.ScaleHitPoints(0x10);
        r.Hit = 0;
        r.Y = 0;
        int v = ((2 * (record.Argument & 0xFF) - _e.ScrollPixels) & 0xFFFF) >> 1;
        r.X = (ushort)((v & 0xFF) << 8 | v >> 8);
        r.Vx = 0;
        r.Vy = 0;
        r.A = 0;
    }

    // $05:E862: rides on the scenery; once damaged below 8 hit points, or with the ship within $28 across and $20 up or down,
    // it shakes for $20 steps (drawn twice: a random frame and the still one) and then bursts into a ring of aimed-bullet
    // records ($05:E8DB) and dies as if shot (score and explosion); shot down, the same ring
    private After Step60(int slot, ObjectRecord r)
    {
        _e.MoveWithScenery(r);   // $02:AEE9
        if (r.Y >= 0xF000) return After.Free;
        if (r.Hit != 0)
        {
            if (EnemySystem.TakeDamage(r)) return Burst60(slot, r);
            _e.Sounds.Add(3);
        }
        if (r.A != 0)
        {
            if (--r.A == 0) return Burst60(slot, r);
            Sprites?.DrawLarge(0x928B + (_e.Rng.Next() & 0x0C), r.X, r.Y);   // $02:BC15, $02:B3E0
        }
        else if (r.Size < 8 || Near(r.X, _e.Ship.X, 0x2800) && Near(r.Y, _e.Ship.Y, 0x2000)) r.A = 0x20;
        Sprites?.DrawLarge(0x928B, r.X, r.Y);
        return After.Keep;

        static bool Near(ushort a, ushort b, int limit)
        {
            int d = (ushort)(a - b);
            if ((d & 0x8000) != 0) d = (ushort)-d;
            return d < limit;
        }
    }

    // $05:E8DB: pool-A type $5C + 1 records (the aimed bullet's type) from angle $60 round by $01:F9F7[difficulty] (low byte),
    // each from the record's position at the $02:BBC7 velocity with vy halved (signed); none where the pool is full
    private After Burst60(int slot, ObjectRecord r)
    {
        int step = _ring60[_e.Difficulty] & 0xFF, angle = 0x60;
        do
        {
            int s = _e.PoolA.Allocate();   // $02:AE71
            if (s >= 0)
            {
                var b = _e.PoolA.Slots[s];
                b.Kind = EnemySystem.AimedBullet;
                b.Mode = 1;
                b.X = r.X;
                b.Y = r.Y;
                var (vx, vy) = _e.Tables.VelocityE129(angle);
                b.Vx = vx;
                b.Vy = (ushort)((short)vy >> 1);
            }
            angle = angle + step & 0xFF;
        } while (angle != 0x60);
        return _e.Die(slot, r);
    }

    // type $8D, $03:B9FD: kind $11 (common init), 32 hit points (scaled), +0E = 0 (rising), +14 = the argument's high byte (bit 7:
    // it turns left), +10 = $80, +12 = 0
    private void Init8D(ScriptRecord record)
    {
        int s = _e.CreateOfKind(0x11, record);
        if (s < 0) return;
        var r = _e.PoolB.Slots[s];
        r.Size = (byte)_e.ScaleHitPoints(0x20);
        r.Hit = 0;
        r.A = 0;
        r.D = (ushort)(record.Argument >> 8 & 0xFF);
        r.B = 0x80;
        r.C = 0;
    }

    // $03:BA24: rides on the scenery until Y reaches $9000, then flies off sideways ($90 left or right by +14 bit 7) and up ($40),
    // with friction on vx and, while it would sink on screen, its vy pulled up by 2 (both on even counts of +10); above Y $4000 it
    // climbs (vy - 4); else, by the count +10, it picks a side (+12 = 1 or 2, by the clock) and 8 steps later fires a pool-A $26
    // from that side (not while X >= $8000), then waits $01:EEEB[difficulty] steps. Destroyed it becomes the shockwave ($03:BCBA)
    private After Step8D(int slot, ObjectRecord r)
    {
        if (r.A == 0)
        {
            if (r.Y >= 0x9000)
            {
                r.A++;
                r.B = 0x10;
                r.Vx = (r.D & 0x80) != 0 ? (ushort)0xFF70 : (ushort)0x0090;   // bit 15 of the word at +13
                r.Vy = 0xFFC0;
            }
            _e.MoveWithScenery(r);   // $02:AEE9 (no freeing on this path)
            return Hit8D(slot, r);
        }
        if (r.Y < 0x4000) r.Vy += 0xFFFC;
        else if (--r.B == 0)
        {
            if (r.C == 0)
            {
                r.C = (ushort)((_e.Clock & 1) + 1);
                r.B = 8;
            }
            else
            {
                if (r.X < 0x8000) Shoot8D(r);
                r.B = (ushort)(_timer8D[_e.Difficulty] & 0xFF);
                r.C = 0;
            }
        }
        int carry = 1;   // the count's LSR when odd
        if ((r.B & 1) == 0)
        {
            // friction: vx less ((vx << 2) >> 8), its high byte filled from vx bit 14 (the second ASL's carry)
            int shifted = r.Vx << 2 & 0xFFFF;
            int friction = ((r.Vx & 0x4000) != 0 ? 0xFF00 : 0) | shifted >> 8;
            r.Vx = (ushort)(r.Vx - friction);
            int onScreen = (r.Vy + _e.Offsets.ShiftY & 0xFFFF) + 0x20;
            carry = onScreen >> 16;
            if ((onScreen & 0x8000) == 0)
            {
                int vy = r.Vy + 0xFFFE;
                carry = vy >> 16;
                r.Vy = (ushort)vy;
            }
        }
        _e.MoveWithVelocity(r, carry);   // $02:AF18
        if (r.Y >= 0xF000) return After.Free;
        return Hit8D(slot, r);
    }

    // $03:BA78: a pool-A type $26 at the $01:EEEF[+12] offset (X high - 4 or + 4); its +0E: the shooter's Y high byte (A after
    // $03:B203) with $80 in the low byte when +12 is odd; falls at vy $80, 48 hit points (+04 word)
    private void Shoot8D(ObjectRecord r)
    {
        int s = _e.SpawnBullet(0x26, r);   // $03:B203
        if (s < 0) return;
        var b = _e.PoolA.Slots[s];
        b.A = (ushort)(r.Y & 0xFF00 | ((r.C & 1) != 0 ? 0x80 : 0));
        EnemySystem.PlaceAt(b, r, _shot8D[r.C]);   // $03:B243
        b.Vx = 0;
        b.Vy = 0x80;
        b.Size = 0x30;
        b.Hit = 0;
    }

    // $03:BAF3: damage (a surviving hit sounds 3; destroyed: the shockwave), drawn $923F + 4 x +12, and on odd steps its flame
    // $924B + (clock bit 1 x 4), both with $02:AFC8
    private After Hit8D(int slot, ObjectRecord r)
    {
        if (r.Hit != 0)
        {
            if (EnemySystem.TakeDamage(r)) return _e.BecomeShockwave(slot, r, 0x40);
            _e.Sounds.Add(3);
        }
        Sprites?.DrawShip((0x923F + (r.C << 2)) & 0xFFFF, r.X, r.Y);
        if ((_e.Clock & 1) != 0) Sprites?.DrawShip(0x924B + (_e.Clock << 1 & 4), r.X, r.Y);
        return After.Keep;
    }

    // type $77, $05:E783: its own init: hitbox $0C06, 2 hit points (scaled), X = argument x $80, Y = 0, vx = $80 - argument,
    // vy = $200, +0E = 0; +10 (its frame clock) is not set
    private void Init77(ScriptRecord record)
    {
        int s = _e.PoolB.Allocate();   // $02:AEAD
        if (s < 0) return;
        var r = _e.PoolB.Slots[s];
        r.Kind = (ushort)record.Type;
        r.Mode = 0x0C06;
        r.Size = (byte)_e.ScaleHitPoints(2);
        r.Hit = 0;
        int arg = record.Argument & 0xFF;
        r.X = (ushort)(arg << 7);
        r.Y = 0;
        r.Vx = (ushort)(0x80 - arg);
        r.Vy = 0x200;
        r.A = 0;
    }

    // $05:E7CB: thrown in, it slows by 8 a step until vy turns negative, then fires an aimed bullet ($02:C327) once and is pulled
    // back by 2 a step; freed off screen (Y >= $F000 or X >= $9000), destroyed by the death routine; drawn $91CF + (+10 & $0C),
    // +10 counting 0-19
    private After Step77(int slot, ObjectRecord r)
    {
        _e.MoveWithVelocity(r, 0);   // the pool loop's type x 3 addition leaves no carry
        if (r.Y >= 0xF000 || r.X >= 0x9000) return After.Free;
        if (r.Hit != 0 && EnemySystem.TakeDamage(r)) return _e.Die(slot, r);
        if (r.A == 0)
        {
            int vy = r.Vy - 8 & 0xFFFF;
            r.Vy = (ushort)vy;
            if ((vy & 0x8000) != 0)
            {
                r.A++;
                _e.Fire(r);
            }
        }
        else r.Vy += 2;
        int clock = r.B + 1 & 0xFFFF;
        if (clock >= 0x14) clock = 0;
        r.B = (ushort)clock;
        Sprites?.DrawShip(0x91CF + (clock & 0x0C), r.X, r.Y);
        return After.Keep;
    }

    // type $4F, $05:DEAF: its own init: hitbox $0C06, 2 hit points (scaled), X from the argument as placement mode 8 computes it,
    // Y = 0, vx $90 (left half of the screen) or $70, vy 0, +0E = 0 (state), +10 = 0 (clock), +12 = $13 (frame count), +14/+16 = 0
    private void Init4F(ScriptRecord record)
    {
        int s = _e.PoolB.Allocate();   // $02:AEAD
        if (s < 0) return;
        var r = _e.PoolB.Slots[s];
        r.Kind = (ushort)record.Type;
        r.Mode = 0x0C06;
        r.Size = (byte)_e.ScaleHitPoints(2);
        r.Hit = 0;
        int v = ((2 * (record.Argument & 0xFF) - _e.ScrollPixels) & 0xFFFF) >> 1;
        r.X = (ushort)((v & 0xFF) << 8 | v >> 8);
        r.Vx = r.X < 0x4000 ? (ushort)0x90 : (ushort)0x70;
        r.Y = 0;
        r.Vy = 0;
        r.A = 0;
        r.B = 0;
        r.C = 0x13;
        r.D = 0;
        r.E = 0;
    }

    // $05:DF09, by +0E: 0 ($DF1E) takes vy = half the cosine of vx's angle (+ $80) and +16 = the sine of it, then as 1; 1 ($DF37)
    // drops by (vy's low byte) x $01:F935[(+10 & $70) >> 4] a step and slides by +16 (+ the scenery's X shift only), turning back
    // on a ground tile ($00:E21C); when that table entry is 0 (after 96 steps), 2 ($DFC8): flies off at vx = +16 with the velocity
    // move, turning back on a ground tile, and can no longer be destroyed (the damage is taken, the result not looked at)
    private After Step4F(int slot, ObjectRecord r)
    {
        if (r.A == 2)
        {
            _e.MoveWithVelocity(r, 0);   // the dispatch's ASL leaves no carry
            if (_e.GroundAhead(r, 0)) r.Vx = (ushort)-r.Vx;
            if (r.Y >= 0xF000 || r.X >= 0x9000) return After.Free;
            EnemySystem.TakeDamage(r);
            r.B++;
            return Draw4F(r);
        }
        if (r.A == 0)
        {
            int cosine = _e.Tables.SineE129[((r.Vx ^ 0x80) + 0x40) & 0xFF];   // $02:BA63
            r.Vy = (ushort)((short)cosine >> 1);
            r.E = (ushort)_e.Tables.SineE129[r.Vx & 0xFF];                    // $02:BA67
            r.A++;
        }
        int drop = _drop4F[(r.B & 0x70) >> 4];
        r.Y = (ushort)(r.Y + (r.Vy & 0xFF) * drop);   // the multiplier $4202/$4203: vy's low byte, unsigned
        r.X = (ushort)(r.X + r.E + _e.Offsets.ShiftX);
        if (_e.GroundAhead(r, 0)) r.E = (ushort)-r.E;
        if (r.Y >= 0xF000) return After.Free;
        if (EnemySystem.TakeDamage(r)) return _e.Die(slot, r);
        r.B++;
        if (drop == 0)
        {
            r.A++;
            r.B = 0;
            r.Vx = r.E;
        }
        return Draw4F(r);
    }

    // drawn $9313 + (+12 & $1C) with $02:B3E0; +12 counts $13 down to 1
    private After Draw4F(ObjectRecord r)
    {
        Sprites?.DrawLarge(0x9313 + (r.C & 0x1C), r.X, r.Y);
        if (--r.C == 0) r.C = 0x13;
        return After.Keep;
    }

    // ---- type $8C: a ground turret drawn in BG1's tiles (no sprite), its shot pool A $2B and its wreck $8E ----

    // type $8C, $05:E281: its own init: hitbox $1018, 32 hit points (scaled), Y = $0400, +10 = the argument's low byte (tile
    // column x 4, bit 7 the right half), +0A = its high byte x $100 (non-zero: it faces right), X from the column (+ $18 facing
    // right, - $10 facing left) as placement mode 8 computes it, +12 = 7 or 1 (the picture shown), +0E = +14 = 0, +0C = its phase
    // from the counter $0850 (1-8), +16 = the tilemap word address of its picture (the row 7 lines above BG1's position $1E22)
    private void Init8C(ScriptRecord record)
    {
        int s = _e.PoolB.Allocate();   // $02:AEAD
        if (s < 0) return;
        var r = _e.PoolB.Slots[s];
        r.Kind = (ushort)record.Type;
        r.Mode = 0x1018;
        r.Size = (byte)_e.ScaleHitPoints(0x20);
        r.Hit = 0;
        r.Y = 0x0400;
        int column = record.Argument & 0xFF;
        r.B = (ushort)column;
        r.A = 0;
        r.D = 0;
        r.Vx = (ushort)(record.Argument & 0xFF00);
        r.C = (ushort)(r.Vx != 0 ? 7 : 1);
        int v = ((2 * (r.Vx != 0 ? column + 0x18 : column - 0x10) & 0xFFFF) - _e.ScrollPixels & 0xFFFF) >> 1;
        r.X = (ushort)((v & 0xFF) << 8 | v >> 8);
        if (++_e.PhaseCounter == 9) _e.PhaseCounter = 1;
        r.Vy = (ushort)_e.PhaseCounter;
        int top = _e.ScrollPosition - 7 & 0x1F8;
        r.E = (ushort)(((top >> 8) << 11 | (top & 0xFF) << 2) + ((column & 0x80) << 3) + ((column & 0x7F) >> 2));
    }

    // $05:E32F: rides on the scenery, freed at Y >= $A800; a surviving hit sounds 3. By +0E: 0 ($E364) picks the picture (+14)
    // from the angle to the ship (facing left 0-3 for angles up to $7F, facing right 5-8 for $80 up; angles past the side
    // count as its end) and goes on to 1. 1 ($E3F7, not while X >= $8000): on its phase step ((+0C ^ $D6) & 7 = 0) it draws
    // that picture into the tilemap, +12 = +14 and back to 0; on the other steps it may fire ($02:BC15 & $01:F954[difficulty]
    // = 0, low byte: a pool-A $2B, $05:E443)
    private After Step8C(int slot, ObjectRecord r)
    {
        _e.MoveWithScenery(r);   // $02:AEE9
        if (r.Y >= 0xA800) return After.Free;
        if (r.Hit != 0)
        {
            if (EnemySystem.TakeDamage(r)) return Destroy8C(r);
            _e.Sounds.Add(3);
        }
        if (r.A == 0)
        {
            r.A++;
            int angle = _e.AngleToShip(r);   // $02:BADB
            int picture;
            if (r.Vx != 0)
            {
                if ((angle & 0x80) == 0) angle = angle < 0x40 ? 0xFF : 0x81;
                picture = 5 + (angle < 0x90 ? 0 : angle < 0xB0 ? 1 : angle < 0xCC ? 2 : 3);
            }
            else
            {
                if ((angle & 0x80) != 0) angle = angle >= 0xC0 ? 0 : 0x7F;
                picture = angle < 0x3C ? 0 : angle < 0x50 ? 1 : angle < 0x70 ? 2 : 3;
            }
            r.D = (ushort)picture;
            return After.Keep;
        }
        if ((r.X & 0x8000) != 0) return After.Keep;
        if (((r.Vy ^ _e.Clock) & 7) != 0)
        {
            if ((_e.Rng.Next() & _fire8C[_e.Difficulty]) == 0) Fire8C(r);
            return After.Keep;
        }
        DrawPicture8C(r, r.D);
        r.A = 0;
        r.C = r.D;
        return After.Keep;
    }

    private void DrawPicture8C(ObjectRecord r, int picture) =>
        _e.DrawTilePicture(r.E, _tiles8C, _tiles8CFrames[picture] - 0x92EE);   // $02:F83F

    // $05:E443: a pool-A $2B at the offset $01:F958[+12] from the turret, +16 = the turret's +0A, +14 = +12 (one less from 5 on),
    // +10 = $01:F9CE (steps before its ground checks), at the angle $01:F97C[+12] (+12) with the $02:BBAE velocity, +0E = 0
    private void Fire8C(ObjectRecord r)
    {
        int s = _e.PoolA.Allocate();   // $02:AE71
        if (s < 0) return;
        var b = _e.PoolA.Slots[s];
        b.Kind = 0x2B;
        b.Mode = 1;
        int picture = r.C;
        b.X = (ushort)(r.X + _shot8C[2 * picture]);
        b.Y = (ushort)(r.Y + _shot8C[2 * picture + 1]);
        b.E = r.Vx;
        b.D = (ushort)(picture >= 5 ? picture - 1 : picture);
        b.B = (ushort)_timer2B[0];
        b.C = (ushort)_angles8C[picture];
        (b.Vx, b.Vy) = _e.Tables.VelocityBBAE(b.C);
        b.A = 0;
    }

    // $05:E507: it is destroyed only on its phase step (+0C - 1 = $D6 & 7); on other steps +04 = $FF00 (0 hit points and a
    // damage of $FF: destroyed again next step). Then the wrecked picture (9 facing right, else 4), 20 points, its wreck $8E
    // ($05:E54F), a large explosion ($05:E5B4), sound $45, and it is freed
    private After Destroy8C(ObjectRecord r)
    {
        if ((r.Vy - 1 & 0xFFFF) != (_e.Clock & 7))
        {
            r.Size = 0;
            r.Hit = 0xFF;
            return After.Keep;
        }
        DrawPicture8C(r, r.Vx != 0 ? 9 : 4);
        _e.AddScore(0x20);
        int s = _e.PoolB.Allocate();   // $02:AEAD
        if (s >= 0)
        {
            var w = _e.PoolB.Slots[s];
            w.Kind = 0x8E;
            w.Mode = 0;
            w.B = 7;
            w.C = 6;
            int picture = r.D;
            w.A = (ushort)picture;
            w.D = r.X;
            w.E = r.Y;
            w.X = (ushort)(_debris8E[4 * picture] + r.X);
            w.Y = (ushort)(_debris8E[4 * picture + 1] + r.Y);
            w.Vx = (ushort)_debris8E[4 * picture + 2];
            w.Vy = (ushort)_debris8E[4 * picture + 3];
        }
        s = _e.PoolB.Allocate();
        if (s >= 0)
        {
            var x = _e.PoolB.Slots[s];
            x.Kind = EnemySystem.LargeExplosion;   // $15 + $5C
            x.Mode = 0;
            x.Vx = 0x18;
            x.Y = (ushort)(r.Y + 0x1000);
            x.X = (ushort)(r.X + ((r.D & 0x0C) == 0 ? 0x0400 : 0xFC00));
        }
        _e.Sounds.Add(0x45);
        return After.Free;
    }

    // type $8E, $05:E5F2: type $8C's wreck: rides on the scenery; +10 counts 7 steps (drawn $8C25 + 4 x +10 with $02:B3E0 on
    // the other six), then it jumps by (+0A, +0C); freed after 6 jumps (+12)
    private After Step8E(int slot, ObjectRecord r)
    {
        _e.MoveWithScenery(r);   // $02:AEE9
        if (--r.B != 0)
        {
            Sprites?.DrawLarge(0x8C25 + (r.B << 2 & 0xFFFF), r.X, r.Y);
            return After.Keep;
        }
        if (--r.C == 0) return After.Free;
        r.B = 7;
        r.X = (ushort)(r.X + r.Vx);
        r.Y = (ushort)(r.Y + r.Vy);
        return After.Keep;
    }

    // pool A $2B, $05:E4B0: type $8C's shot: once its timer +10 has run out, the every-other-step ground check $02:8C63 frees it
    // on a ground tile; the velocity move (carry 0: the pool loop's and the check's), freed at Y >= $D000 or X >= $9000; +0E
    // counts; drawn $9367 + (+0E & 4) with $02:AFC8 after the timer, $936F with $02:B3E0 on even counts before
    private After Step2B(int slot, ObjectRecord r)
    {
        if (r.B == 0 || --r.B == 0)
        {
            if (_e.OverGroundAlternately(slot, r)) return After.Free;
        }
        _e.MoveWithVelocity(r, 0);
        if (r.Y >= 0xD000 || r.X >= 0x9000) return After.Free;
        r.A++;
        if (r.B == 0) Sprites?.DrawShip(0x9367 + (r.A & 4), r.X, r.Y);
        else if ((r.A & 1) == 0) Sprites?.DrawLarge(0x936F, r.X, r.Y);
        return After.Keep;
    }
}
