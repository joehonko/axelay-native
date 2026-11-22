using Axelay.Core.Objects;
using Axelay.Core.Stage;

namespace Axelay.Core.Enemies;

/// <summary>
/// Stage 1's mid-boss (pool B type $2B; docs/enemy-findings.md section 9): init $03:E2E3, step $03:E3EE. Its body is drawn on
/// BG1 (M4 step 7d), so while it lives it takes over the scroll: BG1's position $1E22 follows the boss, BG2's $1E26 drifts, the
/// section mode $0600 is $2B, and it writes $0602 and the palette request $D2 ($13 while it fights, $14 while it fades). It
/// fades in from below, fights (sways, fires spreads, homing missiles $4D and falling shots, pool A $05), fades out, waits and
/// comes back; destroyed (or after 5,760 steps of fighting, when it leaves) it sinks and throws debris ($47) until BG2 has
/// drifted back into place, then gives the scroll back and the stage scrolls on.
/// Record: +0E state, +10 timer, +14 sway target, +16 sine phase; the rest of its state is in $0610-$064E (fields below).
/// </summary>
public sealed class MidBoss
{
    public const int Type = 0x2B, Kind = 0x0A;
    public const ushort Debris = 0x47, Missile = 0x4D, FallingShot = 0x05;

    // the states (+0E)
    private const int Rising = 0, FadingIn = 1, Fighting = 2, FadingOut = 3, Away = 4, Destroyed = 5, Waiting = 6;

    // $01:F0C9 / $01:F0D3 (the fade's colour lists, by step parity), $01:F0DD (the hit flash): palette blends $03:E233
    public const int FadeListEven = 0xF0C9, FadeListOdd = 0xF0D3, FlashList = 0xF0DD;

    private readonly EnemySystem _e;
    private readonly IReadOnlyList<int> _offsets;

    /// <summary>$0610: steps of hit flash left (8 after a hit; damage waits until it ends).</summary>
    public int Flash { get; private set; }

    /// <summary>$0614: how far it has faded in (0-$100; also the debris' sideways spread).</summary>
    public int Fade { get; private set; }

    /// <summary>$0640, $0642, $0644: BG1's and BG2's positions and $76 when it came (given back when it is gone).</summary>
    public ushort SavedBg1 { get; private set; }
    public ushort SavedBg2 { get; private set; }
    public ushort SavedLastPosition { get; private set; }

    /// <summary>$0646: BG2's drift per step (signed; down to -8, one more every 64 steps).</summary>
    public ushort Bg2Drift { get; private set; }

    /// <summary>$0648: steps since it was destroyed (or left).</summary>
    public ushort DestroyedSteps { get; private set; }

    /// <summary>$064A: steps before it first rises.</summary>
    public ushort Wait { get; private set; }

    /// <summary>$064C: steps it has been on (after $1680 of them it leaves at the end of a fight).</summary>
    public ushort Steps { get; private set; }

    /// <summary>$064E: steps until the falling shots (0 = none coming).</summary>
    public ushort FallingShotTimer { get; private set; }

    public MidBoss(EnemySystem enemies)
    {
        _e = enemies;
        _offsets = enemies.Data.Table("midBossOffsets");
        _e.RegisterInit(Type, Init);
        _e.RegisterEnemy(Type, Step);
        _e.RegisterEnemy(Debris, StepDebris);
        _e.RegisterEnemy(Missile, StepMissile);
        _e.RegisterBullet(FallingShot, StepFallingShot);
    }

    private StageScroll Scroll => _e.Scroll ?? throw new InvalidOperationException("the mid-boss needs the stage scroll");

    // $03:E2E3
    private void Init(ScriptRecord record)
    {
        int s = _e.CreateOfKind(Kind, record);
        if (s < 0) return;
        var r = _e.PoolB.Slots[s];
        _e.SectionMode = Type;
        r.A = Waiting;
        Wait = 0x180;
        Steps = 0;
        Fade = 0;
        r.C = 0;
        r.Mode = 0;      // no hitbox yet
        r.Size = 0x80;   // a plain store after the scaled hit points (the damage byte is cleared too)
        r.Hit = 0;
        r.X = 0x4000;
        r.Y = 0xF000;
        SavedBg1 = Scroll.Bg1.Position;
        SavedBg2 = Scroll.Bg2.Position;
        SavedLastPosition = _e.Offsets.LastPosition;
        Bg2Drift = 0xFFFF;
        FallingShotTimer = 0;
        BlendFade();   // $03:E628
    }

    // $03:E3EE: by state
    private After Step(int slot, ObjectRecord r)
    {
        switch (r.A)
        {
            case Rising: return Rise(slot, r);
            case FadingIn: return FadeIn(slot, r);
            case Fighting: return Fight(slot, r);
            case FadingOut: return FadeOut(slot, r);
            case Away: return StayAway(r);
            case Destroyed: return Sink(slot, r);
            default:   // $03:E40D: waiting
                if (--Wait != 0) return Common(slot, r);
                r.A = Rising;
                return Rise(slot, r);
        }
    }

    // $03:E418: from below the screen's middle, swaying toward the middle; goes straight on fading in
    private After Rise(int slot, ObjectRecord r)
    {
        r.Y = 0x8000;
        r.Vx = r.D = SignedHigh(0x4000 - r.X);
        r.A = FadingIn;
        return FadeIn(slot, r);
    }

    // $03:E434: rises while the fade grows by 2 a step; at $100 the fight starts with an aimed spread
    private After FadeIn(int slot, ObjectRecord r)
    {
        r.Mode = 0;
        Fade += 2;
        if ((Fade & 0xFF00) != 0)
        {
            r.A = Fighting;
            r.B = 0x200;
            r.E = 0x40;
            _e.Spread(r);
            r.Mode = 0x140A;
            _e.Script!.PaletteRequest = 0x13;
            return Common(slot, r);
        }
        r.Vy = 0xFFC0;
        BlendFadeAsked();
        DebrisOrSpark(r, 0);
        return Common(slot, r);
    }

    // $03:E469: the fight: falling shots, missiles, sway, bob; ends after $200 steps (fewer while it is on the left)
    private After Fight(int slot, ObjectRecord r)
    {
        if (FallingShotTimer != 0)
        {
            if (--FallingShotTimer == 0) FallingShots(r);
            else if ((_e.Clock & 1) != 0)
            {
                // the shots shown before they fall: three pieces at the boss's offsets ($02:AFC8; Y's low byte is not used)
                int definition = 0x937B + (_e.Clock << 1 & 4);
                var at = new ObjectRecord();
                for (int k = 3; k > 0; k--)
                {
                    EnemySystem.PlaceAt(at, r, _offsets[k]);
                    _e.Sprites?.DrawShip(definition, at.X, at.Y);
                }
            }
        }
        if (r.B < 0x80)
        {
            if ((r.B & 0x1F) == 0) Missiles(r, (r.B >> 4) + 1);
        }
        else if ((r.B & 0xBF) == 0) Attack(r);

        // sway: speed up by 4 toward the other side of its target; a new target once past +-$100
        r.Vx = (ushort)(r.Vx + ((r.D & 0x8000) != 0 ? 4 : -4));
        int size = (r.Vx & 0x8000) != 0 ? -r.Vx & 0xFFFF : r.Vx;
        if (size >= 0x100) r.D = r.Vx;
        r.E++;
        int sine = _e.Tables.SineE129[(r.E >> 1) & 0xFF];
        r.Vy = (ushort)((short)sine >> 2);
        if (r.B < 0x10) DebrisOrSpark(r, 0);

        if ((r.X & 0x8000) != 0 && --r.B == 0) return FightOver(slot, r);
        if (--r.B != 0) return Common(slot, r);
        return FightOver(slot, r);
    }

    // $03:E514
    private After FightOver(int slot, ObjectRecord r)
    {
        if (Steps >= 0x1680) return Leave(r);
        r.B = 0x100;
        r.A = FadingOut;
        return Common(slot, r);
    }

    // $03:E528: sinks while the fade shrinks; then waits $A0 steps
    private After FadeOut(int slot, ObjectRecord r)
    {
        r.Mode = 0;
        Fade -= 2;
        if (Fade != 0)
        {
            r.Vy = 0x40;
            BlendFadeAsked();
            DebrisOrSpark(r, 0);
            return Common(slot, r);
        }
        r.A = Away;
        r.B = 0xA0;
        return Common(slot, r);
    }

    // $03:E54D: away (no damage, no flash); then rises again with a random sway target (+-$30)
    private After StayAway(ObjectRecord r)
    {
        if (--r.B != 0) return Move(r, 0);
        r.A = Rising;
        int d = (_e.Rng.Next() & 0x20) - 0x10;
        r.D = (ushort)(3 * d);
        return Move(r, d < 0 ? 1 : 0);   // the carry the times-three addition leaves
    }

    // $03:E568: the hit flash, or this step's damage; then the move
    private After Common(int slot, ObjectRecord r)
    {
        if (Flash != 0)
        {
            Blend(FlashList, Flash << 3);
            Flash--;
            return Move(r, 0);   // the blend leaves no carry (its sums stay below $2000)
        }
        bool hit = r.Hit != 0;
        if (EnemySystem.TakeDamage(r))
        {
            r.Size = 0;   // $03:E5F0
            r.Hit = 0;
            return Leave(r);
        }
        if (hit)
        {
            _e.Sounds.Add(8);
            Flash = 8;
        }
        return Move(r, 1);   // $02:BC3F leaves the carry set unless it killed
    }

    // $03:E595
    private After Move(ObjectRecord r, int carry)
    {
        _e.MoveWithVelocity(r, carry);
        if (Bg2Drift >= 0xFFF8 && (_e.Clock & 0x3F) == 0) Bg2Drift--;
        return Follow(r);
    }

    // $03:E5AB: BG1 follows the boss ($0602 sideways, $1E22 up and down), BG2 drifts
    private After Follow(ObjectRecord r)
    {
        _e.HScroll!.Quarter = SignedHigh(0x2400 - r.X);
        int dy = 0x6000 - r.Y;
        int high = (dy >> 8 & 0xFF) | (dy < 0 ? 0xFF00 : 0);
        var bg1 = Scroll.Bg1;
        bg1.SetPosition((ushort)((high << 1) + 0xFF80));
        bg1.RebuildTable();
        _e.ScrollPosition = bg1.Position;
        var bg2 = Scroll.Bg2;
        bg2.SetPosition((ushort)(bg2.Position + Bg2Drift));
        bg2.RebuildTable();
        Steps++;
        return After.Keep;
    }

    // $03:E5F2: destroyed (hit points 0) or leaving (hit points kept): missiles lose their hit points, it sinks
    private After Leave(ObjectRecord r)
    {
        foreach (var m in _e.PoolB.Slots)   // $03:B262
            if (m.Kind == Missile) { m.Size = 0; m.Hit = 0xFF; }
        Flash = 0;
        DestroyedSteps = 0;
        r.Mode = 1;
        r.A = Destroyed;
        r.B = 0x80;
        return After.Keep;
    }

    // $03:E337: sinking until BG2 has drifted back to where it was when the boss came
    private After Sink(int slot, ObjectRecord r)
    {
        DestroyedSteps++;
        var bg2 = Scroll.Bg2;
        int drift = (bg2.Position - SavedBg2) & 0x3FF;
        bool slowDown = true;
        if (r.Mode != 0)
        {
            drift -= 0x200;
            if (drift < 0 || drift >= 0x10) slowDown = false;
            else r.Mode = 0;
        }
        bool aligned = false;
        if (slowDown)
        {
            int n = (drift << 2) >> 8 & 0x0F;   // BG2 slows down as it nears its place
            if (n == 0) aligned = true;
            else Bg2Drift = (ushort)-n;
        }
        if (aligned)
        {
            if (((SavedBg2 - bg2.Position) & 0x1FC) == 0) return GiveBackScroll(slot, r);
        }
        else if ((r.Size | r.Hit) != 0)
        {
            if (r.Y < 0xF000) r.Y += 0x80;   // left: sinks out of sight
            r.B--;
        }
        else
        {
            int k = (DestroyedSteps >> 1 & 3) + 1;
            if (k == 1) _e.Sounds.Add(0x45);
            DebrisOrSpark(r, k);
            r.B--;
        }
        if (r.B < 0x40)
        {
            if (r.B < 6) EraseRows((ushort)(r.B - 1));
            Fade = r.B << 1;
            BlendFadeAsked();
        }
        _e.MoveWithScenery(r);
        return Follow(r);
    }

    // $03:E3A0: the stage gets its scroll back ($03:B1DA: BG1 speeds up to $100 by 8 a step, BG2 at $98); score if destroyed
    private After GiveBackScroll(int slot, ObjectRecord r)
    {
        _e.SectionMode = 0;
        Scroll.Bg1.SetPosition(SavedBg1);
        _e.ScrollPosition = SavedBg1;
        _e.Offsets.LastPosition = SavedLastPosition;
        _e.Script!.PaletteRequest = 8;
        Scroll.Bg1.RampTarget = 0x100;
        Scroll.Bg1.RampStep = 8;
        Scroll.Bg2.Speed = 0x98;
        return (r.Size | r.Hit) == 0 ? _e.Die(slot, r) : After.Free;
    }

    // $03:E786 with $1F04: four BG1 tilemap rows of $1F cleared (the boss's picture goes away), from (timer - 1) x $80
    private void EraseRows(ushort timerLess1)
    {
        int address = ((timerLess1 << 8 | timerLess1 >> 8) & 0xFFFF) >> 1;
        for (int row = 0; row < 4; row++) _e.TileWrites.Add((address + 0x20 * row & 0xFFFF, 0x1F, 0x0000));
    }

    // $03:E61D: palette request $14 and the fade's blend, not during a hit flash
    private void BlendFadeAsked()
    {
        if (Flash != 0) return;
        _e.Script!.PaletteRequest = 0x14;
        BlendFade();
    }

    // $03:E628: weight ($FF - fade) / 4 x 2, list by bit 1 of $FF - fade
    private void BlendFade()
    {
        int v = (0xFF - Fade) & 0xFFFF;
        Blend((v & 2) != 0 ? FadeListOdd : FadeListEven, (v >> 2) << 1 & 0xFFFF);
    }

    // $03:E233
    private void Blend(int list, int weight) => _e.Blend(list, weight);

    // $03:E702: on even steps a spark ($00:C65C) near the boss, on odd steps a piece of debris (type $47, +10 = kind)
    private void DebrisOrSpark(ObjectRecord r, int kind)
    {
        if ((_e.Clock & 1) == 0)
        {
            int x = Swap((_e.Rng.Next() & 0x1F) - 0x10) + r.X & 0xFFFF;
            if ((x & 0x8000) != 0) return;
            var perspective = _e.Tables.Perspective;
            int yHigh = r.Y >> 8;
            // the perspective table read as a word: the next entry is the high byte
            int y = Swap((_e.Rng.Next() & 0x1F) + (perspective[yHigh] | perspective[yHigh + 1] << 8));
            _e.Effects?.Throw((ushort)x, (ushort)y, 0);
            return;
        }
        int s = _e.PoolB.Allocate();
        if (s < 0) return;
        var d = _e.PoolB.Slots[s];
        d.Kind = Debris;
        d.B = (ushort)kind;
        int side = Fade;
        if ((_e.Rng.Next() & 1) == 0) side = -side;
        d.X = (ushort)(Swap((side & 0xFFFF) >> 4) + r.X);
        d.Y = (ushort)(Swap((_e.Rng.Next() & 0x1F) - 0x10) + r.Y);
        (d.Vx, d.Vy) = _e.Tables.VelocityE129(_e.Rng.Next());   // $03:BD98
        d.Vy = 0x400;
        d.A = 0;
    }

    // $03:E645: by chance the falling shots in $30 steps, or missiles (two per difficulty level)
    private void Attack(ObjectRecord r)
    {
        if ((_e.Rng.Next() & 1) != 0) Missiles(r, 2 * (_e.Difficulty + 1));
        else FallingShotTimer = 0x30;
    }

    // $03:E68C: homing missiles (type $4D) at the boss, each with its own first angle
    private void Missiles(ObjectRecord r, int count)
    {
        _e.Sounds.Add(0x36);
        for (int k = count; k > 0; k--)
        {
            int s = _e.PoolB.Allocate();
            if (s < 0) return;
            var m = _e.PoolB.Slots[s];
            m.Kind = Missile;
            m.Size = 2;
            m.Hit = 0;
            m.Vx = m.Vy = 0;
            m.A = (ushort)((k << 4) + 0x68);
            m.B = 4;
            m.C = 4;
            m.D = 0x20;
            m.X = r.X;
            m.Y = r.Y;
        }
    }

    // $03:E6D4: three falling shots (pool A type $05) at the boss's offsets
    private void FallingShots(ObjectRecord r)
    {
        _e.Sounds.Add(0x1E);
        for (int k = 3; k > 0; k--)
        {
            int s = _e.SpawnBullet(FallingShot, r);
            if (s < 0) return;
            var b = _e.PoolA.Slots[s];
            EnemySystem.PlaceAt(b, r, _offsets[k]);
            b.Vx = 0;
            b.Vy = 0x280;
        }
    }

    // ---- its children ----

    // type $47, $03:E81C: debris, falling faster each step; +10 (B) is what it shows: 0 a short spin ($938B.., 16 steps),
    // 1 a still piece ($8C41), more an endless spin of explosion frames ($8C25..); +0E (A) counts its steps
    private After StepDebris(int slot, ObjectRecord r)
    {
        int vy = r.Vy + 8;
        r.Vy = (ushort)vy;
        _e.MoveWithVelocity(r, vy >> 16);
        if (r.Y >= 0xF000 || r.X >= 0x9000) return After.Free;
        if (r.B == 0)
        {
            if (++r.A >= 0x10) return After.Free;
            _e.Sprites?.DrawShip(0x938B + (r.A & 0x0C), r.X, r.Y);
        }
        else if (r.B == 1) _e.Sprites?.DrawShip(0x8C41, r.X, r.Y);
        else _e.Sprites?.DrawShip(0x8C25 + (++r.A & 0x0C), r.X, r.Y);
        return After.Keep;
    }

    // type $4D, $03:E7A9: a homing missile; every +10 (B) steps it turns: 6 toward the ship while +14 (D) turns are left, then
    // 4 a time (a slow circle); +0E (A) is its angle (a turn writes only its low byte), its hitbox comes after +12 (C) turns
    private After StepMissile(int slot, ObjectRecord r)
    {
        if (EnemySystem.TakeDamage(r)) return _e.Die(slot, r);
        int carry = 1;   // $02:BC3F leaves the carry set unless it killed
        if (--r.B == 0)
        {
            if (r.D == 0) r.A += 4;
            else
            {
                r.D--;
                // the 8-bit stretch ($E7C1-$E7D5): the angle to the ship ($03:B56F) and a turn by 6 ($02:BBA0), low byte only
                int target = _e.Angle(r.X >> 8, r.Y >> 8, _e.Ship.X >> 8, _e.Ship.Y >> 8);
                int angle = r.A & 0xFF;
                if (angle != target) angle = ((angle - target) & 0x80) == 0 ? angle - 6 : angle + 6;
                r.A = (ushort)(r.A & 0xFF00 | angle & 0xFF);
            }
            (r.Vx, r.Vy) = _e.Tables.VelocityBBAE(r.A & 0xFF);   // $03:BDA7
            carry = r.Vx >> 15;   // ASL of vx: twice as fast sideways
            r.Vx = (ushort)(r.Vx << 1);
            if (--r.C == 0) r.Mode = 0x0804;
            r.B = 8;
        }
        _e.MoveWithVelocity(r, carry);
        if (r.Y >= 0xC000 || r.X >= 0x9000) return After.Free;
        _e.Sprites?.DrawShip(0x93A7 + ((r.A & 0xF0) >> 1) + (_e.Clock & 4), r.X, r.Y);
        return After.Keep;
    }

    // pool A type $05, $02:86DB: a falling shot, drawn three times $600 apart upward ($02:B3E0)
    private After StepFallingShot(int slot, ObjectRecord r)
    {
        _e.MoveWithVelocity(r, 0);   // the pool loop's type x 3 addition leaves no carry
        if (r.Y >= 0xD000 || r.X >= 0x9000) return After.Free;
        int definition = 0x9383 + (_e.Clock & 4);
        for (int k = 0; k < 3; k++) _e.Sprites?.DrawLarge(definition, r.X, (ushort)(r.Y - 0x600 * k));
        return After.Keep;
    }

    // the high byte of a difference doubled, sign-extended from the difference's sign (ASL, then $00/$FF from the carry, XBA)
    private static ushort SignedHigh(int difference) =>
        (ushort)((difference << 1 >> 8 & 0xFF) | ((difference & 0x8000) != 0 ? 0xFF00 : 0));

    private static int Swap(int v) => (v << 8 & 0xFF00) | (v >> 8 & 0xFF);
}
