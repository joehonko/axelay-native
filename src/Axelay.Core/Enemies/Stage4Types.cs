using Axelay.Core.Objects;
using Axelay.Core.Stage;

namespace Axelay.Core.Enemies;

/// <summary>
/// Stage 4's own types (docs/stage4-findings.md section 11), ported one by one and checked by the stage 4 replay
/// (Stage4StageRunReplayTests). A side view: built beside <see cref="Stage2Types"/>, whose shared types it uses. Stage 4's objects have a
/// ninth Y bit in +16 (the camera moves the cave up and down). Record fields as in <see cref="Stage1Types"/>.
/// </summary>
public sealed class Stage4Types
{
    /// <summary>The splash the stage routine makes where the ship crosses the water's surface (pool A).</summary>
    public const int Splash = 0x08;

    private const int Bubble = 0x22, Beam = 0x24, Spark = 0x09;
    private const int SplashFirstFrame = 0x9A2F, SplashLastFrame = 0x9A37;
    private const int SplashSteps = 7;
    private const ushort SmallBox = 0x0C06, LargeBox = 0x140A;

    private readonly EnemySystem _e;

    public Stage4Types(EnemySystem enemies, Stage4Water? water = null)
    {
        _e = enemies;
        _e.RegisterBullet(Splash, StepSplash);
        _e.RegisterBullet(Bubble, StepBubble);
        _e.RegisterBullet(Spark, StepSpark);
        _e.RegisterBullet(Beam, (_, _) => After.Keep);   // $02:C4F1: its $B0 fills it
        _e.RegisterInit(0x6A, Init6A);
        _e.RegisterEnemy(0x6A, Step6A);
        _e.RegisterInit(0x6E, Init6E);
        _e.RegisterEnemy(0x6E, Step6E);
        _e.RegisterInit(0x6B, Init6B);
        _e.RegisterEnemy(0x6B, Step6B);
        _e.RegisterInit(0x6D, Init6D);
        _e.RegisterEnemy(0x6D, Step6D);
        _e.RegisterEnemy(0x70, Step70);
        _e.RegisterInit(0xB0, InitB0);
        _e.RegisterEnemy(0xB0, StepB0);
        _e.RegisterInit(0x18, Init18);
        _e.RegisterEnemy(0x18, Step18);
        _e.RegisterEnemy(0x19, Step19);
        _e.RegisterInit(0x6F, Init6F);
        _e.RegisterEnemy(0x6F, Step6F);
        _e.RegisterInit(0x6C, Init6C);
        _e.RegisterEnemy(0x6C, Step6C);
        _e.RegisterInit(0xB4, InitB4);
        _e.RegisterEnemy(0xB4, StepB4);
        _e.RegisterInit(0x57, Init57);
        Boss = new Stage4Boss(enemies, water);
        _e.RegisterEnemy(1, (_, _) => After.Keep);   // $6C's boxes: records the head steps (the loop skips types below $10)
        _e.RegisterEnemy(0x57, Step57);
        _e.RegisterInit(0xB2, InitB2);
        _e.RegisterInit(0x69, Init69);
        _e.RegisterEnemy(0x69, Step69);
        _e.RegisterInit(0x68, Init68);
        _e.RegisterEnemy(0x68, Step68);
        _e.RegisterEnemy(0x72, Step72);
        _e.RegisterInit(0x58, Init58);
        _e.RegisterEnemy(0x58, Step58);
        _tiles58 = enemies.Data.Tables?.ContainsKey("tiles58") == true ? enemies.Data.Table("tiles58") : [];
        _places58 = enemies.Data.Tables?.ContainsKey("places58") == true ? enemies.Data.Table("places58") : [];
    }

    private readonly IReadOnlyList<int> _tiles58, _places58;

    // objects held at or below height $140 (the water line's depth): $03:861F's check, also in $69 and $68
    private void KeepInWater(ObjectRecord r)
    {
        if ((r.E << 8 | r.Y >> 8) + _e.ScrollPosition >= 0x140) return;
        int height = 0x140 - _e.ScrollPosition & 0xFFFF;
        r.Y = (ushort)(height << 8);
        r.E = (ushort)(height >> 8 & 1);
    }

    // ---- type $57, $03:8232 / $03:8276: an invisible current: it throws sparks, and pushes a ship within 8 pixels across up (argument's high byte not 0) or down, harder the nearer
    private void Init57(ScriptRecord record)
    {
        if (New(record, 0, 0) is not { } r) return;
        r.Size = (byte)record.Type;   // $03:8247 stores the type there: never read
        r.Vx = r.Vy = 0;
        r.A = (ushort)(record.Argument >> 8 & 0xFF);
    }

    private After Step57(int slot, ObjectRecord r)
    {
        _e.MoveWithVelocityWide(r);
        if ((ushort)(r.X + 0x800) >= 0xA000) return After.Free;
        if (!EnemySystem.Show(r, 0)) return After.Keep;
        if ((r.X & 0x8000) == 0 && (_e.Rng.Next() & 3) == 0)
            _e.Effects?.Drift(r.X, r.Y, r.A != 0 ? (_e.Rng.Next() & 0x0F) - 8 : (_e.Rng.Next() & 0x0F) + 0x78);
        var ship = _e.Ship;
        if (Apart(ship.X, r.X) >= 0x800) return After.Keep;
        int apart = Apart(ship.Y, r.Y);
        if (apart >= 0x4000) return After.Keep;
        int push = 0x400 - (apart >> 4);
        ship.MoveWithCamera((ushort)(ship.Y + (r.A != 0 ? -push : push)));
        return After.Keep;
    }

    // type $B2, $03:831D: makes a bubble (pool A $22) at the right edge; no pool-B record
    private void InitB2(ScriptRecord record)
    {
        int s = _e.PoolA.Allocate();
        if (s < 0) return;
        var b = _e.PoolA.Slots[s];
        b.Kind = Bubble;
        b.Mode = 0;
        b.Size = b.Hit = 0;
        b.X = 0x8800;
        int height = (record.Argument & 0xFF) * 2 - _e.ScrollPosition & 0xFFFF;
        b.Y = (ushort)(height << 8);
        b.E = (ushort)(height >> 8 & 1);
        b.Vx = b.Vy = b.A = 0;
        b.B = 1;
        b.D = 0;
    }

    // ---- type $69, $03:86EC / $03:874E: swims back and forth (vx + 4; at 0 it turns and vy flips); with under 5 hit points it charges: brakes for 16 steps, then speeds right, firing as it turns
    private void Init69(ScriptRecord record)
    {
        if (New(record, SmallBox, 0x11) is not { } r) return;
        r.Vx = (ushort)-((_e.Rng.Next() & 0xF0) + 0x80);
        r.Vy = (ushort)Random(0x1FF, -0x100);
        r.A = 0;
    }

    private After Step69(int slot, ObjectRecord r)
    {
        _e.MoveWithVelocityWide(r);
        if ((ushort)(r.X + 0x800) >= 0xA000) return After.Free;
        KeepInWater(r);
        bool hit = r.Hit != 0;
        if (EnemySystem.TakeDamage(r)) return _e.Die(slot, r);
        if (hit)
        {
            _e.Sounds.Add(0x0D);
            if (r.Size < 5 && r.A == 0) r.A = 1;
        }
        if (r.A == 0)
        {
            int v = (ushort)(r.Vx + 4);
            if ((v & 0x8000) == 0) { r.Vy = (ushort)-r.Vy; v = 0xFF00; }
            r.Vx = (ushort)v;
            if (!EnemySystem.Show(r, SmallBox)) return After.Keep;
            r.C++;
            DrawAll(0x99FF + (r.C >> 1 & 4), r);
            return After.Keep;
        }
        r.A++;
        if (r.A < 0x10)
        {
            if (!EnemySystem.Show(r, SmallBox)) return After.Keep;
            r.Vx += 8;
            DrawAll(r.A < 8 ? 0x9A07 : 0x9A0B, r);
            return After.Keep;
        }
        int carry = r.Vx >= 8 ? 1 : 0;
        int next = (ushort)(r.Vx - 8);
        if ((next & 0x8000) != 0)
        {
            r.Vy = (ushort)-r.Vy;
            _e.Fire(r, carry);
            next = 0x200;
        }
        r.Vx = (ushort)next;
        if (!EnemySystem.Show(r, SmallBox)) return After.Keep;
        r.C += 2;
        DrawAll(0x9A0F + (r.C >> 1 & 4), r);
        return After.Keep;
    }

    // ---- type $68, $03:8F8A / $03:8FD8: drifts left near the bottom until the ship is above it and within 16 pixels across; then it lets go of a child ($72) and speeds away
    private void Init68(ScriptRecord record)
    {
        if (New(record, SmallBox, 0x31) is not { } r) return;
        r.Vx = 0xFFE0;
        r.Vy = 0;
        r.A = 0;
    }

    private After Step68(int slot, ObjectRecord r)
    {
        _e.MoveWithVelocityWide(r);
        if ((ushort)(r.X + 0x800) >= 0xA000) return After.Free;
        KeepInWater(r);
        if (Damaged(r, 0x0D)) return _e.Die(slot, r);
        if (r.A != 0)
        {
            if (EnemySystem.Show(r, SmallBox)) DrawAll(0x99F7 + (_e.Clock & 4), r);
            return After.Keep;
        }
        if (r.Y < _e.Ship.Y && Apart(r.X, _e.Ship.X) < 0x1000)
        {
            int s = _e.PoolB.Allocate();
            if (s >= 0)
            {
                var n = _e.PoolB.Slots[s];
                n.Kind = 0x72;
                n.Mode = SmallBox;
                n.Size = (byte)_e.ScaleHitPoints(0x51);
                n.Hit = 0;
                SamePlace(n, r);
                n.Vx = 0x20;
                n.Vy = 0x40;
                r.A++;
                r.Vx = (ushort)(-r.Vx << 2);
            }
        }
        if (!EnemySystem.Show(r, SmallBox)) return After.Keep;
        DrawAll(0x99DF + (_e.Clock >> 1 & 4), r);
        DrawFirst(0x99E7, r);
        return After.Keep;
    }

    // type $72, $03:90BE
    private After Step72(int slot, ObjectRecord r)
    {
        _e.MoveWithVelocityWide(r);
        if (r.Y >= 0xF000 || r.X >= 0x9000) return After.Free;
        if (Damaged(r, 0x0D)) return _e.Die(slot, r);
        if (!EnemySystem.Show(r, SmallBox)) return After.Keep;
        r.A++;
        DrawFirst(0x99E7 + (r.A & 0x0C), r);
        return After.Keep;
    }

    // ---- type $58, $05:DCC1 / $05:DD14: a machine painted on the cave wall: not a sprite, it rewrites BG1's video memory (lists in bank $1B) in three timed phases;
    // indestructible (+04 is set to $FF each step), its hitbox follows the phase. +14 picks the place and the set of lists (table places58), +12 is its map position

    private void Init58(ScriptRecord record)
    {
        if (New(record, 0, 0) is not { } r) return;
        r.X = 0x8C00;
        r.Size = 0;
        r.Vx = 0;
        r.Vy = 9;
        r.C = (ushort)record.Position;
        r.B = 0x0A;
        r.A = 0;
        r.D = (ushort)(record.Argument >> 8 & 0xFF);
    }

    private int List58(int table, int index) => _tiles58[table - TilesBase + 2 * index] | _tiles58[table - TilesBase + 2 * index + 1] << 8;

    private const int TilesBase = 0xFC92;

    private After Step58(int slot, ObjectRecord r)
    {
        r.Size = 0xFF;
        r.Hit = 0;
        r.Mode = 6;
        if (r.A == 2 && r.Vx != 1 && r.Vx != 4) r.Mode = (ushort)(r.Vx == 3 ? 0x3406 : 0x1406);
        _e.MoveWithSceneryWide(r);
        if ((ushort)(r.X + 0x800) >= 0xA000) return After.Free;
        if (!EnemySystem.Show(r, r.Mode)) return After.Keep;
        int height = _places58[r.D * 2];
        bool secondSet = _places58[r.D * 2 + 1] != 0;
        switch (r.A)
        {
            case 0:
                if (--r.B != 0) return After.Keep;
                r.B = 0x0A;
                int pick;
                do pick = _e.Rng.Next() & 3; while (pick == 3);
                r.Vx = (ushort)(secondSet ? pick + 3 : pick);
                DrawTiles58(List58(0xFC92, r.Vx), r.C, height);
                if (--r.Vy != 0) return After.Keep;
                r.A++;
                r.Vy = 0x0A;
                r.Vx = 0;
                r.B = 4;
                return After.Keep;
            case 1:
                if (--r.B != 0) return After.Keep;
                r.B = 4;
                DrawTiles58(List58(0xFC92, secondSet ? r.Vx + 3 : r.Vx), r.C, height);
                r.Vx = (ushort)(r.Vx + 1 == 3 ? 0 : r.Vx + 1);
                if (--r.Vy != 0) return After.Keep;
                r.A++;
                r.B = 8;
                return After.Keep;
            default:
                if (--r.B != 0) return After.Keep;
                r.B = (ushort)(r.Vx == 2 ? 0x20 : 8);
                if (secondSet) DrawTiles58(List58(0xFDC2, r.Vx), r.C + 8, height + 0x10);
                else DrawTiles58(List58(0xFDB8, r.Vx), r.C + 8, height - 0x28);
                r.Vx++;
                if (r.Vx == 5)
                {
                    r.Vx = 0;
                    r.B = 0x0A;
                    r.Vy = 9;
                    r.A = 0;
                }
                return After.Keep;
        }
    }

    // $04:FD59: the list at the given address in bank $1B into BG1's tilemap (video memory only; word 0, four 32x32 screens) at the map position and the height.
    // Entries run to the right; a column past the screen's edge goes on in the next screen; $FE moves a row down by the byte that follows; $FF ends
    private void DrawTiles58(int list, int mapX, int height)
    {
        int columnAll = ((mapX + 0x108) & 0x1FF) >> 3, first = columnAll & 0x1F, column = first;
        int word = (height & 0xFF) * 4 + first + ((height & 0x100) != 0 ? 0x800 : 0) + ((columnAll & 0x20) != 0 ? 0x400 : 0);
        int rowStart = word, at = list - TilesBase;
        while (true)
        {
            int entry = _tiles58[at] | _tiles58[at + 1] << 8;
            at += 2;
            if (entry == 0xFF) return;
            if (entry == 0xFE)
            {
                int next = rowStart + _tiles58[at++];
                if ((next & 0xC00) - (rowStart & 0xC00) == 0x400) next += 0x400;
                rowStart = word = next;
                column = first;
                continue;
            }
            if ((column & 0x20) != 0) word = (column - first + rowStart + 0x3E0 & 0x7FF) + (rowStart & 0x800);
            _e.PictureWrites.Add((word, (ushort)entry));
            word++;
            column++;
        }
    }

    // ---- type $6F, $03:8583 / $03:85FC: a jellyfish below the water line (held at height $140 or lower); it pulses through three speeds (hit: the fastest, for $60 steps);
    // destroyed it sends a ring of shots

    private static readonly int[] RingSteps6F = [0x40, 0x20, 0x10, 0x08];   // $01:ED15, by difficulty

    private void Init6F(ScriptRecord record)
    {
        if (New(record, LargeBox, 0x21) is not { } r) return;
        r.Vx = 0x10;
        r.Vy = 0x20;
        r.A = 0;
        r.B = 0x40;
    }

    private After Step6F(int slot, ObjectRecord r)
    {
        _e.MoveWithVelocityWide(r);
        if ((ushort)(r.X + 0x800) >= 0xA000) return After.Free;
        KeepInWater(r);
        bool hit = r.Hit != 0;
        if (EnemySystem.TakeDamage(r))
        {
            int step = RingSteps6F[_e.Difficulty], angle = 0xA0, carry = 0;
            do
            {
                _e.Fire(r, carry, angle);
                angle = angle + step & 0xFF;
                carry = angle >= 0xA0 ? 1 : 0;
            } while (angle != 0xA0);
            return _e.Die(slot, r);
        }
        if (hit)
        {
            _e.Sounds.Add(0x0D);
            r.A = 2;
            r.B = 0x60;
            r.Vy = 0xFF00;
            r.Vx = 0x20;
        }
        int pulse = r.A == 0 ? 1 : r.A == 1 ? 2 : 4;
        r.C = (ushort)(r.C + pulse >= 0x27 ? 0 : r.C + pulse);
        if (--r.B == 0)
        {
            if (r.A == 0) { r.A = 1; r.B = 0x80; r.Vy = 0xFFC0; }
            else if (r.A == 1) { r.A = 0; r.B = 0x100; r.Vy = 0x20; }
            else { r.A = 0; r.B = 0x100; r.Vy = 0x40; r.Vx = 0x10; }
        }
        if (EnemySystem.Show(r, LargeBox)) DrawAll(0x9AFB + (r.C >> 1 & 0x1C), r);
        return After.Keep;
    }

    // ---- type $6C, $03:886F / $03:8908: a snake: a head and four body boxes (passive pool-B $01 records at +0E..+14) spread along a sine wave behind it

    private const ushort Box6C = 0x0C0A;

    private void Init6C(ScriptRecord record)
    {
        if (New(record, Box6C, 0x41) is not { } r) return;
        r.Vx = 0xFFC0;
        r.Vy = 0;
        r.A = r.B = r.C = r.D = 0;
        for (int k = 0; k < 4; k++)
        {
            int s = _e.PoolB.Allocate();
            if (s < 0) return;
            var part = _e.PoolB.Slots[s];
            part.Kind = 1;
            part.Mode = Box6C;
            part.Size = 1;
            part.Hit = 0;
            SamePlace(part, r);
            ushort address = (ushort)_e.PoolB.AddressOf(s);
            if (k == 0) r.A = address; else if (k == 1) r.B = address; else if (k == 2) r.C = address; else r.D = address;
        }
    }

    private ObjectRecord? PartAt(ushort address) =>
        address == 0 ? null : _e.PoolB.Slots[(address - _e.PoolB.FirstAddress) / ObjectPool.RecordSize];

    private ushort WaveY(ushort x, ushort baseY) => (ushort)(_e.Tables!.SineE329[(x & 0x3FC0) >> 6 & 0xFF] + baseY);

    private void Body6C(ObjectRecord r, ushort baseY, int definition)
    {
        r.X += 0x600;
        r.Y = WaveY(r.X, baseY);
        DrawFirst(definition, r);
    }

    private static void Follow6C(ObjectRecord r, ObjectRecord? part)
    {
        if (part != null) SamePlace(part, r);
    }

    private After Step6C(int slot, ObjectRecord r)
    {
        _e.MoveWithVelocityWide(r);
        if (r.X is >= 0x9000 and < 0xC000)
        {
            foreach (var part in new[] { PartAt(r.A), PartAt(r.B), PartAt(r.C), PartAt(r.D) }) part?.Free();
            return After.Free;
        }
        if (Damaged(r, 0x0D))
        {
            foreach (var part in new[] { PartAt(r.A), PartAt(r.B), PartAt(r.C), PartAt(r.D) })
                if (part != null)
                {
                    part.Kind = 0x13;   // + $5C, 0 on the side view
                    part.Mode = 0;
                    part.Vx = 0x14;
                    part.B = _e.BurstOffset();
                    part.C = _e.BurstOffset();
                    part.D = _e.BurstOffset();
                }
            return _e.Die(slot, r);
        }
        if (!EnemySystem.Show(r, Box6C)) return After.Keep;
        ushort x = r.X, y = r.Y;
        r.Y = WaveY(r.X, y);
        DrawAll(0x9A83 + (_e.Clock >> 1 & 4), r);
        Body6C(r, y, 0x9A8B); Body6C(r, y, 0x9A8B); Follow6C(r, PartAt(r.A));
        Body6C(r, y, 0x9A8B); Body6C(r, y, 0x9A8F); Follow6C(r, PartAt(r.B));
        Body6C(r, y, 0x9A8F); Body6C(r, y, 0x9A8F); Follow6C(r, PartAt(r.C));
        Body6C(r, y, 0x9A8F); Body6C(r, y, 0x9A8F); Follow6C(r, PartAt(r.D));
        r.X += 0x600;
        r.Y = WaveY(r.X, y);
        DrawAll(0x9A93, r);
        r.X = x;
        r.Y = y;
        return After.Keep;
    }

    // ---- type $B4, $03:8000 / $03:810D: a creature with a long waving tail, its motion kept in a RAM block ($0680, $0700 or $0780, marked $B4 while in use; +0E holds the
    // address). Destroyed it falls, its tail still moving. It fires three shots by chance (one in $80)

    private readonly Dictionary<int, ushort[]> _tails = new() { [0x680] = new ushort[0x40], [0x700] = new ushort[0x40], [0x780] = new ushort[0x40] };

    private void InitB4(ScriptRecord record)
    {
        int free = -1;
        foreach (var (address, block) in _tails.OrderBy(t => t.Key))
            if (block[0] != 0xB4) { free = address; break; }
        if (free < 0) return;   // $03:8088: no block: the record stays unmade
        var tail = _tails[free];
        tail[0] = 0xB4;
        tail[1] = 0x60;
        Array.Clear(tail, 2, 30);
        if (New(record, LargeBox, 0x21) is not { } r) return;
        r.A = (ushort)free;
        r.Vx = 0xFFF0;
        r.Vy = 0;
        r.B = _e.Rng.Next();
        r.C = 0;
        r.D = 0x50;
    }

    private After StepB4(int slot, ObjectRecord r)
    {
        var tail = _tails[r.A];
        if (r.C != 0)
        {
            int fall = r.Vy + 8;
            r.Vy = (ushort)fall;
            _e.MoveWithVelocityWide(r, fall >> 16);
            if (r.Y >= 0xF000 || r.X >= 0x9000) { tail[0] = 0; return After.Free; }
            r.D = 0x38;
            r.B += 4;
            tail[1] = (ushort)(_e.Tables!.SineE329[r.B & 0xFF] << 1);
            MoveTail(r, tail);
            return After.Keep;
        }
        _e.MoveWithVelocityWide(r);
        if ((ushort)(r.X + 0x800) >= 0xA000) { tail[0] = 0; return After.Free; }
        bool hit = r.Hit != 0;
        if (EnemySystem.TakeDamage(r))
        {
            r.C++;
            r.Mode = 0;
            r.Vy = (ushort)-(_e.Rng.Next() & 0xFF);
            r.Vx = (ushort)((_e.Rng.Next() & 0xFF) - 0x40);
            tail[0] = 0;
            return _e.Die(slot, r);
        }
        if (hit) _e.Sounds.Add(0x0D);
        if (!EnemySystem.Show(r, LargeBox)) return After.Keep;
        DrawAll(0x9B8F + (_e.Clock >> 1 & 4), r);
        if ((_e.Rng.Next() & 0x7F) == 0)
        {
            // $03:815B: the angle is kept in $94, which $02:C32A overwrites at hard and beyond hard (EnemySystem.Fire): each shot
            // after the first starts from what the one before left there
            _e.Scratch94 = (ushort)_e.AngleToShipWide(r);
            _e.Fire(r, 0, _e.Scratch94);
            int second = _e.Scratch94 - 0x10 & 0xFFFF;
            _e.Fire(r, _e.Scratch94 >= 0x10 ? 1 : 0, second);
            _e.Fire(r, 0, _e.Scratch94 + 0x10 & 0xFFFF);
        }
        r.Vx = (ushort)-(_e.Tables!.SineE529[(r.B + 0x40) & 0x7F] + 0x10);
        r.B += 4;
        tail[1] = (ushort)(_e.Tables.SineE329[r.B & 0xFF] << 3);
        MoveTail(r, tail);
        return After.Keep;
    }

    private void MoveTail(ObjectRecord r, ushort[] tail)
    {
        ushort x = r.X, y = r.Y;
        int start = y >> 1;
        for (int piece = 0; piece < 8; piece++)
        {
            int at = piece * 4;   // in words: 8 bytes per piece
            ushort v = tail[at + 1];
            v = (ushort)(v - ((short)v >> 4));
            tail[at + 5] = tail[at + 4];
            tail[at + 4] = tail[at + 3];
            tail[at + 3] = tail[at + 2];
            tail[at + 2] = v;
            int word = tail[at + 4 + 3];
            var (dx, dy) = _e.Tables!.VelocityE129((word >> 8) + r.D & 0xFF);
            r.X = (ushort)(r.X + (dx << 2));
            r.Y = (ushort)(r.Y + (dy << 2));
            if (Apart(r.Y >> 1, start) < 0x4000) Sprites?.DrawSmallFlat(0xE0A1, r.X, r.Y, firstPieceOnly: true);
        }
        r.X = x;
        r.Y = y;
    }

    /// <summary>The boss, type $7E (M5 step 12r).</summary>
    public Stage4Boss Boss { get; }

    private SpriteList? Sprites => _e.Sprites;

    private void DrawFirst(int definition, ObjectRecord r) => Sprites?.DrawFirstFlat(definition, r.X, r.Y);
    private void DrawAll(int definition, ObjectRecord r) => Sprites?.DrawFlatAll(definition, r.X, r.Y >> 8);

    // the script types' common start: a pool-B record past the right edge, its height from the argument's low byte, seen through the camera ($1E22)
    private ObjectRecord? New(ScriptRecord record, ushort box, int hitPoints)
    {
        int s = _e.PoolB.Allocate();   // $02:AEAD
        if (s < 0) return null;
        var r = _e.PoolB.Slots[s];
        r.Kind = (ushort)record.Type;
        r.Mode = box;
        r.Size = (byte)_e.ScaleHitPoints(hitPoints);
        r.Hit = 0;
        r.X = 0x8800;
        int height = (record.Argument & 0xFF) * 2 - _e.ScrollPosition & 0xFFFF;
        r.Y = (ushort)(height << 8);
        r.E = (ushort)(height >> 8 & 1);
        return r;
    }

    private static void SamePlace(ObjectRecord n, ObjectRecord from) { n.X = from.X; n.Y = from.Y; n.E = from.E; }   // $03:938B

    // Takes this step's damage: true when destroyed; a hit that leaves it alive makes the sound (0 for none)
    private bool Damaged(ObjectRecord r, int sound)
    {
        bool hit = r.Hit != 0;
        if (EnemySystem.TakeDamage(r)) return true;
        if (hit && sound != 0) _e.Sounds.Add(sound);
        return false;
    }

    private static int Apart(int a, int b) { int d = (ushort)(a - b); return (d & 0x8000) != 0 ? (ushort)-d : d; }   // 16-bit: $8000 stays $8000

    private int Random(int mask, int add) => (_e.Rng.Next() & mask) + add;

    // ---- pool A ----

    /// <summary>Stage routine $00:CC83: a splash at the water's surface under the ship, in the next free pool-A record if there is one.
    /// The surface's screen line can be past 255 (a 9-bit Y: +16 holds the top bit).</summary>
    public void MakeSplash(ushort shipX, int surfaceLine)
    {
        int slot = _e.PoolA.Allocate();
        if (slot < 0) return;
        var r = _e.PoolA.Slots[slot];
        r.Kind = Splash;
        r.Mode = 0;
        r.Size = r.Hit = 0;
        r.X = shipX;
        r.Y = (ushort)(surfaceLine << 8);
        r.E = (ushort)(surfaceLine >> 8 & 1);
        r.Vx = r.Vy = r.A = 0;                // +10, +12 and +14 keep what the last owner left
    }

    // type $08, $02:8835: the splash: moves, ends past the screen's bounds. In its first step (+0E = 0) one frame of two by the clock and
    // a random drift up and to the left; then six steps of the last frame
    private After StepSplash(int slot, ObjectRecord r)
    {
        _e.MoveWithVelocityWide(r);
        if (r.Y >= 0xF000 || r.X >= 0x9000) return After.Free;
        if (r.A == 0)
        {
            r.A = 1;
            _e.Sprites?.DrawFlatAll(SplashFirstFrame + (_e.Clock >> 1 & 4), r.X, r.Y >> 8);
            r.Vx = (ushort)-(_e.Rng.Next() & 0x1FF);
            r.Vy = (ushort)-(_e.Rng.Next() & 0x1FF);
            return After.Keep;
        }
        if (++r.A == SplashSteps) return After.Free;
        _e.Sprites?.DrawFlatAll(SplashLastFrame, r.X, r.Y >> 8);
        return After.Keep;
    }

    // type $09, $02:8A2E: $6A's shot: a ground tile ends it (every other step), moves, 7 frames by its counter
    private After StepSpark(int slot, ObjectRecord r)
    {
        if (((_e.PoolA.AddressOf(slot) ^ _e.Offsets.Alternate) & 8) != 0 && _e.SideGroundUnderShot(r)) return After.Free;
        _e.MoveWithVelocity(r, 0);
        if (r.Y >= 0xF000 || r.X >= 0x9000) return After.Free;
        r.A = (ushort)(r.A + 1 >= 0x1B ? 0 : r.A + 1);
        Sprites?.DrawBulletFlat(0xE065 + (r.A & 0x1C), r.X, r.Y, carry: 0);
        return After.Keep;
    }

    // type $22, $02:8169: the bubble. State +0E = 0 drifts until +10 runs out, then heads for the ship (after enough rounds +14 away from it, angle $A0..$DF);
    // 1 goes on, and catches the ship within 8 pixels; 2 sticks to the ship and pulls it down, until the player shakes the pad both ways (or the ship is lost)
    // or it touches a ground tile, which bursts it
    private After StepBubble(int slot, ObjectRecord r)
    {
        _e.MoveWithVelocityWide(r);
        if ((r.E << 8 | r.Y >> 8) + _e.ScrollPosition >= 0x1F0) return After.Free;
        if ((ushort)(r.X + 0x800) >= 0xA000) return After.Free;
        switch (r.A)
        {
            case 1: return Bubble1(r);
            case 2: return BubbleStuck(r);
        }
        if (--r.B == 0)
        {
            int rounds = _e.Difficulty * 8 + 4;
            r.D++;
            int angle = r.D < rounds ? _e.AngleToShipWide(r) : Random(0x3F, 0xA0);
            (r.Vx, r.Vy) = _e.Tables!.VelocityE129(angle);
            r.A++;
            r.B = (ushort)Random(0x1F, 0x10);
        }
        r.C = (ushort)(r.C + 1 >= 0x30 ? 0 : r.C + 1);
        DrawFirst(0x9B3F + (r.C & 0x3C), r);
        return After.Keep;
    }

    private After Bubble1(ObjectRecord r)
    {
        r.C = (ushort)(r.C + 2 >= 0x30 ? 0 : r.C + 2);
        DrawFirst(0x9B3F + (r.C & 0x3C), r);
        if (_e.SideGroundUnderShot(r) || --r.B == 0)
        {
            r.Vx = r.Vy = r.A = 0;
            r.B = (ushort)Random(0x1F, 0x20);
            return After.Keep;
        }
        if (Apart(r.X, _e.Ship.X) >= 0x800 || Apart(r.Y, _e.Ship.Y) >= 0x800) return After.Keep;
        r.Vx = (ushort)(r.X - _e.Ship.X);
        r.Vy = (ushort)(r.Y - _e.Ship.Y);
        r.A++;
        r.B = r.C = 0;
        return After.Keep;
    }

    private After BubbleStuck(ObjectRecord r)
    {
        var ship = _e.Ship;
        r.X = (ushort)(ship.X + r.Vx);
        r.Y = (ushort)(ship.Y + r.Vy);
        if (ship.Y + 0x40 < 0xD400) ship.MoveWithCamera((ushort)(ship.Y + 0x40));
        int notPressed = (_e.PadDirections | r.B | r.C) ^ 0x0F00;
        if (ship.State != 0 || (notPressed & 0x0C00) == 0 || (notPressed & 0x0300) == 0)
        {
            r.Vx = (ushort)Random(0xFF, -0x80);
            r.Vy = (ushort)Random(0x1FF, -0x100);
            r.A = 0;
            r.B = (ushort)Random(0x1F, 0x20);
        }
        else
        {
            r.C = r.B;
            r.B = (ushort)_e.PadDirections;
            if (_e.SideGroundUnderShot(r))
            {
                int s = _e.PoolB.Allocate();
                if (s >= 0)
                {
                    var n = _e.PoolB.Slots[s];
                    n.Kind = 0x11;   // + $5C, 0 on the side view
                    n.Mode = 0;
                    n.X = r.X;
                    n.Y = r.Y;
                    n.Vx = 0x1C;
                    _e.Sounds.Add(6);
                    return After.Free;
                }
            }
        }
        DrawFirst(0x9B3F, r);
        return After.Keep;
    }

    // ---- pool B ----

    // type $6A, $03:8DFA / $03:8E58: moves with the scenery; waits +10 steps, then opens over $60 steps: at step $3F of it a shot (pool A $09) aimed at the ship
    // (none from below the visible area), and closes for another wait ($64 less $20 per difficulty). +12 picks one of two sets of frames ($18 apart)
    private void Init6A(ScriptRecord record)
    {
        if (New(record, LargeBox, 0x10) is not { } r) return;
        r.A = 0;
        r.B = (ushort)((record.Argument >> 8 & 0xFF) * 2);
        r.C = (ushort)((record.Argument >> 8 & 1) * 0x18);
    }

    private After Step6A(int slot, ObjectRecord r)
    {
        _e.MoveWithSceneryWide(r);
        if ((ushort)(r.X + 0x800) >= 0xA000) return After.Free;
        if (Damaged(r, 0x0D)) return _e.Die(slot, r);
        int phase = 0x9A43;
        if (r.A == 0)
        {
            if (--r.B == 0) r.A++;
        }
        else
        {
            r.B++;
            if (r.B < 0x20) phase = 0x9A43 + (r.B * 2 & 4);
            else if (r.B < 0x40)
            {
                int t = r.B - 0x20;
                if (t == 0x1F && r.E == 0) Shot6A(r);
                if (!EnemySystem.Show(r, SmallBox)) return After.Keep;
                DrawFirst(0x9A53 + ((t & 0x10) >> 2) + r.C, r);
                Sprites?.DrawSmallFlat(0xE049, r.X, r.Y, firstPieceOnly: true);
                return After.Keep;
            }
            else if (r.B < 0x60)
            {
                if (!EnemySystem.Show(r, SmallBox)) return After.Keep;
                DrawFirst(0x9A57 - (((r.B - 0x40) & 0x10) >> 2) + r.C, r);
                return After.Keep;
            }
            else
            {
                r.A = 0;
                r.B = (ushort)(0x64 - _e.Difficulty * 0x20);
            }
        }
        if (!EnemySystem.Show(r, SmallBox)) return After.Keep;
        DrawFirst(phase + r.C, r);
        return After.Keep;
    }

    private void Shot6A(ObjectRecord r)
    {
        int s = _e.PoolA.Allocate();   // $02:AE71
        if (s < 0) return;
        var b = _e.PoolA.Slots[s];
        b.Kind = Spark;
        b.Mode = 1;
        SamePlace(b, r);
        (b.Vx, b.Vy) = _e.VelocityBullet(_e.AngleToShipWide(b));
    }

    // type $6E, $03:8A67 / $03:8ACA: flies left at -$100 with a random vy; every 16-47 steps, up and to the right of the ship, it stops for $20 steps and fires
    private void Init6E(ScriptRecord record)
    {
        if (New(record, SmallBox, 2) is not { } r) return;
        r.Vx = 0xFF00;
        r.Vy = (ushort)Random(0xFF, -0x80);
        r.A = 0;
        r.B = (ushort)Random(0x1F, 0x10);
    }

    private After Step6E(int slot, ObjectRecord r)
    {
        _e.MoveWithVelocityWide(r);
        if ((ushort)(r.X + 0x800) >= 0xA000) return After.Free;
        if (Damaged(r, 0)) return _e.Die(slot, r);
        if (!EnemySystem.Show(r, SmallBox)) return After.Keep;
        if (r.A != 0)
        {
            if (--r.A == 0)
            {
                r.Vx = 0xFF00;
                r.Vy = (ushort)Random(0xFF, -0x80);
            }
            DrawFirst(0x9AE3, r);
            return After.Keep;
        }
        if (r.B != 0) r.B--;
        else
        {
            r.B = (ushort)Random(0x1F, 0x10);
            if (r.X >= _e.Ship.X && r.Y < _e.Ship.Y)
            {
                int across = (r.X - _e.Ship.X) & 0xFFF0, below = (_e.Ship.Y - r.Y) & 0xFFF0;
                _e.Fire(r, below >= across ? 1 : 0);
                r.Vx = r.Vy = 0;
                r.A = 0x20;
            }
        }
        r.C++;
        DrawFirst(0x9AE7 + (r.C & 4), r);
        return After.Keep;
    }

    // type $6B, $03:8B70 / $03:8C04: a pair half a wave apart (+0E = 0 and $80), each on a sine in height, firing by chance
    private void Init6B(ScriptRecord record)
    {
        for (int k = 0; k < 2; k++)
        {
            if (New(record, SmallBox, 2) is not { } r) return;
            r.Vx = 0xFF80;
            r.Vy = 0;
            r.A = (ushort)(k * 0x80);
        }
    }

    private After Step6B(int slot, ObjectRecord r)
    {
        _e.MoveWithVelocityWide(r);
        if ((ushort)(r.X + 0x800) >= 0xA000) return After.Free;
        if (Damaged(r, 0)) return _e.Die(slot, r);
        r.A = (ushort)(r.A + 4 & 0xFF);
        r.Vy = (ushort)_e.Tables!.SineE129[r.A];
        if (!EnemySystem.Show(r, SmallBox)) return After.Keep;
        r.B++;
        DrawFirst(0x9A73 + (r.B & 4), r);
        _e.MaybeFire(r);
        return After.Keep;
    }

    // type $6D, $03:8C58 / $03:8CAB: sits still for +0E steps ($100-$1FF); from $40 on it flashes, at $0B it bursts into 16 children ($70), at 0 it is gone
    private void Init6D(ScriptRecord record)
    {
        if (New(record, LargeBox, 0x51) is not { } r) return;
        r.Vx = r.Vy = 0;
        r.A = (ushort)Random(0xFF, 0x100);
    }

    private After Step6D(int slot, ObjectRecord r)
    {
        _e.MoveWithVelocityWide(r);
        if ((ushort)(r.X + 0x800) >= 0xA000) return After.Free;
        if (Damaged(r, 0x0D)) return _e.Die(slot, r);
        if (--r.A == 0) return After.Free;
        if (r.A < 0x0C)
        {
            if (r.A == 0x0B)
                for (int k = 0x0F; k >= 0; k--)
                {
                    int s = _e.PoolB.Allocate();
                    if (s < 0) break;
                    var n = _e.PoolB.Slots[s];
                    n.Kind = 0x70;
                    n.Mode = SmallBox;
                    n.Size = (byte)_e.ScaleHitPoints(4);
                    n.Hit = 0;
                    SamePlace(n, r);
                    n.Vx = n.Vy = 0;
                    n.B = n.C = (ushort)(k << 4);
                    n.A = (ushort)Random(0x0F, 0x18);
                }
            if (EnemySystem.Show(r, SmallBox)) DrawAll(0x9ADF, r);
            return After.Keep;
        }
        if (EnemySystem.Show(r, LargeBox)) DrawAll(r.A < 0x40 ? 0x9AD7 + (_e.Clock & 4) : 0x9AD7, r);
        return After.Keep;
    }

    // type $70, $03:8D7D: flies at the angle +10; while +0E counts down straight on, then it turns by 4 a step toward the ship's angle as it was at that moment
    private After Step70(int slot, ObjectRecord r)
    {
        (r.Vx, r.Vy) = _e.Tables!.VelocityE129(r.B);
        _e.MoveWithVelocityWide(r);
        if (r.Y >= 0xF000 || r.X >= 0x9000) return After.Free;
        if (Damaged(r, 0)) return _e.Die(slot, r);
        bool turn = r.A == 0;
        if (!turn && --r.A == 0) { r.C = (ushort)_e.AngleToShipWide(r); turn = true; }
        if (turn)
        {
            int now = r.B & 0xFF, target = r.C & 0xFF;
            if (now != target) now = (sbyte)(now - target) >= 0 ? now - 4 : now + 4;
            r.B = (ushort)(now & 0xFF);
        }
        if (EnemySystem.Show(r, SmallBox)) DrawFirst(0x9A97 + ((r.B + 8 & 0xF0) >> 2), r);
        return After.Keep;
    }

    // type $B0, $03:8381 / $03:840F: a turret. When the ship comes within $28 by $50 it grows a beam (pool A $24, a chain of (+10 / 4) + 1 pieces fanning from +0A by +0C each),
    // out to length $28 and back. Destroyed it leaves four bubbles
    private void InitB0(ScriptRecord record)
    {
        if (New(record, LargeBox, 0x21) is not { } r) return;
        r.Vx = r.Vy = 0;
        r.A = 0;
        r.C = (ushort)(record.Argument >> 8 & 1);
    }

    private void ClearBeam(ObjectRecord r) => _e.PoolA.Slots[(r.D - _e.PoolA.FirstAddress) / ObjectPool.RecordSize].Free();

    private After StepB0(int slot, ObjectRecord r)
    {
        _e.MoveWithVelocityWide(r);
        if ((ushort)(r.X + 0x800) >= 0xA000)
        {
            if (r.A != 0) ClearBeam(r);
            return After.Free;
        }
        if (Damaged(r, 0x0D))
        {
            for (int k = 0; k < 4; k++) LeaveBubble(r);
            if (r.A != 0) ClearBeam(r);
            return _e.Die(slot, r);
        }
        if (EnemySystem.Show(r, LargeBox)) DrawAll(0x9B0F + ((r.A & 1) << 2) + (r.C != 0 ? 0x18 : 0), r);
        if (r.A == 1) return GrowBeam(r);
        if (r.A == 2) return ShrinkBeam(r);
        if (Apart(r.X, _e.Ship.X) >= 0x2800 || Apart(r.Y, _e.Ship.Y) >= 0x5000) return After.Keep;
        int s = _e.PoolA.Allocate();
        if (s < 0) return After.Keep;
        var b = _e.PoolA.Slots[s];
        b.Kind = Beam;
        b.Mode = 3;
        b.Size = 1;
        b.Hit = 0;
        SamePlace(b, r);
        int off = (sbyte)(_e.AngleToShipWide(b) - 0x40);
        int fan = (Math.Abs(off) & 0xFF) - 0x40 >> 2;
        b.Vy = (ushort)(r.C != 0 ? -fan : fan);
        r.D = (ushort)_e.PoolA.AddressOf(s);
        r.A++;
        r.B = 0;
        return After.Keep;
    }

    private void LeaveBubble(ObjectRecord r)
    {
        int s = _e.PoolA.Allocate();
        if (s < 0) return;
        var b = _e.PoolA.Slots[s];
        b.Kind = Bubble;
        b.Mode = 0;
        b.Size = b.Hit = 0;
        SamePlace(b, r);
        b.Vx = b.Vy = b.A = 0;
        b.B = 1;
        b.D = 0;
    }

    private After GrowBeam(ObjectRecord r)
    {
        int length = r.B;
        if (length == 0x28) r.A++;
        r.B = (ushort)(length + 2);
        return DrawBeam(r, r.B);
    }

    private After ShrinkBeam(ObjectRecord r)
    {
        if (r.B == 0)
        {
            r.A = 0;
            ClearBeam(r);
            return After.Keep;
        }
        r.B--;
        return DrawBeam(r, r.B);
    }

    private After DrawBeam(ObjectRecord r, int length)
    {
        int pieces = (length >> 2) + 1;
        var b = _e.PoolA.Slots[(r.D - _e.PoolA.FirstAddress) / ObjectPool.RecordSize];
        SamePlace(b, r);
        b.Vx = (ushort)((r.C << 8 | r.C >> 8) >> 1);
        for (; pieces > 0; pieces--)
        {
            var (dx, dy) = _e.Tables!.VelocityE129(b.Vx);
            b.X = (ushort)(b.X + (dx << 2));
            int shifted = (ushort)(dy << 2);
            int y = b.Y + shifted;
            b.Y = (ushort)y;
            b.E = (ushort)(b.E + ((shifted & 0x8000) != 0 ? 0xFFFF : 0) + (y >> 16) & 1);
            if (EnemySystem.Show(b, 3))
            {
                int definition = 0x9B17 + (_e.Rng.Next() & 4);
                DrawFirst(pieces == 1 ? definition + 8 : definition, b);
            }
            b.Vx = (ushort)(b.Vx - b.Vy);
        }
        return After.Keep;
    }

    // type $18, $03:9105 / $03:915D: a mouth on the wall (the argument's bit 8 picks the upper or lower picture). Opens through 6 timed states;
    // in the fourth, every 16 steps a child ($19) leaves
    private void Init18(ScriptRecord record)
    {
        if (New(record, SmallBox, 0x31) is not { } r) return;
        r.A = (ushort)(record.Argument >> 8 & 1);
        r.B = 0;
        r.C = (ushort)(record.Argument >> 8 & 0xF0);
    }

    private static readonly (int Wait, int Frame)[] States18 = [(0x10, 0), (0x10, 1), (0x50, 2), (0x10, 3), (0x10, 2), (0x80, 1)];

    private After Step18(int slot, ObjectRecord r)
    {
        _e.MoveWithSceneryWide(r);
        if ((ushort)(r.X + 0x800) >= 0xA000) return After.Free;
        if (Damaged(r, 3)) return _e.Die(slot, r);
        int picture = r.A != 0 ? 0x9B7F : 0x9B6F;
        int state = r.B;
        int frame = States18[state].Frame;
        if (--r.C == 0)
        {
            r.B = (ushort)(state == 5 ? 0 : state + 1);
            r.C = (ushort)States18[state].Wait;
        }
        else if (state == 3 && (r.C & 0x0F) == 0) Child19(r);
        if (EnemySystem.Show(r, SmallBox)) DrawAll(picture + frame * 4, r);
        return After.Keep;
    }

    private void Child19(ObjectRecord r)
    {
        int s = _e.PoolB.Allocate();
        if (s < 0) return;
        var n = _e.PoolB.Slots[s];
        n.Kind = 0x19;
        n.Mode = SmallBox;
        n.Size = (byte)_e.ScaleHitPoints(2);
        n.Hit = 0;
        SamePlace(n, r);
        n.Vx = 0;
        n.Vy = (ushort)(r.A == 0 ? 0xFA00 : 0x0600);
        n.A = 0;
        n.C = (ushort)(n.X >= _e.Ship.X ? 0 : 1);
    }

    // type $19, $03:92CF: leaves its mouth, slowing to a stop; then it heads left or right (to the ship's side) on a sine in height
    private After Step19(int slot, ObjectRecord r)
    {
        _e.MoveWithVelocityWide(r);
        if (r.Y >= 0xF000 || r.X >= 0x9000) return After.Free;
        if (Damaged(r, 0)) return _e.Die(slot, r);
        if (r.A == 0)
        {
            r.Vy = (ushort)(r.Vy + ((r.Vy & 0x8000) != 0 ? 0x80 : -0x80));
            if (r.Vy == 0)
            {
                r.A = 1;
                r.Vx = (ushort)(r.C == 0 ? 0xFF00 : 0x0100);
            }
            if (EnemySystem.Show(r, SmallBox)) DrawFirst(r.C == 0 ? 0x9AE3 : 0x9AEF, r);
            return After.Keep;
        }
        if (!EnemySystem.Show(r, SmallBox)) return After.Keep;
        r.Vy = (ushort)_e.Tables!.SineE129[r.B << 2 & 0xFF];
        r.B++;
        DrawFirst((r.C == 0 ? 0x9AE7 : 0x9AF3) + (r.B >> 1 & 4), r);
        return After.Keep;
    }
}
