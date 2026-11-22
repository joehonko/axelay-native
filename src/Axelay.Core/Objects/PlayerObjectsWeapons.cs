using Axelay.Core.Enemies;
using Axelay.Core.Player;

namespace Axelay.Core.Objects;

/// <summary>
/// The unlockable weapons' objects (M6 step 6, docs/ship-findings.md section 10): the wind laser's beam ($0A), the explosion bomb ($0B)
/// and its fireballs ($10), the cluster bomb ($0E), the morning star's orbs ($13) and the needle cracker's needles ($14), each with
/// its top-view handler ($02:9C1F table) and side-view handler ($02:9B16 table). The fire routines are in Weapons (WeaponsUnlockable.cs).
/// </summary>
public sealed partial class PlayerObjects
{
    private ushort _clock;

    /// <summary>The ship ($1006/$1008: the beam and the orbs are placed from it each update).</summary>
    public Ship? Ship { get; set; }

    /// <summary>The enemies (pool B: the needles' targets; $02:BB12: the angle to them).</summary>
    public EnemySystem? Enemies { get; set; }

    /// <summary>The fire button is held on the pad as read this step (the orbs fly off when it is let go; ($F8) against $0E74).</summary>
    public bool FireHeld { get; set; }

    private ushort Palette(int weapon) => WeaponTileOffsets[weapon];

    // ---- type $0A, $02:A692 (both views; only the side view's wind laser makes it): a beam that follows a path table in bank $13
    // relative to the ship. A = updates to wait; B = the path pointer (6-byte entries: dx, dy, piece). Each update draws four
    // entries from B (B moves on one entry); the record's position is the last one drawn (where it hits).
    private void StepWindBeam(ObjectRecord r)
    {
        if ((ushort)(r.X + 0x1800) >= 0xA800 || r.Y >= 0xF000) { r.Free(); return; }
        if (r.A != 0) { r.A--; return; }
        var data = _tables.WindLaser ?? throw new NotSupportedException("the wind laser's path table ($13:8000) is not in the pack");
        ushort palette = Palette(5);
        int baseX = Ship!.X & 0xFF80, baseY = Ship.Y & 0xFF00;
        for (int k = 0; k < 4; k++)
        {
            int entry = k == 0 ? r.B : r.B + 6 * (k - 1);
            int offset = entry - MotionTables.WindLaserBase;
            if (offset < 0 || offset + 6 > data.Count)
                throw new NotSupportedException($"the wind laser's path read ${entry:X4} leaves the pack's copy of bank $13");
            int dx = data[offset] | data[offset + 1] << 8, dy = data[offset + 2] | data[offset + 3] << 8, piece = data[offset + 4] | data[offset + 5] << 8;
            int x = dx + baseX;   // the carry in is 0 for every entry
            r.X = (ushort)x;
            r.Y = (ushort)(dy + baseY + (x >> 16));
            if ((piece & 0x8000) != 0) Sprites?.DrawPieceAgainFlat(0x130000 | piece, r.X, r.Y, palette);   // $02:B08B (16x16)
            else Sprites?.DrawPieceSmallFlat(0x130000 | piece | 0x8000, r.X, r.Y, palette);                // $02:B232 (8x8)
            if (k == 0) r.B += 6;
        }
    }

    // ---- type $0B, $02:A5B0 (top view; explosion bomb): two bombs drift sideways and climb faster and faster; a hit (or the ground)
    // turns one into an explosion: 8 updates in place (no box of its own), a fireball ($10) into a free record just after it on every
    // second one, at a random X
    private void StepExplosionBomb(int s, ObjectRecord r)
    {
        MoveWithScenery(r);
        if (r.Y >= 0xF000) { r.Free(); return; }
        if (r.Mode != 0)
        {
            if (r.Hit != 0) { Explode(r); r.Vx = 0; return; }
            r.Vy -= 0x20;
            int e = StepCycle(r);
            Draw(r, 0x8839 + ((e & 2) << 1), DrawRoutine.B37C, Palette(6));
            return;
        }
        if (!ExplosionTurn(r)) return;
        ushort y = r.Y;
        ushort x = RandomAround(r.X, 0x07FF, 0x0400);
        SpawnFireball(s, x, y);
    }

    // $02:A5F2: the bomb becomes the explosion (8 updates; the record keeps the velocity across the view)
    private static void Explode(ObjectRecord r)
    {
        r.A = 8;
        r.Mode = 0;
        r.Size = 2;
        r.Hit = 0;
    }

    // +16's low byte counts 0-3 (the bomb's two frames)
    private static int StepCycle(ObjectRecord r)
    {
        int e = ((r.E & 0xFF) + 1) & 3;
        r.E = (ushort)(r.E & 0xFF00 | e);
        return e;
    }

    // the explosion's count: false when nothing more happens this update (freed, or an even count)
    private static bool ExplosionTurn(ObjectRecord r)
    {
        r.A--;
        if (r.A == 0) { r.Free(); return false; }
        return (r.A & 1) != 0;
    }

    // (random & mask) - half, added with the subtraction's carry (SEC; SBC; ADC)
    private ushort RandomAround(ushort value, int mask, int half)
    {
        int d = (_rng.Next() & mask) - half;
        int carry = d >= 0 ? 1 : 0;
        return (ushort)(value + (ushort)d + carry);
    }

    // $02:A632: a fireball in the first free record of the six from the explosion's own
    private void SpawnFireball(int s, ushort x, ushort y)
    {
        int f = Allocate(s, Math.Min(6, Count - s));
        if (f < 0) return;
        var b = Slots[f];
        b.Kind = Fireball;
        b.Mode = 0x0C06;
        b.Size = 2;
        b.Hit = 0;
        b.X = x;
        b.Y = y;
        b.Vx = 0;
        b.Vy = 0;
        b.A = 0;
    }

    // ---- type $10, $02:A664 (top view): a fireball, still in the scenery, 24 updates of its animation
    private void StepFireball(ObjectRecord r)
    {
        MoveScenery(r);
        r.A += 2;
        if (r.A >= 0x30) { r.Free(); return; }
        Draw(r, 0x8841 + (r.A & 0xFC), DrawRoutine.B37C, Palette(6));
    }

    // ---- type $0E, $02:A416 (top view; cluster bomb): falls back (vy grows by $20) with three frames by speed, the last one
    // spinning; a hit bursts it: the picture moves 2 px up, the box grows to $140A for one more update, then a last picture
    // (on even clocks) and it is gone
    private void StepClusterBomb(ObjectRecord r)
    {
        MoveWithScenery(r);
        if (r.Y >= 0xF000) { r.Free(); return; }
        if (r.B != 0)
        {
            if (r.B == 1)
            {
                r.B = 2;
                Sprites?.DrawAllPiecesAgain(0x88D1, r.X, r.Y, Palette(9));   // $02:B314
                return;
            }
            if ((_clock & 1) == 0) Sprites?.DrawAllPiecesAgain(0x88D5, r.X, r.Y, Palette(9));
            r.Free();
            return;
        }
        if (r.Hit != 0)
        {
            Burst(r);
            Sprites?.DrawAllPiecesAgain(0x88CD, r.X, r.Y, Palette(9));
            return;
        }
        r.Vy += 0x20;
        Draw(r, ClusterFrame(r), DrawRoutine.B37C, Palette(9));
    }

    // $02:A46C: the burst ($0400 up, the larger box, B = 1)
    private static void Burst(ObjectRecord r)
    {
        r.Y -= 0x400;
        r.Mode = 0x140A;
        r.B++;
    }

    // by vy: $88B9 below $180, $88BD below $300, then the spin ($88C1 + 0/4/8 by A's low byte counting 0-5)
    private static int ClusterFrame(ObjectRecord r)
    {
        if (r.Vy < 0x180) return 0x88B9;
        if (r.Vy < 0x300) return 0x88BD;
        int a = (r.A & 0xFF) + 1;
        if (a >= 6) a = 0;
        r.A = (ushort)(r.A & 0xFF00 | a);
        return 0x88C1 + ((a << 1) & 0x0C);
    }

    // ---- type $13, $02:A9CF (top view; morning star): while fire is held the orb circles the ship (angle Vx + 8, radius Vy + 1 per
    // update), let go it flies off along its angle (A = 1)
    private void StepOrb(ObjectRecord r)
    {
        if (r.A == 0)
        {
            if (!FireHeld) Release(r);
            else
            {
                Circle(r, halveY: true);
                if (OrbGone(r)) return;
                OrbHeldFrame(r, flat: false);
                return;
            }
        }
        // $02:AAC7: drawn before and after its move, then (as while held, $02:AA88) the check and a third picture
        if (OrbGone(r)) return;
        r.B++;
        int def = 0xE005 + (r.B & 0x0C);
        Sprites?.DrawPieceSmall(def, r.X, r.Y, Palette(10));   // $02:B515
        MoveWithScenery(r);
        Sprites?.DrawPieceSmall(def, r.X, r.Y, Palette(10));   // $02:B519
        if (OrbGone(r)) return;
        OrbHeldFrame(r, flat: false);
    }

    // $02:A8AC: let go: the velocity of its angle ($02:BC02), A = 1
    private void Release(ObjectRecord r)
    {
        (r.Vx, r.Vy) = _tables.VelocityE329(r.Vx);
        r.A = 1;
    }

    // $02:A8C9: the next place on the circle around the ship: the angle's sine ($01:E529, X halved; Y halved in the top view)
    // times the radius's low byte, by the 8-bit multiplier (the sine's low byte, negated when the word is negative)
    private void Circle(ObjectRecord r, bool halveY)
    {
        r.Vy++;
        r.Vx += 8;
        int sy = _tables.SineE529[(r.Vx + 0xC0) & 0xFF];
        int sx = _tables.SineE529[r.Vx & 0xFF] >> 1;
        if (halveY) sy >>= 1;
        int radius = r.Vy & 0xFF;
        r.X = Around(Ship!.X, sx, radius);
        r.Y = Around(Ship.Y, sy, radius);
    }

    private static ushort Around(ushort centre, int sine, int radius)
    {
        int word = (ushort)sine;
        bool negative = (word & 0x8000) != 0;
        int factor = negative ? (-(word & 0xFF)) & 0xFF : word & 0xFF;
        int product = radius * factor;
        return (ushort)(negative ? centre - product : centre + product);
    }

    private static bool OrbGone(ObjectRecord r)
    {
        if (OffScreen(r) || r.Hit != 0) { r.Free(); return true; }
        return false;
    }

    // B counts up and loops over $24-$33: the circling orb's frames $DFE1 + (B & $3C)
    private void OrbHeldFrame(ObjectRecord r, bool flat)
    {
        int b = r.B + 1;
        if (b >= 0x34) b = 0x24;
        r.B = (ushort)b;
        int def = 0xDFE1 + (b & 0x3C);
        if (flat) Sprites?.DrawPieceSmallFlat(def, r.X, r.Y, Palette(10));   // $02:B22E
        else Sprites?.DrawPieceSmall(def, r.X, r.Y, Palette(10));             // $02:B515
    }

    // ---- type $14, $02:AC2C (top view; needle cracker): flies straight; when A counts down to 0 it turns once toward its target (B,
    // a pool-B record; none: a fixed point at the top) and keeps that course; a target already gone frees it
    private void StepNeedle(ObjectRecord r)
    {
        MoveWithScenery(r);
        if (OffScreen(r) || r.Hit != 0) { r.Free(); return; }
        r.A--;
        if (r.A == 0 && !AimNeedle(r, halve: true, dummy: (0x9000, 0x40, 0x00))) return;
        Sprites?.DrawAllPiecesAgain(r.C, r.X, r.Y, Palette(11));   // $02:B314
    }

    // $02:AC54 / $02:AC00: the turn toward the target; false when the needle was freed. The dummy target ($01:DE83 top, $01:DE7F side)
    // is (mode word, X high, Y high).
    private bool AimNeedle(ObjectRecord r, bool halve, (int Mode, int X, int Y) dummy)
    {
        int mode, tx, ty;
        if (r.B == 0) (mode, tx, ty) = dummy;
        else
        {
            var t = Enemies!.PoolB.Slots[(r.B - EnemySystem.PoolBFirst) / ObjectPool.RecordSize];
            (mode, tx, ty) = (t.Mode, t.X >> 8, t.Y >> 8);
        }
        if (mode == 0) { r.Free(); return false; }
        int x1 = r.X >> 8, y1 = r.Y >> 8;
        if (halve) (x1, y1, tx, ty) = (x1 >> 1, y1 >> 1, tx >> 1, ty >> 1);
        int angle = Enemies!.Angle(x1, y1, tx, ty);
        var (vx, vy) = _tables.VelocityBBAE(angle);
        r.Vx = (ushort)(vx << 3);
        r.Vy = (ushort)(vy << 3);
        r.C = NeedleFrame(angle, (vy >> 13) & 1);   // the carry of the third shift of vy
        return true;
    }

    /// <summary>$02:ACBA: the needle's picture by angle (16 directions), $8D19 + ((angle + 8 + carry) &amp; $F0) / 4.</summary>
    public static ushort NeedleFrame(int angle, int carry) => (ushort)(0x8D19 + (((angle + 8 + carry) & 0xF0) >> 2));

    // ---- the side view's handlers ----

    // type $0B, $02:A4BC: dropped below the ship, it speeds up to the right; the explosion's fireballs at a random Y
    private void StepExplosionBombSide(int s, ObjectRecord r)
    {
        MoveSide(r);
        if (OffScreen(r)) { r.Free(); return; }
        if (r.Mode != 0)
        {
            if (r.Hit != 0) { Explode(r); r.Vy = 0; return; }
            r.Vx += 0x20;
            int e = StepCycle(r);
            Sprites?.DrawCentredFlat(0x8839 + ((e & 2) << 1), r.X, r.Y, Palette(6), carry: 0);
            return;
        }
        if (!ExplosionTurn(r)) return;
        ushort x = r.X;
        ushort y = RandomAround(r.Y, 0x0FFF, 0x0800);
        SpawnFireball(s, x, y);
    }

    // type $10, $02:A577
    private void StepFireballSide(ObjectRecord r)
    {
        MoveScenery(r);
        if (OffScreen(r)) { r.Free(); return; }
        r.A += 2;
        if (r.A >= 0x30) { r.Free(); return; }
        Sprites?.DrawCentredFlat(0x8841 + (r.A & 0xFC), r.X, r.Y, Palette(6), carry: 0);
    }

    // type $0E, $02:A375: as the top view's, falling faster (vy + $40), the burst's last picture on every clock
    private void StepClusterBombSide(ObjectRecord r)
    {
        MoveSide(r);
        if (r.Y >= 0xF000) { r.Free(); return; }
        if (r.B != 0)
        {
            if (r.B == 1)
            {
                r.B = 2;
                Sprites?.DrawFlat(0x88D1, r.X, r.Y, Palette(9));   // $02:B034
                return;
            }
            Sprites?.DrawFlat(0x88D5, r.X, r.Y, Palette(9));
            r.Free();
            return;
        }
        if (r.Hit != 0)
        {
            Burst(r);
            Sprites?.DrawFlat(0x88CD, r.X, r.Y, Palette(9));
            return;
        }
        r.Vy += 0x40;
        Sprites?.DrawCentredFlat(ClusterFrame(r), r.X, r.Y, Palette(9), carry: 0);   // $02:B0CA
    }

    // type $13, $02:A89D: as the top view's (Y not halved); let go, it is drawn before and after its move only
    private void StepOrbSide(ObjectRecord r)
    {
        if (r.A == 0)
        {
            if (!FireHeld) Release(r);
            else
            {
                Circle(r, halveY: false);
                if (OrbGone(r)) return;
                OrbHeldFrame(r, flat: true);
                return;
            }
        }
        if (OrbGone(r)) return;
        r.B++;
        int def = 0xE005 + (r.B & 0x0C);
        Sprites?.DrawPieceSmallFlat(def, r.X, r.Y, Palette(10));   // $02:B22E
        MoveSide(r);
        Sprites?.DrawPieceSmallFlat(def, r.X, r.Y, Palette(10));   // $02:B232
    }

    // type $14, $02:ABD8: no halving; with no target it heads for a point at the right
    private void StepNeedleSide(ObjectRecord r)
    {
        MoveSide(r);
        if (OffScreen(r) || r.Hit != 0) { r.Free(); return; }
        r.A--;
        if (r.A == 0 && !AimNeedle(r, halve: false, dummy: (0xFFFF, 0x90, 0x70))) return;
        Sprites?.DrawFlat(r.C, r.X, r.Y, Palette(11));   // $02:B034
    }
}
