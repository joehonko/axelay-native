using Axelay.Core.Enemies;
using Axelay.Core.Objects;

namespace Axelay.Core.Player;

/// <summary>
/// The unlockable weapons' fire routines (M6 step 6, docs/ship-findings.md section 10), by shot type through $02:8F73 (top view) and
/// $02:8F44 (side view). Weapon id 5 (wind laser) fires type 0 and 6, 6 (explosion bomb) 0 and 7, 9 (cluster bomb) 0 and 10, 10
/// (morning star) 15 and 1, 11 (needle cracker) 16 and 1. Type 6 is the plain shot in the top view; the morning star and the
/// needles share their routine between the views. Type 9 (weapon id 8, which no screen offers) has no routine (a 0 in both tables).
/// The objects' handlers: PlayerObjectsWeapons.cs.
/// </summary>
public sealed partial class Weapons
{
    /// <summary>The bank-$13 path table the wind laser's beams start from: one word per path, by the direction held ($13:8080).</summary>
    private const int WindPathTable = 0x8080;

    // $02:9502 (type 7, top view): two bombs, one each way: among records 4 and 10 (vx $55), then 16 and 22 (vx -$55)
    private void FireExplosionBombs(Ship ship)
    {
        foreach (var (slots, vx) in new[] { (new[] { 4, 10 }, (ushort)0x0055), (new[] { 16, 22 }, (ushort)0xFFAB) })
        {
            int s = slots.FirstOrDefault(k => _objects.Slots[k].IsFree, -1);
            if (s < 0) continue;
            var r = _objects.Slots[s];
            Start(r, PlayerObjects.ExplosionBomb, 0x0804, 2, ship);
            r.Vx = vx;
            r.Vy = 0;
            r.A = 0;
        }
    }

    // $02:94BE (type 7, side view): one bomb dropping below the ship, in the first free of records 4, 10, 16, 22
    private void FireExplosionBombSide(Ship ship)
    {
        int s = new[] { 4, 10, 16, 22 }.FirstOrDefault(k => _objects.Slots[k].IsFree, -1);
        if (s < 0) return;
        var r = _objects.Slots[s];
        Start(r, PlayerObjects.ExplosionBomb, 0x0804, 2, ship);
        r.Vx = 0;
        r.Vy = 0x0400;
        r.A = 0x0400;
    }

    // $02:943B (type 10, top view) / $02:93B5 (side view): two cluster bombs among records 4-19, the second 4 px lower, each with a
    // random sideways (top) or backward (side) speed
    private void FireClusterBombs(Ship ship)
    {
        for (int k = 0; k < 2; k++)
        {
            int s = _objects.Allocate(4, 16);
            if (s < 0) return;
            var r = _objects.Slots[s];
            Start(r, PlayerObjects.ClusterBomb, 0x0804, 7, ship);
            if (k == 1) r.Y += 0x0400;
            int random = _rng.Next();
            if (SideView)
            {
                r.Vx = (ushort)((random & 0x7F) + (k == 0 ? 0xFF70 : 0xFF40));
                r.Vy = (ushort)(k == 0 ? 0 : 0x10);
            }
            else
            {
                r.Vx = (ushort)((random & 0xFF) + 0xFF80);
                r.Vy = 0;
            }
            r.A = 0;
            r.B = 0;
        }
    }

    // $02:983F (type 15, both views): only when records 4-19 are all free: 16 orbs at the ship, angles $F0 down to 0 in steps of $10
    // (Vx), radius $10 (Vy)
    private void FireMorningStar(Ship ship)
    {
        for (int s = 4; s < 20; s++) if (!_objects.Slots[s].IsFree) return;
        for (int s = 4; s < 20; s++)
        {
            var r = _objects.Slots[s];
            Start(r, PlayerObjects.Orb, 0x0804, 6, ship);
            r.Vx = (ushort)((19 - s) << 4);
            r.Vy = 0x10;
            r.A = 0;
            r.B = 0;
        }
        Sounds.Add(0x11);   // $02:98DF
    }

    // $02:956A (type 6, side view): only when records 4-27 are all free: eight beams in records 4, 6, 9, 11, 12, 14, 17, 19, in pairs
    // (the second of each waits 4 updates) on four paths: the first chosen by Right/Left in the input word, each next three further on
    private void FireWindLaser(Ship ship, PadInput input)
    {
        for (int s = 4; s < 28; s++) if (!_objects.Slots[s].IsFree) return;
        Sounds.Add(0x0F);   // $02:9580, before the beams are made
        var data = _tables.WindLaser ?? throw new NotSupportedException("the wind laser's path table ($13:8000) is not in the pack");
        int path = ((ushort)input.Word & 0x0300) >> 8;
        if (path == 3) path = 0;   // Left and Right together (a keyboard can, the console's pad cannot): path 3 + 9 is past the table's 12
        int[] slots = [4, 6, 9, 11, 12, 14, 17, 19];
        for (int k = 0; k < slots.Length; k++)
        {
            int p = (path + 3 * (k >> 1)) & 0x0F;
            int at = WindPathTable + 2 * p - MotionTables.WindLaserBase;
            var r = _objects.Slots[slots[k]];
            r.A = (ushort)(4 * (k & 1));
            r.B = (ushort)(data[at] | data[at + 1] << 8);
            Start(r, PlayerObjects.WindBeam, 0x0C06, 4, ship);
        }
    }

    // $02:AB30 (type 16, both views): six needles among records 4-21, each aimed later at the next live pool-B record after the last
    // one's (the search starts at record 4 x (clock &amp; 3)); the starting angles from $01:DE91 (side) / $01:DE97 (top), +6 by count
    private void FireNeedles(Ship ship, ushort clock)
    {
        var enemies = _objects.Enemies;
        int target = EnemySystem.PoolBFirst - ObjectPool.RecordSize + 0x60 * (clock & 3);
        int made = 0;   // $9A
        for (int count = 6; count > 0; count--)
        {
            if (target != 0)
            {
                // the next live record after the address in target; none: 0 (and no more searching)
                int found = 0;
                for (int a = target + ObjectPool.RecordSize; a < EnemySystem.PoolBFirst + EnemySystem.PoolBCount * ObjectPool.RecordSize; a += ObjectPool.RecordSize)
                    if (enemies != null && enemies.PoolB.Slots[(a - EnemySystem.PoolBFirst) / ObjectPool.RecordSize].Mode != 0) { found = a; break; }
                target = found;
            }
            int s = _objects.Allocate(4, 18);
            if (s < 0) break;
            made++;
            var r = _objects.Slots[s];
            Start(r, PlayerObjects.Needle, 0x0C06, 2, ship);
            int angle = (SideView ? NeedleAnglesSide : NeedleAnglesTop)[count - 1];
            r.C = PlayerObjects.NeedleFrame(angle, 0);
            var (vx, vy) = _tables.VelocityBBAE(angle);
            r.Vx = (ushort)(vx << 2);
            r.Vy = (ushort)(vy << 2);
            r.A = (ushort)(count + 6);
            r.B = (ushort)target;
        }
        if (made != 0) Sounds.Add(0x10);   // $02:ABCE
    }

    // $01:DE91-$DE96 (side) and $01:DE97-$DE9C (top), by count 1-6
    private static readonly int[] NeedleAnglesSide = [0xC0, 0xE8, 0x98, 0x18, 0x68, 0x40];
    private static readonly int[] NeedleAnglesTop = [0x80, 0x58, 0xA8, 0x28, 0xD8, 0x00];
}
