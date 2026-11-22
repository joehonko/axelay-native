using Axelay.Core.Objects;

namespace Axelay.Core.Player;

/// <summary>
/// The side-view shot routines ($02:8F44 by shot type, used when $5C = 0; docs/ship-findings.md section 9): the same records as
/// the top view's, fired to the right. Stage 2's weapons are ported (ids 2, 3, 7 and the lost-weapon shot); others throw.
/// </summary>
public sealed partial class Weapons
{
    /// <summary>Side view ($5C = 0): the shots go right ($02:8F44 instead of $02:8F73).</summary>
    public bool SideView { get; set; }

    private void FireSide(int type, Ship ship, PadInput input, Pad pad)
    {
        switch (type)
        {
            case 0 or 2 or 5 or 11 or 12 or 13 or 14: FireStraightSide(ship); break;
            case 1: FireDownShot(ship); break;
            case 3: FireLaserSide(ship); break;
            case 4: FireSpreadSide(ship, input, pad); break;
            case 6: FireWindLaser(ship, input); break;
            case 7: FireExplosionBombSide(ship); break;
            case 8: FireBomb(ship); break;   // $02:92FE serves both views
            case 10: FireClusterBombs(ship); break;
            case 15: FireMorningStar(ship); break;   // $02:983F serves both views
            case 16: FireNeedles(ship, _clock); break;   // $02:AB30 too
            default: throw new NotSupportedException($"side-view shot type {type} has no routine (weapon id 8)");
        }
    }

    // $02:919C: one straight shot among the first 4 records
    private void FireStraightSide(Ship ship)
    {
        int s = _objects.Allocate(0, 4);
        if (s < 0) return;
        var r = _objects.Slots[s];
        Start(r, PlayerObjects.Shot, 0x0804, 2, ship);
        r.Vx = 0x0800;
        r.Vy = 0;
        r.A = 0;
        Sounds.Add(1);   // $02:91D0
    }

    // $02:9216 (second fire of weapons 2 and 3): one shot dropping behind the ship, among records 24-27
    private void FireDownShot(Ship ship)
    {
        int s = _objects.Allocate(24, 4);
        if (s < 0) return;
        var r = _objects.Slots[s];
        Start(r, PlayerObjects.SideShot, 0x0804, 4, ship);
        r.Vx = 0xFFA0;
        r.Vy = 0x0300;
        r.A = 0x1000;
        r.B = 0;
        Sounds.Add(2);   // $02:9252
    }

    // $02:97B7 (weapon 2): one fast shot among records 4-9
    private void FireLaserSide(Ship ship)
    {
        int s = _objects.Allocate(4, 6);
        if (s < 0) return;
        var r = _objects.Slots[s];
        Start(r, PlayerObjects.LaserShot, 0x0C06, 3, ship);
        r.Vx = 0x0600;
        r.Vy = 0;
        r.E &= 0xFF00;
        Sounds.Add(4);   // $02:97F1
    }

    // $02:9607 (weapon 3): as the top view's spread, the two shots above and below the ship at angles $C0 +/- spread
    private void FireSpreadSide(Ship ship, PadInput input, Pad pad)
    {
        if ((pad & input.Map.Fire) != 0 && Spread != 0x78) Spread += 2;
        else
        {
            if (Spread == 0) return;
            Spread -= 2;
        }
        if (!input.Has(input.Map.Fire) && input.AutoFireCounter != 0) return;

        int s1 = _objects.Allocate(4, 14);
        if (s1 < 0) return;
        var lower = _objects.Slots[s1];
        lower.Kind++;   // reserved while the second record is found
        int s2 = _objects.Allocate(4, 14);
        if (s2 < 0) { lower.Kind = 0; return; }
        var upper = _objects.Slots[s2];
        Start(upper, PlayerObjects.SpreadShot, 0x0804, 2, ship);
        upper.Y = (ushort)(ship.Y - 0x400);
        upper.A = (ushort)(Spread + 0xC0);
        (upper.Vx, upper.Vy) = _tables.VelocityE329(upper.A);
        Start(lower, PlayerObjects.SpreadShot, 0x0C06, 2, ship);
        lower.Y = (ushort)(ship.Y + 0x400);
        lower.A = (ushort)(0xC0 - Spread);
        (lower.Vx, lower.Vy) = _tables.VelocityE329(lower.A);
        Sounds.Add(0x0E);   // $02:96CD
    }
}
