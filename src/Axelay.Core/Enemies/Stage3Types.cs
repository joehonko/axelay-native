using Axelay.Core.Objects;
using Axelay.Core.Stage;

namespace Axelay.Core.Enemies;

/// <summary>
/// Stage 3's enemy and bullet types (docs/stage3-findings.md section 4), ported one by one and checked by the stage 3 replay
/// (Stage3StageRunReplayTests). Top view like stage 1 (built beside <see cref="Stage1Types"/>, whose shared types - the aimed
/// bullet, debris, the explosions - it uses). Record fields as in <see cref="Stage1Types"/>.
/// </summary>
public sealed class Stage3Types
{
    private readonly EnemySystem _e;
    private readonly IReadOnlyList<int> _tilesC5, _paramsC5, _listsC5, _deltaC5;
    private readonly IReadOnlyList<int> _buildD8, _smallD8, _tilesD8;
    private readonly IReadOnlyList<int> _aimEE68, _podEF93, _pillarFA04;
    private readonly IReadOnlyList<int> _tilesD4;
    private ushort _counter0854, _counter0858;   // $0854 counts type $C5's pictures, $0858 numbers the records of $C5 and $D8
    private readonly ushort[] _registry0870 = new ushort[64];   // $0870: the $D8 record by its argument ($FFFF once destroyed)

    public Stage3Types(EnemySystem enemies)
    {
        _e = enemies;
        _tilesC5 = enemies.Data.Table("tilesC5");
        _paramsC5 = enemies.Data.Table("paramsC5");
        _listsC5 = enemies.Data.Table("listsC5");
        _deltaC5 = enemies.Data.Table("deltaC5");
        _buildD8 = enemies.Data.Table("buildD8");
        _smallD8 = enemies.Data.Table("smallD8");
        _tilesD8 = enemies.Data.Table("tilesD8");
        _aimEE68 = enemies.Data.Table("aimEE68");
        _podEF93 = enemies.Data.Table("podEF93");
        _pillarFA04 = enemies.Data.Table("pillarFA04");
        _tilesD4 = enemies.Data.Table("tilesD4");
        _e.RegisterInit(0xDB, InitDB);
        _e.RegisterEnemy(0xDB, StepDB);
        _e.RegisterBullet(0x3C, Step3C);
        _e.RegisterInit(0x52, Init52);
        _e.RegisterEnemy(0x52, Step52);
        _e.RegisterBullet(0x24, (_, _) => After.Keep);   // $02:C4F1: the pillar fills it
        _e.RegisterInit(0x4B, Init4B);
        _e.RegisterEnemy(0x4B, Step4B);
        _e.RegisterInit(0x38, Init38);
        _e.RegisterEnemy(0x38, Step38);
        _e.RegisterBullet(0x27, Step27);
        _e.RegisterInit(0xDF, InitDF);
        _e.RegisterInit(0xDD, InitDF);        // $03:C99B too: X from $1E24; $03:CA80: motion $03:CC1B
        _e.RegisterEnemy(0xDD, StepDF);
        _e.RegisterEnemy(0xDF, StepDF);
        _e.RegisterBullet(0x3F, Step3F);
        _e.RegisterInit(0xD8, InitD8);
        _e.RegisterEnemy(0xD8, StepD8);
        _e.RegisterEnemy(0xD9, StepD9);
        _e.RegisterInit(0xC5, InitC5);
        _e.RegisterEnemy(0xC5, StepC5);
        _e.RegisterInit(0xD4, InitD4);
        _e.RegisterEnemy(0xD4, StepD4);
        MidBoss = new Stage3MidBoss(enemies);
        Late = new Stage3LateTypes(enemies);
        Boss = new Stage3Boss(enemies);
    }

    /// <summary>The mid-boss $92 and its children (M5 step 12g).</summary>
    public Stage3MidBoss MidBoss { get; }

    /// <summary>The boss $41 and its parts (M5 step 12h-boss).</summary>
    public Stage3Boss Boss { get; }

    /// <summary>The types after the mid-boss (M5 step 12h).</summary>
    public Stage3LateTypes Late { get; }

    private SpriteList? Sprites => _e.Sprites;

    // ---- type $DB (pool B) and its bullet pool A $3C, $05:EAC4 / $EAEF, $02:8484 ----

    // $05:EAC4: no hitbox yet (+02 = 0), 16 scaled hit points, X as $05:F58F, Y = $C700, rising at +0C = $FB80, state +0E = 0,
    // +12 = the argument's high byte (0: drops pieces; else a rain of them and bars of light)
    private void InitDB(ScriptRecord record)
    {
        int s = _e.PoolB.Allocate();
        if (s < 0) return;
        var r = _e.PoolB.Slots[s];
        r.Kind = (ushort)record.Type;
        r.Mode = 0;
        r.Size = (byte)_e.ScaleHitPoints(0x10);
        r.Hit = 0;
        r.Y = 0xC700;
        int low = record.Argument & 0xFF;
        int v = (((2 * low - _e.ScrollPixels) & 0xFFFF) ^ 0x100) >> 1;
        r.X = (ushort)((v & 0xFF) << 8 | v >> 8);
        r.Vx = 0;
        r.Vy = 0xFB80;
        r.A = 0;
        r.C = (ushort)(record.Argument >> 8 & 0xFF);
    }

    // $05:EAEF: moves with the scenery and its velocity (no carry in), freed at Y $C800, damage as the others (its death has no
    // parts); the state in +0E: 0 rises to rest (hittable from then), 1 waits (+10 counts: pictures, and from 16 on makes pool-A
    // $3C pieces every 32 steps, or with +12 set a rain of them every 4 steps and bars of light), 2 falls, 3-5 other motions
    private After StepDB(int slot, ObjectRecord r)
    {
        _e.MoveWithVelocity(r, 0);
        if (r.Y >= 0xC800) return After.Free;
        bool hit = r.Hit != 0;
        if (EnemySystem.TakeDamage(r)) return _e.Die(slot, r);
        if (hit) _e.Sounds.Add(3);
        switch (r.A)
        {
            case 1: return StepDB1(r);
            case 2:
                r.Vy += 8;
                r.B++;
                if (r.B < 0x10)
                {
                    Sprites?.DrawShip(0xB613, r.X, r.Y);
                    return After.Keep;
                }
                Sprites?.DrawShip(0xB60F, r.X, r.Y);
                DrawCap(r);
                return After.Keep;
            case 3:
                Undo(r);
                if (--r.B == 0)
                {
                    r.A++;
                    r.B = 0x40;
                    r.Vy = 0xFE80;
                }
                Sprites?.DrawShip(0xB607, r.X, r.Y);
                return After.Keep;
            case 4:
                Undo(r);
                if (--r.B == 0)
                {
                    r.A++;
                    r.Vy = 0x200;
                    r.Mode = 0x0C06;
                }
                r.Vy += 8;
                Sprites?.DrawShip(r.B < 0x20 ? 0xB60F : 0xB60B, r.X, r.Y);
                return After.Keep;
            case 5:
                r.Vx = (ushort)(r.Vx + (((r.X - _e.Ship.X) & 0x8000) != 0 ? 8 : 0) - 4);   // $05:ED62
                Sprites?.DrawShip(0xB613, r.X, r.Y);
                DrawCap(r);
                return After.Keep;
            default:   // 0
                r.Vy += 0x10;
                if ((short)r.Vy >= 0)
                {
                    r.A++;
                    r.B = 0;
                    r.Vx = 0;
                    r.Vy = 0;
                    r.Mode = 0x0C06;
                }
                int def = r.Vy < 0xFE00 ? 0xB607 : r.Vy < 0xFF00 ? 0xB60B : 0xB60F;
                Sprites?.DrawShip(def, r.X, r.Y);
                return After.Keep;
        }
    }

    // $05:ECD6 / $ED0F: the scenery's half-shift taken back off (the arithmetic halving of $7C and $7A, negated, added)
    private void Undo(ObjectRecord r)
    {
        r.Y = (ushort)(r.Y - ((short)_e.Offsets.ShiftY >> 1));
        r.X = (ushort)(r.X - ((short)_e.Offsets.ShiftX >> 1));
    }

    // $05:ECB8 / $ED80: the cap picture drawn $600 above (frame by the clock)
    private void DrawCap(ObjectRecord r)
    {
        ushort y = r.Y;
        r.Y -= 0x600;
        Sprites?.DrawLarge(0xB62F + (_e.Clock & 4), r.X, r.Y);
        r.Y = y;
    }

    // $05:EB64: +10 counts; at $60 on to state 2; below 8 and from 8 to 15 pictures only; from 16: without +12 a piece (pool A $3C,
    // mode 1, to the side by +10 bit 5, at its Y) every 32 steps; with +12 sound $34 at 16, a piece falling from a random depth
    // every 4 steps, its picture and bars of light
    private After StepDB1(ObjectRecord r)
    {
        r.B++;
        if (r.B == 0x60)
        {
            r.A++;
            r.B = 0;
            DrawAlt(r);
            return After.Keep;
        }
        if (r.B < 8)
        {
            Sprites?.DrawShip(0xB613, r.X, r.Y);
            return After.Keep;
        }
        if (r.B < 0x10)
        {
            DrawAlt(r);
            return After.Keep;
        }
        if (r.C == 0)
        {
            if ((r.B & 0x1F) == 0)
            {
                int a = _e.PoolA.Allocate();   // $02:AE71
                if (a >= 0)
                {
                    var q = _e.PoolA.Slots[a];
                    q.Kind = 0x3C;
                    q.Mode = 1;
                    int w = ((r.B & 0x20) << 8) - 0x1000 & 0xFFFF;
                    int side = (short)w >> 1;   // CMP #$8000 / ROR: an arithmetic shift
                    q.X = (ushort)(r.X + side);
                    q.Y = r.Y;
                    q.Vx = q.Vy = q.A = q.B = 0;
                }
            }
            DrawAlt(r);
            return After.Keep;
        }
        if (r.B == 0x10) _e.Sounds.Add(0x34);
        if ((r.B & 3) == 0)
        {
            int a = _e.PoolA.Allocate();
            if (a >= 0)
            {
                var q = _e.PoolA.Slots[a];
                q.Kind = 0x3C;
                q.Mode = 1;
                q.X = r.X;
                q.Y = (ushort)((_e.Rng.Next() & 0x0FFF) + 0x1000 + r.Y);
                q.Vx = 0;
                q.Vy = 0x0C00;
                q.A = 0;
                q.B = 1;
            }
        }
        Sprites?.DrawShip(0xB61F + ((_e.Clock << 1) & 0xC), r.X, r.Y);
        ushort saved = r.Y;
        r.Y = (ushort)(_e.Tables.Perspective[r.Y >> 8] << 8);
        r.Y = (ushort)(r.Y + (_e.Rng.Next() & 0x0FFF));
        do
        {
            int picture = 0xB64B + ((_e.Rng.Next() & 3) << 3);
            Sprites?.DrawFlatAll(picture, r.X, r.Y >> 8);
            r.Y += 0x1000;
            Sprites?.DrawFlatAll(picture + 4, r.X, r.Y >> 8);
            r.Y += 0x1000;
        } while (r.Y < 0xE000);
        r.Y = saved;
        return After.Keep;
    }

    // $05:EC80: the waiting picture (frame by the clock)
    private void DrawAlt(ObjectRecord r) => Sprites?.DrawShip(0xB617 + ((_e.Clock << 2) & 4), r.X, r.Y);

    // pool A $3C, $02:8484: moves with the scenery and its velocity (no carry in), freed off screen (Y >= $D000 or X >= $9000);
    // with +10 set (a rain piece) nothing more; else +0E counts: below 8 it falls ($04 a step); to $200 it is pulled to the ship
    // (+/-8 on each velocity by which side it is on); after that it falls faster ($10 a step); a picture by the count
    private After Step3C(int slot, ObjectRecord r)
    {
        _e.MoveWithVelocity(r, 0);
        if (r.Y >= 0xD000 || r.X >= 0x9000) return After.Free;
        if (r.B != 0) return After.Keep;
        r.A++;
        if (r.A < 8)
        {
            r.Vy += 4;
            Sprites?.DrawLarge(0xB637, r.X, r.Y);
            return After.Keep;
        }
        if (r.A >= 0x200) r.Vy += 0x10;
        else
        {
            r.Vx = (ushort)(r.Vx + (((r.X - _e.Ship.X) & 0x8000) != 0 ? 0x10 : 0) - 8);
            r.Vy = (ushort)(r.Vy + (((r.Y - _e.Ship.Y) & 0x8000) != 0 ? 0x10 : 0) - 8);
        }
        Sprites?.DrawLarge(0xB637 + (r.A & 0xC), r.X, r.Y);
        return After.Keep;
    }

    // ---- type $52 (pool B, with a pool-A $24 record), $05:F3CE / $F42C ----

    // $05:F3CE: Y = the argument's high byte x 256, +0C = that + $3800 (the Y its picture is built from), +0A = the argument's low
    // byte x 256 (the picture's width), X as $05:F58F, +0E = 2 (rounds), +10 = +12 = 0, +14 = a pool-A record (type $24, mode 0:
    // passive, the pillar moves it along and sets its mode) if there is one free
    private void Init52(ScriptRecord record)
    {
        int s = _e.PoolB.Allocate();
        if (s < 0) return;
        var r = _e.PoolB.Slots[s];
        r.Kind = (ushort)record.Type;
        r.Mode = 0;
        r.Size = 0;
        r.Hit = 0;
        int low = record.Argument & 0xFF, high = record.Argument >> 8 & 0xFF;
        r.Y = (ushort)(high << 8);
        r.Vy = (ushort)(r.Y + 0x3800);
        r.Vx = (ushort)(low << 8);
        int v = (((2 * low - _e.ScrollPixels) & 0xFFFF) ^ 0x100) >> 1;
        r.X = (ushort)((v & 0xFF) << 8 | v >> 8);
        r.A = 2;
        r.B = 0;
        r.C = 0;
        r.D = 0;
        int a = _e.PoolA.Allocate();   // $02:AE71
        if (a < 0) return;
        var q = _e.PoolA.Slots[a];
        q.Kind = 0x24;
        q.Mode = 0;
        r.D = (ushort)_e.PoolA.AddressOf(a);
    }

    // $05:F42C: moves with the scenery (+0C with BG2's shift, freed with its pool-A record at +0C >= $D000); its pool-A record is
    // kept at its position; +12 counts up by 3 to $F0, then it counts by 3 (mode 3 in the pool-A record, a picture drawn) +10 to
    // $F0, and starts again, for +0E rounds. Drawn as rows of pictures every $20 steps of +12 down to +10, from its X and Y
    // reached through the multiplication unit ($4202-$4216), unless the sum $F4A3.. is negative; the record's position is put back
    private After Step52(int slot, ObjectRecord r)
    {
        _e.MoveWithScenery(r);
        ObjectRecord? q = r.D != 0 ? _e.PoolA.Slots[(r.D - _e.PoolA.AddressOf(0)) / 24] : null;
        if (q != null)
        {
            q.X = r.X;
            q.Y = r.Y;
        }
        r.Vy = (ushort)(r.Vy + _e.Offsets.Bg2Shift);
        if (r.Vy >= 0xD000) return FreePillar(q);
        if (r.C < 0xF0) r.C += 3;
        else
        {
            r.C = (ushort)((r.C + 3 & 0xFF) | 0xF0);
            Sprites?.DrawLarge(0xB693 + (_e.Clock & 4), r.X, r.Y);   // $02:B3E0
            if (q != null) q.Mode = 3;
            r.B += 3;
            if (r.B >= 0xF0)
            {
                if (--r.A == 0) return FreePillar(q);
                r.B = 0;
                r.C = 0;
                if (q != null) q.Mode = 0;
            }
        }
        int half = r.Vx >> 8 >> 1;
        int test = (-((_e.ScrollPixels & 0xFF) >> 2) + half + 0x20) & 0xFF;
        if ((test & 0x80) != 0) return After.Keep;
        DrawPillar(r);
        return After.Keep;
    }

    private static After FreePillar(ObjectRecord? q)
    {
        q?.Free();
        return After.Free;
    }

    // $05:F4B9: from the row at +12 down to +10 in steps of $20, each at a spot made with the multiplication unit: X = a x width +
    // (255 - row) x 32 - a x ($59 / 2) with a = row / 2 | $80; Y = +0C +/- row x (Y high - +0C high); a picture by the table
    // ($01:FA04 by the row's high nibble) plus frame (clock & 4); the record's position is restored after
    private void DrawPillar(ObjectRecord r)
    {
        ushort x = r.X, y = r.Y;
        int row = r.C;
        int height = (byte)((r.Y >> 8) - (r.Vy >> 8));
        int frame = _e.Clock & 4;
        while (true)
        {
            int d = (0xFF - row) & 0xFFFF;
            int offset = ((d & 0xFF) << 8 | d >> 8) >> 3;
            int a = (row & 0xFF) >> 1 | 0x80;
            r.X = (ushort)(a * (r.Vx >> 8) + offset - a * ((_e.ScrollPixels & 0xFF) >> 1));
            r.Y = (ushort)((height & 0x80) == 0 ? r.Vy + (row & 0xFF) * height : r.Vy - (row & 0xFF) * (-height & 0xFF));
            int word = Word(_pillarFA04, (row & 0xF0) >> 3);
            if ((word & 0x8000) != 0) Sprites?.DrawPart(word + frame, r.X, r.Y);   // $05:F548: a definition + frame, $02:B42C
            else Sprites?.DrawBullet(word + 0x8000 + frame, r.X, r.Y, 1);   // $02:B565
            row = row - 0x20 & 0xFFFF;
            int diff = row - r.B & 0xFFFF;
            if (diff == 0 || (diff & 0x8000) != 0) break;
        }
        r.X = x;
        r.Y = y;
    }

    // ---- type $4B (pool B), $05:F1A7 / $F229 ----

    // $01:B43B: 16 one-piece definitions, 4 bytes apart, one per direction of the parts' line
    private const int PartPictures = 0xB43B;

    // $05:F1A7: with at least 4 free pool-B records (counted from the allocator's pointer, $02:AECB) it takes the first and
    // three more for its parts (kind $01, hitbox $0C06, 255 hit points, at its position; $05:F20F), their addresses in +12/+14/+16.
    // Hitbox $140A, 8 scaled hit points, X from the argument's low byte ($05:F58F: (2 x low - scroll) xor $100, halved, bytes
    // swapped), Y = $2000, +0A (the angle) = 0, +0C (its step) = the argument's high byte sign-extended
    private void Init4B(ScriptRecord record)
    {
        int free = 0;
        for (int k = _e.PoolB.Pointer; k < _e.PoolB.Count; k++) if (_e.PoolB.Slots[k].IsFree) free++;   // $02:AECB
        if (free < 4) return;
        int s = _e.PoolB.Allocate();
        if (s < 0) return;
        var r = _e.PoolB.Slots[s];
        r.Kind = (ushort)record.Type;
        r.Mode = 0x140A;
        r.Size = (byte)_e.ScaleHitPoints(8);
        r.Hit = 0;
        int low = record.Argument & 0xFF, high = record.Argument >> 8 & 0xFF;
        int v = (((2 * low - _e.ScrollPixels) & 0xFFFF) ^ 0x100) >> 1;
        r.X = (ushort)((v & 0xFF) << 8 | v >> 8);
        r.Y = 0x2000;
        r.Vx = 0;
        r.Vy = (ushort)((high & 0x80) != 0 ? high | 0xFF00 : high);
        for (int part = 0; part < 3; part++)
        {
            int p = _e.PoolB.Allocate();
            if (p < 0) return;
            var q = _e.PoolB.Slots[p];
            q.Kind = 1;
            q.Mode = 0x0C06;
            q.Size = 0xFF;
            q.Hit = 0;
            q.X = r.X;
            q.Y = r.Y;
            ushort address = (ushort)_e.PoolB.AddressOf(p);
            if (part == 0) r.C = address; else if (part == 1) r.D = address; else r.E = address;
        }
    }

    // $05:F229: moves with the scenery, freed with its parts at Y $C800; damage as the others, destroyed: the parts are freed
    // and its death ($02:BC56); then its picture and the three parts, placed round it at the angle in +0A, which then goes on
    // by +0C + 1
    private After Step4B(int slot, ObjectRecord r)
    {
        _e.MoveWithScenery(r);
        if (r.Y >= 0xC800)
        {
            FreeParts(r);
            return After.Free;
        }
        bool hit = r.Hit != 0;
        if (EnemySystem.TakeDamage(r))
        {
            FreeParts(r);
            return _e.Die(slot, r);
        }
        if (hit) _e.Sounds.Add(3);
        Sprites?.DrawShip(0xB437, r.X, r.Y);
        PlacePart(r, r.C);
        PlacePart(r, r.D);
        PlacePart(r, r.E);
        r.Vx = (ushort)(r.Vx + r.Vy + 1);
        return After.Keep;
    }

    private void FreeParts(ObjectRecord r)
    {
        foreach (ushort address in new[] { r.C, r.D, r.E })
            _e.PoolB.Slots[(address - _e.PoolB.AddressOf(0)) / 24].Free();
    }

    // $05:F268: one part at the parent's position, the angle 85 on; the part's own spot moves along a line of five steps of
    // the angle's vector ($02:BC02: vx = $90, vy = $92, halved here), a sprite at each ($02:B430, whose carry the arithmetic goes
    // on with); on an odd clock the part stays at the line's far end (negative vy: 5th spot; else the 3rd spot), else it goes
    // back to the spot the line passed halfway
    private void PlacePart(ObjectRecord parent, ushort address)
    {
        var p = _e.PoolB.Slots[(address - _e.PoolB.AddressOf(0)) / 24];
        using var owner = Sprites?.Borrow(SpritePool.Enemies, (address - _e.PoolB.AddressOf(0)) / 24, p.Kind);
        p.X = parent.X;
        p.Y = parent.Y;
        parent.Vx = (ushort)(parent.Vx + 0x55);
        var (v90, raw92) = _e.Tables.VelocityE329(parent.Vx & 0xFF);
        int v92 = (short)raw92 >> 1 & 0xFFFF;
        int picture = PartPictures + (((parent.Vx + 8) & 0xF0) >> 2);   // $05:F27F: one of 16 by the angle
        int Draw() => Sprites?.DrawPart(picture, p.X, p.Y) ?? 1;
        int c;
        if ((raw92 & 0x8000) != 0)
        {
            c = raw92 & 1;
            for (int i = 1; i <= 5; i++)
            {
                int lo = p.X + v90 + c;
                c = lo >> 16 & 1;
                p.X = (ushort)lo;
                p.Y = (ushort)(p.Y + v92 + c);
                if (i == 3)
                {
                    p.Vx = p.X;
                    p.Vy = p.Y;
                }
                c = Draw();
            }
            if ((_e.Clock & 1) == 0)
            {
                p.X = p.Vx;
                p.Y = p.Vy;
            }
            return;
        }
        int x = p.X + (6 * v90 & 0xFFFF);
        p.X = (ushort)x;
        p.Vx = p.X;
        int y = p.Y + (6 * v92 & 0xFFFF);
        c = y >> 16 & 1;
        p.Y = (ushort)y;
        p.Vy = p.Y;
        for (int i = 1; i <= 5; i++)
        {
            int lo = p.X - v90 - (1 - c);
            c = lo >= 0 ? 1 : 0;
            p.X = (ushort)lo;
            int hi = p.Y - v92 - (1 - c);
            p.Y = (ushort)hi;
            if (i == 3)
            {
                p.A = p.X;
                p.B = p.Y;
            }
            c = Draw();
        }
        if ((_e.Clock & 1) != 0)
        {
            p.X = p.A;
            p.Y = p.B;
        }
        else
        {
            p.X = p.Vx;
            p.Y = p.Vy;
        }
    }

    // ---- pool B ----

    // type $C5, $02:CF8B: a piece of scenery that rewrites BG1 tiles (no sprite, not hittable): its own init. +10 = the argument's
    // low byte (tile column x 4, bit 7 the right half), X = (2 x that - $1E20) / 2 bytes swapped (+$1000 unless the entry's flag 2
    // is set), Y = $1000, +14 = the tilemap word address of its row ($02:CF49 from the record's position), +16 = the counter $0858
    // (then up one), +12 = the entry's flags (high byte) and the argument's high byte; entry = $1F:FD83 by that byte (three
    // bytes: flags, +0A the address step of the clearing, +0C the rounds). +0E = 0 (state), +10 = $20
    private void InitC5(ScriptRecord record)
    {
        int s = _e.PoolB.Allocate();   // $02:AEAD
        if (s < 0) return;
        var r = _e.PoolB.Slots[s];
        int low = record.Argument & 0xFF, high = record.Argument >> 8 & 0xFF;
        r.Kind = (ushort)record.Type;
        r.Mode = 0;
        r.Size = 0;
        r.Hit = 0;
        r.B = (ushort)low;
        int v = ((2 * low - (record.Type == 0xDD ? _e.ScrollHalf : _e.ScrollPixels)) & 0xFFFF) >> 1;   // $03:C9AA: type $DD takes $1E24
        r.X = (ushort)((v & 0xFF) << 8 | v >> 8);
        r.D = (ushort)RowAddress(record.TriggerWord, low);   // $02:CF49
        r.E = _counter0858++;
        int entry = (_paramsC5[2 * high] | _paramsC5[2 * high + 1] << 8) - 0xFD83;
        int flags = _paramsC5[entry];
        r.Vx = (ushort)_paramsC5[entry + 1];
        r.Vy = (ushort)_paramsC5[entry + 2];
        r.C = (ushort)(flags << 8 | high);
        if ((flags & 2) == 0) r.X += 0x1000;
        r.Y = 0x1000;
        r.A = 0;
        r.B = 0x20;
    }

    // $02:D029: moves with the scenery, freed at Y $B800, idle while X is on the left half; states in +0E: 0 waits for the ship
    // within $2000 of it both ways; 1 draws its picture ($05:A5DC table: nibble x 8 + ($0854 & 3) x 2) on the steps where
    // (clock ^ +16) & 7 = 0 and, after $20 steps, moves its row on (state 2, +10 = 4); 2 on those steps draws a picture, then
    // writes a tile list ($02:F91F) one step away and counts +0C down (freed at 0); 3 waits 4 steps and moves its row on, back to 2
    private After StepC5(int slot, ObjectRecord r)
    {
        _e.MoveWithScenery(r);
        if (r.Y >= 0xB800) return After.Free;
        if ((short)r.X < 0) return After.Keep;
        int nibble = r.C >> 8 & 0xF;
        switch (r.A)
        {
            case 0:
                if (Distance(r.X, _e.Ship.X) >= 0x2000 || Distance(r.Y, _e.Ship.Y) >= 0x2000) break;
                r.A++;
                break;
            case 1:
                if ((_e.Clock & 7) == (r.E & 7)) DrawPicture(r, nibble);
                if (--r.B == 0)
                {
                    r.B = 4;
                    r.A++;
                    r.D = MoveRow(r);
                }
                break;
            case 2:
                if ((_e.Clock & 7) != (r.E & 7)) break;
                DrawPicture(r, nibble);
                int address = nibble < 2 ? Up(r.D, r.Vx) : Down(r.D, r.Vx);
                int list = _listsC5[2 * nibble] | _listsC5[2 * nibble + 1] << 8;
                _e.DrawTileList(address, _listsC5, list - 0xFDBF);
                if (--r.Vy == 0) return After.Free;
                r.A++;
                break;
            case 3:
                if (--r.B != 0) break;
                r.A--;
                r.B = 4;
                r.D = MoveRow(r);
                break;
        }
        return After.Keep;
    }

    private static int Distance(ushort a, ushort b)
    {
        int d = (ushort)(a - b);
        if ((d & 0x8000) != 0) d = (ushort)-d;
        return d;
    }

    // $02:D0A0 / $02:D12B: the next of the four pictures of the nibble at the record's row address
    private void DrawPicture(ObjectRecord r, int nibble)
    {
        _counter0854++;
        int at = (nibble << 3) + ((_counter0854 & 3) << 1);
        int picture = _tilesC5[at] | _tilesC5[at + 1] << 8;
        _e.DrawTilePicture(r.D, _tilesC5, picture - 0xA5DC);
    }

    // $02:D0D5: the row address one step on (down, or up when the flags have bit 1 of the high nibble set)
    private ushort MoveRow(ObjectRecord r)
    {
        int step = _deltaC5[r.C >> 8 & 0xF];
        return (ushort)((r.C & 0x0200) == 0 ? Down(r.D, step) : Up(r.D, step));
    }

    // type $D8, $02:CC5E: a building that falls apart in BG1's tiles. Its own init: hitbox $0C0A, 32 hit points (unscaled until
    // +0C, $40, has counted down), +10 = the argument's low byte, X = (2 x (+10 + $10) - $1E20) / 2 bytes swapped, +14 = the row
    // address as $C5's ($02:CF49), +12 = the argument's high byte (the building), +16 = the counter $0858, Y = $0800; it
    // registers itself in $0870 by +12
    private void InitD8(ScriptRecord record)
    {
        int s = _e.PoolB.Allocate();   // $02:AEAD
        if (s < 0) return;
        var r = _e.PoolB.Slots[s];
        int low = record.Argument & 0xFF;
        r.Kind = (ushort)record.Type;
        r.Mode = 0x0C0A;
        r.Size = 0x20;
        r.Hit = 0;
        r.B = (ushort)low;
        int v = ((2 * (low + 0x10) - _e.ScrollPixels) & 0xFFFF) >> 1;
        r.X = (ushort)((v & 0xFF) << 8 | v >> 8);
        r.D = (ushort)RowAddress(record.TriggerWord, low);
        r.Vy = 0x40;
        r.C = (ushort)(record.Argument >> 8 & 0xFF);
        r.E = _counter0858++;
        _registry0870[r.C & 63] = (ushort)_e.PoolB.AddressOf(s);
        r.Vx = 0;
        r.Y = 0x0800;
        r.A = 0;
    }

    // $02:D029 -> $02:CCC1: state 0 (+0E): hittable; the count-down in +0C keeps the hit points full; hit and surviving: sound 3;
    // destroyed: state 1, sound $45, a large blast above it ($02:CAB2), 1000 points, and $FFFF in $0870. States 1-3 take the
    // building apart (below)
    private After StepD8(int slot, ObjectRecord r)
    {
        if (r.A != 0) return StepD8Collapse(r);
        if (r.Vy != 0)
        {
            r.Vy--;
            r.Size = (byte)_e.ScaleHitPoints(0x20);
            r.Hit = 0;
        }
        _e.MoveWithScenery(r);
        if (r.Y >= 0xB000) return After.Free;
        bool hit = r.Hit != 0;
        if (EnemySystem.TakeDamage(r))
        {
            r.A++;
            _e.Sounds.Add(0x45);
            BlastAbove(r);
            _e.AddScore(0x0100);
            _registry0870[r.C & 63] = 0xFFFF;
        }
        else if (hit) _e.Sounds.Add(3);
        return After.Keep;
    }

    // $02:CAB2: a type $15 record (the large blast) 16 rows above, +0A = $18
    private void BlastAbove(ObjectRecord r)
    {
        int s = _e.PoolB.Allocate();   // $02:AEAD
        if (s < 0) return;
        var b = _e.PoolB.Slots[s];
        b.Kind = 0x15;
        b.Mode = 0;
        b.Size = 0;
        b.Hit = 0;
        b.X = r.X;
        b.Y = (ushort)(r.Y - 0x1000);
        b.Vx = 0x18;
    }

    // $02:CD1C: the wreck moves with the scenery and is freed when X (left in A by $02:AEE9) is $B000 or more; drawn with the first
    // piece of $8C25; on the steps whose parity is +16's it runs the collapse script ($1F:FCC9 + building x 2, read from +0A on)
    private After StepD8Collapse(ObjectRecord r)
    {
        _e.MoveWithScenery(r);
        if (r.X >= 0xB000) return After.Free;
        Sprites?.DrawLarge(0x8C25, r.X, r.Y);
        if ((r.E & 1) != (_e.Clock & 1)) return After.Keep;
        int pointer = Pointer(r);
        switch (r.A)
        {
            case 1:   // $02:CD71: the first blank pattern at the row address
                r.Vy = r.D;
                _e.ClearTileRows(r.D, _buildD8, Word(_buildD8, 0xFD3D - 0xFCC9 + 2 * _buildD8[pointer - 0xFCC9]) - 0xFCC9);
                r.Vx++;
                r.A++;
                NextPair(r, pointer);
                return After.Keep;
            case 2:   // $02:CDCB: pieces fall off (children $D9) and the tiles of the step before are blanked
            {
                if ((r.B & 0xFF00) == 0) { r.A++; return After.Keep; }
                int dependency = _buildD8[pointer + 1 - 0xFCC9];
                if (dependency == 0xFE || _registry0870[dependency & 63] != 0xFFFF) SpawnD9(r);
                int low = r.B & 0xFF;
                int step = _smallD8[0x14 + low];
                r.Vy = (ushort)((low & 2) == 0 ? Up(r.Vy, step) : Down(r.Vy, step));
                _e.ClearTileRows(r.Vy, _buildD8, Word(_buildD8, 0xFD4B - 0xFCC9 + 2 * low) - 0xFCC9);
                int left = (r.B >> 8) - 1;
                if (left == 0) r.A++;
                else r.B = (ushort)(left << 8 | low);
                return After.Keep;
            }
            case 3:   // $02:CE56: the next picture (or blank) at the row address, then on to the next pair of the script
            {
                int flags = _buildD8[pointer - 0xFCC9];
                int nibble = flags & 0xF;
                int step = _smallD8[0x18 + nibble];
                r.Vy = (ushort)((flags & 2) == 0 ? Up(r.Vy, step) : Down(r.Vy, step));
                int blank = Word(_buildD8, 0xFD63 - 0xFCC9 + 2 * nibble) - 0xFCC9;
                if ((flags & 0x10) == 0) _e.ClearTileRows(r.Vy, _buildD8, blank);
                else
                {
                    int dependency = _buildD8[pointer + 1 - 0xFCC9];
                    if (dependency == 0xFE || _registry0870[dependency & 63] != 0xFFFF)
                    {
                        int table = dependency == 0xFE ? 0x9EC6 : 0x9E7E;
                        int picture = Word(_tilesD8, table - 0x9E7E + 2 * nibble);
                        _e.DrawTilePicture(r.Vy, _tilesD8, picture - 0x9E7E);
                    }
                    else _e.ClearTileRows(r.Vy, _buildD8, blank);
                }
                if (_buildD8[pointer + 2 - 0xFCC9] == 0xFF) return After.Free;
                r.Vx += 2;
                r.A--;
                NextPair(r, pointer + 1);
                return After.Keep;
            }
        }
        return After.Keep;
    }

    // $02:CD5C: the script pointer: the building's script ($1F:FCC9 + 2 x +12) plus +0A
    private int Pointer(ObjectRecord r) => Word(_buildD8, 2 * r.C) + r.Vx;

    private static int Word(IReadOnlyList<int> table, int at) => table[at] | table[at + 1] << 8;

    // $02:CF20 and $02:CD99 with $085A = <paramref name="at"/>: +0C = the row address (three tiles further when the script byte
    // after it is neither 0 nor 3), then the next pair of bytes: +10 = both (count in the high byte), +16's high byte = the count, +0A + 2
    private void NextPair(ObjectRecord r, int at)
    {
        int a0 = r.D;
        int next = _buildD8[at + 1 - 0xFCC9];
        if (next != 0 && next != 3) a0 = Down(r.D, 3);
        r.Vy = (ushort)a0;
        int low = next, high = _buildD8[at + 2 - 0xFCC9] << 8;
        r.B = (ushort)(low | high);
        r.Vx += 2;
        r.E = (ushort)(r.E & 0xFF | high);
    }

    // $02:CADF: a piece (type $D9) beside the wreck: +0E = $80, X as it, Y $800 above, +10 = +10, +0C = $01:EB28 by the
    // low byte, +12/+14 its velocity ($EB2C + 4 x the byte), and moved on by (count left - count) steps of twice that
    private void SpawnD9(ObjectRecord parent)
    {
        int s = _e.PoolB.Allocate();   // $02:AEAD
        if (s < 0) return;
        var n = _e.PoolB.Slots[s];
        n.Kind = 0xD9;
        n.Mode = 0;
        n.Size = 0;
        n.Hit = 0;
        n.A = 0x80;
        n.Vx = 0;
        n.X = parent.X;
        n.Y = (ushort)(parent.Y - 0x0800);
        n.B = parent.B;
        int low = parent.B & 0xFF;
        n.Vy = (ushort)_smallD8[low];
        n.C = (ushort)Word(_smallD8, 4 + 4 * low);
        n.D = (ushort)Word(_smallD8, 6 + 4 * low);
        int rounds = (ushort)((parent.E >> 8) - (n.B >> 8));
        n.E = (ushort)rounds;
        if (rounds == 0) return;
        int dx = (ushort)(2 * n.C), dy = (ushort)(2 * n.D);
        do
        {
            n.X = (ushort)(n.X + dx);
            n.Y = (ushort)(n.Y + dy);
        }
        while (--n.E != 0);
    }

    // type $D9, $02:CB7A: a piece thrown off: for $18 updates it flies three steps ahead of itself each update (the trail is
    // drawn, +10/+16 keep the last step), then falls (Y + $80 a step, X with the scenery) for 64 updates, then spins down
    // for 63 more (one bare piece by $02:B565, 12ae) and is freed
    private After StepD9(int slot, ObjectRecord r)
    {
        if (r.Vx != 0x18)
        {
            r.Vx++;
            Sprites?.DrawLarge(0x8C25 + (r.Vx & 0x1C), r.X, r.Y);
            ushort x = r.X, y = r.Y;
            int a2 = r.Vx;
            for (int a0 = 3; a0 > 0; a0--, a2++)
            {
                r.X = (ushort)(r.X + r.C + _e.Offsets.ShiftX);
                r.B = r.X;
                r.Y = (ushort)(r.Y + r.D + _e.Offsets.ShiftY);
                r.E = r.Y;
                Sprites?.DrawLarge(0x8C25 + (a2 & 0x1C), r.X, r.Y);
                if (a0 == 2) Sprites?.DrawShip(0xB5EB + r.Vy, r.X, r.Y);
            }
            r.X = x;
            r.Y = y;
            return After.Keep;
        }
        if ((r.A & 0x8000) == 0)
        {
            r.B = (ushort)(r.B + _e.Offsets.ShiftX);
            r.X = r.B;
            r.E = (ushort)(r.E + _e.Offsets.ShiftY + 0x80);
            r.Y = r.E;
            if (r.Y >= 0xF000) return After.Free;
            if (r.A >= 0x40)
            {
                Sprites?.DrawShip(0xB5D7 + ((r.A - 0x40 & 0xF0) >> 2) + r.Vy, r.X, r.Y);
                if (--r.A == 0) r.A = 0x8030;
                return After.Keep;
            }
        }
        // $02:CC3C: the spin, one bare piece through $02:B565 (the table $01:E0E1 points at the pieces $E0F1-$E0FD; carry clear)
        Sprites?.DrawBullet(0xE0F1 + ((r.A & 0xF0) >> 2), r.X, r.Y, 0);
        r.A--;
        return (r.A & 0xFF) == 0 ? After.Free : After.Keep;
    }


    // ---- type $DF (and its bullet, pool A $3F) ----

    // $03:C99B: a gun pod; from the end of pool B ($03:FB14). Type, X from the argument's low byte (2 x it - $1E20, halved, bytes
    // swapped), Y = the argument's high byte x 256, +10 = 1, +14 = $100 (1 when bit 0 of the high byte is set; negative: no shots),
    // 16 scaled hit points, +16 = the picture base $B4D7 (stage 4 differs). +02 stays what the slot held (a freed one: 0)
    private void InitDF(ScriptRecord record)
    {
        int s = _e.PoolB.AllocateFromEnd();
        if (s < 0) return;
        var r = _e.PoolB.Slots[s];
        int low = record.Argument & 0xFF, high = record.Argument >> 8 & 0xFF;
        r.Kind = (ushort)record.Type;
        int v = ((2 * low - (record.Type == 0xDD ? _e.ScrollHalf : _e.ScrollPixels)) & 0xFFFF) >> 1;   // $03:C9AA: type $DD takes $1E24
        r.X = (ushort)((v & 0xFF) << 8 | v >> 8);
        r.Vx = 0;
        r.Vy = 0;
        r.A = 0;
        r.Y = (ushort)(high << 8);
        r.B = 1;
        r.D = (ushort)((high & 1) != 0 ? 1 : 0x100);
        r.Size = (byte)_e.ScaleHitPoints(0x10);
        r.Hit = 0;
        r.E = 0xB4D7;
    }

    // $03:CA73: moves with the scenery and its velocity; damaged: sound 3, destroyed: state $FF and its death ($03:CA20 -> $02:BC56);
    // freed at Y $D000. +0E: 0 waits (+10 steps), 1 grows (frames $30+), 2 holds (frames $10+, hittable) and aims, 3 fires
    // every $20 steps and back to 2 (aim: $03:CB13); every drawing counts +14 down
    private After StepDF(int slot, ObjectRecord r)
    {
        if (r.Kind == 0xDD)   // $03:CA80 -> $03:CC1B: half the sideways shift (arithmetic), BG2's shift instead of the vertical one
        {
            r.X = (ushort)(r.X + ((short)_e.Offsets.ShiftX >> 1) + r.Vx);
            r.Y = (ushort)(r.Y + _e.Offsets.Bg2Shift + r.Vy);
        }
        else
        {
            r.X = (ushort)(r.X + _e.Offsets.ShiftX + r.Vx);   // $03:CC38
            r.Y = (ushort)(r.Y + _e.Offsets.ShiftY + r.Vy);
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
        int frame;
        switch (r.A)
        {
            case 0:
                if (--r.B == 0) r.A++;
                return After.Keep;
            case 1:
            {
                r.B++;
                int t = r.B >> 2 & 0x0C;
                if (t < 0x0C) { frame = t + 0x30; break; }
                r.A++;
                r.Mode = 0x0C06;
                r.B = 0x30;
                goto case 2;
            }
            case 2:
                if (--r.B == 0)
                {
                    r.C = (r.D & 0x8000) != 0 ? (ushort)0x80 : (ushort)(_e.Angle(r.X >> 8, r.Y >> 8, _aimEE68[7], _aimEE68[9]) + (_e.Rng.Next() & 0x3F) - 0x20);   // $03:CB13
                    (r.Vx, r.Vy) = _e.Tables.VelocityBBAE(r.C & 0xFF);   // $03:BDA7
                    r.A++;
                    r.B = 0x30;
                    goto case 3;
                }
                frame = (r.B & 0x1C) + 0x10;
                break;
            case 3:
                if (--r.B == 0)
                {
                    r.B = 0x20;
                    r.A--;
                    if ((r.D & 0x8000) == 0) FireDF(r);
                    r.Vx = 0;
                    r.Vy = 0;
                }
                frame = (r.B & 0x0C);
                break;
            default:
                if ((r.D & 0x8000) != 0) return _e.Explode(r, 1);   // $03:CA7C -> $02:BCC4
                frame = 0x3C;
                break;
        }
        Sprites?.DrawShip((ushort)(frame + r.E), r.X, r.Y);
        r.D--;
        return After.Keep;
    }

    // $03:CB3E: a bullet (pool A $3F, sound $22) aimed at the ship ($03:B56F), its speed along x doubled; the pod stays
    private void FireDF(ObjectRecord r)
    {
        int s = _e.SpawnBullet(0x3F, r);
        if (s < 0) return;
        _e.Sounds.Add(0x22);
        var b = _e.PoolA.Slots[s];
        b.Mode++;
        b.E = (ushort)_e.Angle(r.X >> 8, r.Y >> 8, _e.Ship.X >> 8, _e.Ship.Y >> 8);
        (b.Vx, b.Vy) = _e.Tables.VelocityBBAE(b.E & 0xFF);
        b.Vx = (ushort)(b.Vx << 1);
        b.A = 0;
    }

    // pool A $3F, $03:CB76: +0E counts up; for $18 steps it moves with the scenery alone (frames $B517 + ..), then with its velocity
    // (frames $B523 + .., the angle's top three bits and a flicker); freed off screen or at +0E $100
    private After Step3F(int slot, ObjectRecord r)
    {
        r.A++;
        if (r.A < 0x18)
        {
            _e.MoveWithScenery(r);
            Sprites?.DrawShip((ushort)(0xB517 + ((r.A & 0x18) >> 1)), r.X, r.Y);
            return After.Keep;
        }
        _e.MoveWithVelocity(r, 1);
        if (r.Y >= 0xF000 || r.X >= 0x9000 || r.A >= 0x100) return After.Free;
        int flicker = r.A << 4 & 0x20;
        Sprites?.DrawShip((ushort)(((r.E & 0xE0) >> 3) + 0xB523 + flicker), r.X, r.Y);
        return After.Keep;
    }

    // ---- type $38 (and its bullet, pool A $27) ----

    // $03:CC64: kind $0A (hitbox, hit points) at X = the script word at +2 (type, argument low byte), Y = 0; a drift sideways from X
    // (0x4000 - X, doubled, its sign extended: the further left, the faster right), +0C = $200 (up), +10 -- not set, +12 = 2 guns
    private void Init38(ScriptRecord record)
    {
        int s = _e.CreateOfKind(0x0A, record);
        if (s < 0) return;
        var r = _e.PoolB.Slots[s];
        r.X = (ushort)(record.Type | (record.Argument & 0xFF) << 8);
        r.Y = 0;
        int v = (0x4000 - r.X) & 0xFFFF;
        int doubled = v << 1 & 0xFFFF;
        int extended = ((v & 0x8000) != 0 ? 0xFF00 : 0) | doubled >> 8;
        r.Vx = (ushort)(extended << 1);
        r.Vy = 0x200;
        r.A = 0;
        r.C = 2;
    }

    // $03:CC98: state 1 (all guns fired) slows its climb ($18 a step); state 0 fires a bullet (pool A $27, sound $36) from each gun,
    // one a step, once it is below Y $6000; damage and death as the others; moves with its velocity; freed off screen; drawn
    // by the height (top two bits of Y) and the guns still fitted
    private After Step38(int slot, ObjectRecord r)
    {
        if (r.A == 1) r.Vy -= 0x18;   // $03:CD2E
        else if (r.C != 0 && r.Y >= 0x6000)
        {
            int s = _e.SpawnBullet(0x27, r);   // $03:B203
            if (s >= 0)
            {
                var b = _e.PoolA.Slots[s];
                int offset = Word(_podEF93, 2 * r.C);
                EnemySystem.PlaceAt(b, r, offset);   // $03:B243
                r.C--;
                b.Vx = 0;
                b.Vy = r.Vy;
                _e.Sounds.Add(0x36);
            }
            if (r.C == 0) r.A++;
        }
        bool hit = r.Hit != 0;
        if (EnemySystem.TakeDamage(r)) return _e.Die(slot, r);
        if (hit) _e.Sounds.Add(3);
        _e.MoveWithVelocity(r, 1);
        if (r.Y >= 0xF000 || r.X >= 0x9000) return After.Free;
        int up = r.Y >> 14;
        if ((short)r.Vy < 0)
        {
            Sprites?.DrawShip((ushort)(((r.Vx & 0x8000) != 0 ? 0xB497 : 0xB487) + 4 * up), r.X, r.Y);   // $03:CD38
            return After.Keep;
        }
        Sprites?.DrawShip((ushort)(0xB47B + Word(_podEF93, 6 + 2 * up)), r.X, r.Y);
        if (r.C != 0 && up != 0)
            for (int gun = r.C; gun > 0; gun--)   // $03:B94A: the guns still fitted
            {
                var scratch = new ObjectRecord { Y = r.Y };
                EnemySystem.PlaceAt(scratch, r, Word(_podEF93, 2 * gun));
                Sprites?.DrawLargeAll(0xB4A7, scratch.X, scratch.Y);
            }
        return After.Keep;
    }

    // pool A $27, $03:CD5F: a bullet that climbs while the scenery would not carry it up (its climb slows by 3 a step then); moves
    // with its velocity (the carry of that test goes on into the move); freed off screen; two frames in turn
    private After Step27(int slot, ObjectRecord r)
    {
        int sum = _e.Offsets.ShiftY + r.Vy, carry = sum >> 16 & 1;
        if ((short)(ushort)sum >= 0)
        {
            sum = r.Vy + 0xFFFD;
            carry = sum >> 16 & 1;
            r.Vy = (ushort)sum;
        }
        _e.MoveWithVelocity(r, carry);
        if (r.Y >= 0xF000 || r.X >= 0x9000) return After.Free;
        Sprites?.DrawShip((_e.Clock & 1) != 0 ? 0xB4C7 : 0xB4D3, r.X, r.Y);
        return After.Keep;
    }

    // ---- type $D4, $02:C91B / $02:C986 (step 12h): a wall of BG1 tiles that is hittable and changes picture ----

    // $02:C91B: hitbox $0C0A, 16 scaled hit points, Y $0400, +10 = the argument's low byte, X = (2 x (+10 + 8) - $1E20) / 2 bytes
    // swapped, +12 = the argument's high byte (picture index in its own high byte), +14 = the row address ($02:CF49), +16 = the
    // counter $0858 (then up one), +0E = 0, +10 = 2
    private void InitD4(ScriptRecord record)
    {
        int s = _e.PoolB.Allocate();
        if (s < 0) return;
        var r = _e.PoolB.Slots[s];
        int low = record.Argument & 0xFF;
        r.Kind = (ushort)record.Type;
        r.Mode = 0x0C0A;
        r.Size = (byte)_e.ScaleHitPoints(0x10);
        r.Hit = 0;
        r.Vy = 0;
        r.Vx = 0;
        r.Y = 0x0400;
        r.E = _counter0858++;
        int v = ((2 * (low + 8) - _e.ScrollPixels) & 0xFFFF) >> 1;
        r.X = (ushort)((v & 0xFF) << 8 | v >> 8);
        r.C = (ushort)(record.Argument >> 8 & 0xFF);
        r.D = (ushort)RowAddress(record.TriggerWord, low);
        r.B = 2;
        r.A = 0;
    }

    // $02:C986: freed at Y $D000; damage (destroyed: its broken picture is drawn at the row address minus $1D, or $22 for the
    // odd variant, then the death $02:BC56); idle while X has bit 15 set. State 0 counts +10 down from 2; state 1 acts on the steps
    // where clock and +16 agree modulo 8: fires at picture 10, draws its picture ($05:9F4E by index x 2 + 32 x bit 0), then steps the
    // index on (back down while +0C is set and it is not above the ship)
    private After StepD4(int slot, ObjectRecord r)
    {
        _e.MoveWithScenery(r);
        if (r.Y >= 0xD000) return After.Free;
        bool hit = r.Hit != 0;
        if (EnemySystem.TakeDamage(r))
        {
            bool odd = (r.C & 1) != 0;
            int picture = odd ? 0x9FFF : 0x9F8E;
            _e.DrawTilePicture(Up(r.D, odd ? 0x22 : 0x1D), _tilesD4, picture - 0x9F4E);
            return _e.Die(slot, r);
        }
        if (hit) _e.Sounds.Add(3);
        if ((short)r.X < 0) return After.Keep;
        if (r.A == 0)
        {
            if (--r.B != 0) return After.Keep;
            r.A = 1;
            r.B = 2;
            return After.Keep;
        }
        if ((_e.Clock & 7) != (r.E & 7)) return After.Keep;
        int index = r.C >> 8;
        if ((r.C & 0xFF00) == 0x0A00) _e.Fire(r);
        int at = (index << 1) + ((r.C & 1) << 5);
        _e.DrawTilePicture(r.D, _tilesD4, (_tilesD4[at] | _tilesD4[at + 1] << 8) - 0x9F4E);
        r.A = 0;
        bool check = r.Vy != 0 || index is >= 9 and < 15;
        if (check && r.Y >= _e.Ship.Y)
        {
            r.C = (ushort)((r.C - 0x100 & 0x0F00) | r.C & 0xFF);
            r.Vy = 1;
            return After.Keep;
        }
        if (check) r.Vy = 0;
        r.C = (ushort)((r.C + 0x100 & 0x0F00) | r.C & 0xFF);
        return After.Keep;
    }

    // $02:CF49: the tilemap word address of the row a record starts on, from its position word and its argument's low byte
    private static int RowAddress(int triggerWord, int low)
    {
        int a2 = (((triggerWord + 0x100) & 0x1FF) << 2) & 0xFFFF;
        int a4 = 0x3E0 - (a2 & 0x3FF);
        if ((a2 & 0x400) != 0) a4 += 0x800;
        a4 += (low & 0x7F) >> 2;
        if ((low & 0x80) != 0) a4 |= 0x400;
        return a4 & 0xFFFF;
    }

    // $02:D20A: address + step; into the next screen of the tilemap when that crosses a screen boundary (bits 10-11)
    private static int Down(int address, int step)
    {
        int a0 = (ushort)(address + step);
        if ((a0 & 0xC00) != (address & 0xC00)) a0 = a0 + 0x400 & 0xFFF;
        return a0;
    }

    // $02:D22D: address - step; across a screen boundary, from the bottom of the screen above
    private static int Up(int address, int step)
    {
        int a0 = (ushort)(address - step);
        if ((a0 & 0xC00) != (address & 0xC00))
        {
            a0 = address + 0xBE0 & 0xFFF;
            a0 = (a0 + (0x20 - step & 0xFFFF)) & 0xFFF;
        }
        return a0;
    }
}
