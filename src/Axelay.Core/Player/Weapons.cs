using Axelay.Core.Objects;

namespace Axelay.Core.Player;

/// <summary>
/// The ship's weapons ($02:8E6C and $02:8F95, docs/ship-findings.md sections 6 and 6b): the slots, choosing the weapon, the
/// automatic move away from a lost weapon, and firing into the player-object pool. Stage 1's shot routines are ported
/// (weapon ids 2, 3, 7 and the lost-weapon shot); others throw.
/// Not ported:
/// the stage-end state ($0328) and the sounds. The side-view routines: WeaponsSideView.cs.
/// </summary>
public sealed partial class Weapons
{
    // $01:DE69: per weapon id, the main and the second shot type
    private static readonly (byte Main, byte Second)[] ShotTypes =
        [(0, 1), (2, 1), (3, 1), (4, 1), (5, 1), (0, 6), (0, 7), (0, 8), (0, 9), (0, 10), (15, 1), (16, 1)];

    /// <summary>Whether weapon <paramref name="id"/>'s shots are ported for the view (M6 step 5: the demos of stages 2-6 and the weapon select's later
    /// weapons, ids 5, 6, 9, 10 and 11, need shot types the port does not have yet).</summary>
    public static bool Ported(int id, bool sideView)
    {
        if (id is < 0 or >= 12) return false;
        var (main, second) = ShotTypes[id];
        bool Type(int t) => t is >= 0 and <= 16 and not 9;   // type 9 (weapon id 8, offered by no screen) has no routine in either view
        return Type(main) && Type(second);
    }

    /// <summary>The bomb needs six free records ending at one of these ($02:92FE: $10F0, $1180, $1210, $12A0).</summary>
    private static readonly int[] BombSlots = [9, 15, 21, 27];

    private readonly PlayerObjects _objects;
    private readonly Rng _rng;
    private readonly MotionTables _tables;

    public WeaponSlots Slots { get; }

    /// <summary>(M7) The sound commands the fire routines and the weapon change pushed this step ($00:9C0E), in order; the run hands
    /// them to its queue and clears them.</summary>
    public List<int> Sounds { get; } = [];

    private ushort _clock;

    /// <summary>$035E: weapon 3's spread, 0-$78 in steps of 2 (rises while fire is held).</summary>
    public ushort Spread { get; private set; }

    public Weapons(PlayerObjects objects, Rng rng, MotionTables tables, IReadOnlyList<ushort>? loadout = null)
    {
        _objects = objects;
        _rng = rng;
        _tables = tables;
        Slots = new WeaponSlots(loadout);
    }

    /// <summary>One play step, after the ship's ($02:8E6C): only a flying ship (recoil included, not during the stage end) chooses and fires.
    /// <paramref name="pad"/> is the pad as read (weapon 3's spread follows the button held, not the input word).</summary>
    public void Step(Ship ship, PadInput input, Pad pad, ushort clock = 1)
    {
        _clock = clock;
        if (ship.StageEnd != 0 || ship.Type != Ship.ShipType || ship.State != ShipState.Flying) return;   // not during the stage end ($0328)
        // $02:8E8F: while $0368 runs (stage 4: the boss's beam touched the ship) the frame is random and the weapon steps back every 8 steps, past the pad's choosing
        bool stepped = false;
        if (ship.AutoMoveTimer != 0)
        {
            ship.ShowFrame((ushort)(_rng.Next() & 0x0F));
            if ((clock & 7) == 0) { Select(ship, -1); stepped = true; }
        }
        if (stepped) { }
        else if (input.Has(input.Map.NextWeapon)) Select(ship, +1);
        else if (input.Has(input.Map.PreviousWeapon)) Select(ship, -1);

        // $02:8EBE: a lost weapon fires as weapon 0
        int id = Slots.IsLost(ship.Slot) ? 0 : Slots[ship.Slot];
        var (main, second) = ShotTypes[id];
        if (input.Has(input.Map.Fire)) Fire(main, ship, input, pad);
        else if (main == 4) Fire(4, ship, input, pad);   // weapon 3's spread runs while fire is not pressed too
        if (input.Has(input.Map.SecondFire)) Fire(second, ship, input, pad);
    }

    /// <summary>
    /// $02:8F95, later in the step: every 32 steps of the game clock, while a lost weapon is still flagged ($0364), move to the
    /// next filled slot; the flag clears once that weapon is not lost (else the next try comes 32 steps later).
    /// </summary>
    public void StepAutoSwitch(Ship ship, ushort clock)
    {
        if ((clock & 0x1F) != 0 || ship.LostSlot == 0xFFFF) return;
        ushort old = ship.Slot;
        ship.Slot = NextFilled(ship.Slot, +1);
        ship.HudIcons.Select(old, ship.Slot);
        if (!Slots.IsLost(ship.Slot)) ship.LostSlot = 0xFFFF;
        Spread = 0;   // $02:904D (redraws the weapon icons) clears the spread
        ChangeSound(ship);
    }

    // $02:9014 (next) / $02:8FE0 (previous): choosing by hand also ends the automatic move
    private void Select(Ship ship, int direction)
    {
        ship.LostSlot = 0xFFFF;
        ushort old = ship.Slot;
        ship.Slot = NextFilled(ship.Slot, direction);
        ship.HudIcons.Select(old, ship.Slot);
        Spread = 0;   // $02:904D
        ChangeSound(ship);
    }

    // $02:906A: the redraw ends with $16, or $0A when the weapon now chosen is lost
    private void ChangeSound(Ship ship) => Sounds.Add(Slots.IsLost(ship.Slot) ? 0x0A : 0x16);

    private ushort NextFilled(ushort slot, int direction)
    {
        int s = slot & 0xFF;
        do s = (s + direction + WeaponSlots.Count) % WeaponSlots.Count;
        while (Slots[s] == 0);
        return (ushort)s;
    }

    // $02:8F73 (top view), by shot type
    private void Fire(int type, Ship ship, PadInput input, Pad pad)
    {
        if (SideView)
        {
            FireSide(type, ship, input, pad);
            return;
        }
        switch (type)
        {
            case 0 or 2 or 5 or 6 or 11 or 12 or 13 or 14: FireStraight(ship); break;
            case 1: FireSideShots(ship); break;
            case 3: FireLaser(ship); break;
            case 4: FireSpread(ship, input, pad); break;
            case 7: FireExplosionBombs(ship); break;
            case 8: FireBomb(ship); break;
            case 10: FireClusterBombs(ship); break;
            case 15: FireMorningStar(ship); break;
            case 16: FireNeedles(ship, _clock); break;
            default: throw new NotSupportedException($"shot type {type} has no routine (weapon id 8)");
        }
    }

    private static void Start(ObjectRecord r, ushort kind, ushort mode, byte size, Ship ship)
    {
        r.Kind = kind;
        r.Mode = mode;
        r.Size = size;
        r.Hit = 0;
        r.X = ship.X;
        r.Y = ship.Y;
    }

    // $02:91DA: one straight shot among the first 4 records
    private void FireStraight(Ship ship)
    {
        int s = _objects.Allocate(0, 4);
        if (s < 0) return;
        var r = _objects.Slots[s];
        Start(r, PlayerObjects.Shot, 0x0804, 2, ship);
        r.Vx = 0;
        r.Vy = 0xF800;
        Sounds.Add(1);   // $02:920C
    }

    // $02:925C: two side shots (records 24-25 to the right, 26-27 to the left)
    private void FireSideShots(Ship ship)
    {
        foreach (var (first, vx) in new[] { (24, (ushort)0x0100), (26, (ushort)0xFF00) })
        {
            int s = _objects.Allocate(first, 2);
            if (s < 0) continue;
            var r = _objects.Slots[s];
            Start(r, PlayerObjects.SideShot, 0x0804, 4, ship);
            r.Vx = vx;
            r.Vy = 0x0080;
            r.A = 0x1000;
            r.B = 0;
            Sounds.Add(2);   // $02:9294 / $02:92D7, for each shot made
        }
    }

    // $02:97FB (weapon 2): one fast shot among records 4-9
    private void FireLaser(Ship ship)
    {
        int s = _objects.Allocate(4, 6);
        if (s < 0) return;
        var r = _objects.Slots[s];
        Start(r, PlayerObjects.LaserShot, 0x0C06, 3, ship);
        r.Vx = 0;
        r.Vy = 0xF800;
        r.E &= 0xFF00;
        Sounds.Add(4);   // $02:9835
    }

    // $02:96DF (weapon 3): the spread follows the held button; two shots at angles $80 -/+ spread on a fire press, or
    // whenever the auto-fire counter is 0
    private void FireSpread(Ship ship, PadInput input, Pad pad)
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
        var right = _objects.Slots[s1];
        right.Kind++;   // reserved while the second record is found
        int s2 = _objects.Allocate(4, 14);
        if (s2 < 0) { right.Kind = 0; return; }
        var left = _objects.Slots[s2];
        Start(left, PlayerObjects.SpreadShot, 0x0804, 2, ship);
        left.X = (ushort)(ship.X - 0x200);
        left.A = (ushort)(Spread + 0x80);
        (left.Vx, left.Vy) = _tables.VelocityE329(left.A);
        Start(right, PlayerObjects.SpreadShot, 0x0C06, 2, ship);
        right.X = (ushort)(ship.X + 0x200);
        right.A = (ushort)(0x80 - Spread);
        (right.Vx, right.Vy) = _tables.VelocityE329(right.A);
        Sounds.Add(0x0E);   // $02:97A5
    }

    // $02:92FE (second fire of weapon 7): the bomb and five trail segments in six free records in a row
    private void FireBomb(Ship ship)
    {
        foreach (int end in BombSlots)
        {
            if (!Enumerable.Range(end - 5, 6).All(i => _objects.Slots[i].IsFree)) continue;
            var bomb = _objects.Slots[end];
            Start(bomb, PlayerObjects.Bomb, 0x0C06, 0x12, ship);
            bomb.Vx = 0;
            bomb.Vy = 0;
            bomb.C = (ushort)(_rng.Next() & 0xFF);
            for (int k = 1; k <= 5; k++)
            {
                var t = _objects.Slots[end - k];
                t.Kind = PlayerObjects.Bomb;   // the mode word stays 0 (freed records have it cleared): a trail segment
                t.Y = 0xF000;
                t.X = 0xC000;
                t.A = (ushort)(1 + 3 * (k - 1));
                t.B = (ushort)PlayerObjects.AddressOf(end);
            }
            Sounds.Add(0x15);   // $02:93AB
            return;
        }
    }
}
