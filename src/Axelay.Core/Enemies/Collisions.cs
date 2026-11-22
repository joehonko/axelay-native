using Axelay.Core.Objects;
using Axelay.Core.Player;

namespace Axelay.Core.Enemies;

/// <summary>
/// The collision checks after the stage script (docs/enemy-findings.md section 3), top-view order: shots against enemies and
/// shootable bullets ($00:E426), the ship against bullets ($00:E2D5), against enemies ($00:E3A9) and against the ground
/// ($00:E62F). The box tests are 8-bit subtractions that inherit the carry of the instruction before, so a box can be one
/// unit wider on some steps; that is kept, including the carry one routine leaves for the next. Side-view stages ($5C = 0) run
/// $00:E278 (a larger box), $00:E360 (the same as $00:E3A9) and $00:E563 (Y halved) instead.
/// </summary>
public sealed class Collisions(PlayerObjects shots, EnemySystem enemies, Ship ship, MotionTables tables, EffectList effects)
{
    /// <summary>Side view ($5C = 0): the side-view ship checks.</summary>
    public bool SideView { get; set; }

    /// <summary>One step. <paramref name="clock"/> = $D6 (which half of each pool is tested this step).</summary>
    public void Step(ushort clock, SceneryOffsets offsets)
    {
        int carry = ShotsAgainstEnemies(clock);
        if (ship.BlinkTimer != 0) return;   // $0324: all three ship checks are skipped while the ship blinks
        ShipAgainstBullets(clock, carry);
        ShipAgainstEnemies(clock);
        ShipAgainstGround(offsets);
    }

    private static int Sub8(int a, int b, int carry, out int carryOut)
    {
        int d = a - b - (1 - carry);
        carryOut = d >= 0 ? 1 : 0;
        return d & 0xFF;
    }

    // $00:E426: returns the carry it leaves (0 when no shot was live, else 1)
    private int ShotsAgainstEnemies(ushort clock)
    {
        var list = new List<ObjectRecord>();
        foreach (var r in shots.Slots) if (r.Mode != 0) list.Add(r);   // $0400/$0480: every live player object, in order
        if (list.Count == 0) return 0;

        bool odd = (clock & 1) != 0;
        var poolB = enemies.PoolB;
        for (int s = odd ? 0 : 1; s < poolB.Count; s += 2)
        {
            var e = poolB.Slots[s];
            if (e.Mode == 0) continue;
            int w = e.Mode & 0xFF, h = e.Mode >> 8;
            int left = Sub8(e.X >> 8, w, (w >> 7) & 1, out _);   // ASL of the half width leaves its bit 7 as the carry
            int top = Sub8(e.Y >> 8, h, (h >> 7) & 1, out int c);
            int width = (w << 1) & 0xFF, height = (h << 1) & 0xFF;
            enemies.Scratch94 = (ushort)(width << 8 | left);   // $00:E471: the box's width and left edge are left in $94 (type $CF reads it)
            foreach (var shot in list)
            {
                int dx = Sub8(shot.X >> 8, left, c, out _);
                if (dx >= width) { c = 1; continue; }
                int dy = Sub8(shot.Y >> 8, top, 0, out _);
                if (dy >= height) { c = 1; continue; }
                shot.Hit = e.Size;    // the shot learns the enemy's hit points
                e.Hit = shot.Size;    // the enemy takes the shot's damage (the last shot that hits wins)
                c = 0;
            }
        }

        var poolA = enemies.PoolA;
        int carry = odd ? 1 : 0;
        for (int s = odd ? 0 : 1; s < poolA.Count; s += 2)
        {
            var b = poolA.Slots[s];
            if (b.Mode != 2) { carry = 0; continue; }   // only shootable bullets
            int left = Sub8(b.X >> 8, 4, carry, out int c);
            enemies.Scratch94 = (ushort)(8 << 8 | left);   // $00:E4E4
            int top = Sub8(b.Y >> 8, 8, c, out c);
            foreach (var shot in list)
            {
                int dx = Sub8(shot.X >> 8, left, c, out _);
                if (dx >= 8) { c = 1; continue; }
                int dy = Sub8(shot.Y >> 8, top, 0, out _);
                if (dy >= 16) { c = 1; continue; }
                shot.Hit = 1;
                b.Kind = 0;
                b.Mode = 0;
                c = effects.Ring(b);   // the loop goes on with the remaining shots against the same (freed) bullet
            }
            carry = 0;
        }
        return 1;
    }

    // $00:E2D5: the first bullet within 8 x 12 of the ship hits it (weapon lost) and ends the check; side view ($00:E278) 10 x 14
    private void ShipAgainstBullets(ushort clock, int carry)
    {
        var (halfWidth, halfHeight, width, height) = SideView ? (5, 7, 10, 14) : (4, 6, 8, 12);
        int left = Sub8(ship.X >> 8, halfWidth, carry, out int c);
        int top = Sub8(ship.Y >> 8, halfHeight, c, out _);
        bool odd = (clock & 1) != 0;
        var pool = enemies.PoolA;
        int cc = odd ? 1 : 0;
        for (int s = odd ? 0 : 1; s < pool.Count; s += 2, cc = 0)
        {
            var b = pool.Slots[s];
            if (b.Mode == 0) continue;
            if (Sub8(b.X >> 8, left, cc, out _) >= width) continue;
            if (Sub8(b.Y >> 8, top, 0, out _) >= height) continue;
            ship.Hit = 1;
            KnockBack(b);
            if (b.Mode != 3) b.Free();
            return;
        }
    }

    // $00:E3A9: every enemy (every other record) whose hitbox holds the ship destroys it; the enemy takes 2 damage
    private void ShipAgainstEnemies(ushort clock)
    {
        enemies.Scratch9A = ship.X;   // $00:E3B1: the ship's X is left in $9A (enemy code reads its high byte later)
        bool odd = (clock & 1) != 0;
        var pool = enemies.PoolB;
        int c = odd ? 1 : 0;
        for (int s = odd ? 1 : 0; s < pool.Count; s += 2, c = 0)
        {
            var e = pool.Slots[s];
            if (e.Mode == 0) continue;
            int dx = Sub8(e.X >> 8, ship.X >> 8, c, out _);
            if ((dx & 0x80) != 0) dx ^= 0xFF;
            if (dx >= (e.Mode & 0xFF)) continue;
            int dy = Sub8(e.Y >> 8, ship.Y >> 8, 0, out _);
            if ((dy & 0x80) != 0) dy ^= 0xFF;
            if (dy >= e.Mode >> 8) continue;
            ship.Hit = 2;
            e.Hit = 2;
            KnockBack(e);
        }
    }

    // $00:E62F: a ground tile under the ship destroys it
    /// <summary>Stage 6's section mode $95 (the opening's hull): the ship meets the ground by another routine ($00:E57D, with the hull's offsets $0602/$0604; step 12aj); the plain tile check is off.</summary>
    public bool ShipGroundOff { get; set; }

    /// <summary>The hulls' ground ($00:E57D: BG1 at $0602, then BG2 at $0604) while <see cref="ShipGroundOff"/>.</summary>
    public Stage.HullGround? Hull { get; set; }

    private void ShipAgainstGround(SceneryOffsets offsets)
    {
        if (ShipGroundOff) { if (Hull?.FlagAt(ship.X >> 8, ship.Y >> 8).Flag is > 0) ship.Hit = 2; return; }
        if (shots.Ground == null || shots.GroundTable == null) return;
        if (GroundUnderShip(shots.Ground, shots.GroundTable, ship, offsets, SideView)) ship.Hit = 2;
    }

    /// <summary>$00:E62F (top view) / $00:E5F3 (side view, Y halved: the table counts 2-pixel units): is the BG1 tile under the
    /// ship's position a ground tile (any non-zero value)? Not here: the side view's $0600 = $95 path ($00:E57D, BG1 and BG2 with
    /// the offsets $0602/$0604).</summary>
    public static bool GroundUnderShip(IGroundTiles ground, IReadOnlyList<byte> table, Ship ship, SceneryOffsets offsets, bool sideView)
    {
        int yHigh = sideView ? ship.Y >> 9 : ship.Y >> 8;
        int row = (yHigh + offsets.GroundY & 0xFF) >> 2;
        int column = ((ship.X >> 8) + offsets.GroundX & 0xFC) >> 2;
        return table[ground.EntryAt(column, row) & 0x3FF] != 0;
    }

    // $00:E32E / $00:E3FC: the ship is pushed away from what hit it
    private void KnockBack(ObjectRecord from)
    {
        int angle = enemies.Angle(from.X >> 8, from.Y >> 8, ship.X >> 8, ship.Y >> 8);
        var (vx, vy) = tables.VelocityBBAE(angle);
        ship.Vx = (ushort)(vx << 1);
        ship.Vy = (ushort)(vy << 1);
    }

}
