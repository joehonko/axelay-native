using Axelay.Core.Objects;
using Axelay.Core.Stage;

namespace Axelay.Core.Enemies;

/// <summary>
/// Stage 2's boss, type $71 (docs/stage2-findings.md section 14): a two-legged walker whose body is BG1's mode-7 picture. The
/// script makes one pool-B record (slot 0, $03:EBFA); its state 6 makes eleven more of the same type in slots 1-11 ($03:D592,
/// the states from $01:F100, not through the allocator), told apart by the state byte +0F (the step $03:EC35 jumps by it,
/// table $01:F136): the body (slot 0, states 0-$18), the legs (slots 1-2, $19-$1B), the legs' hitboxes (3-4, $2B-$2C), the core
/// (5, $29-$2A: the hit points), the cannon (6, $1C-$26), the gun (7, $2D-$31, its shots pool A $0B), two armour boxes (8-9,
/// $27-$28) and two cables (10-11, $32-$34).
/// Body record: +0F state, +13 timer, +14 the walking phase (the legs' angles follow its high byte), +16 the phase's speed, +0C
/// vy while no foot is down. The rest is in $0600-$061E (fields below). The picture side (the mode-7 matrix from the tilt, the
/// scroll from the core, the windows) is in <see cref="Picture"/>.
/// The cannon's beam (states $1E-$23, pool A $1D) is checked against the capture captures/boss2beam-* (findings section 18); its
/// charge draws a wedge into the colour window (<see cref="ColourWindow"/>, $03:B2CE) lit by the fixed colour.
/// </summary>
public sealed class Stage2Boss
{
    public const int Type = 0x71;

    // the parts' slots (the body is slot 0, $15B8)
    private const int LegA = 1, LegB = 2, Core = 5, Cannon = 6, GunSlot = 7;
    private const int CoreHitbox = 0x0C06;
    private const int GunShotType = 0x0B, BeamType = 0x1D, SmokeType = 0x45, DebrisType = 0x15;

    // $01:F100 + 2 x slot: +10's low byte (the angle on the core's ring) and the hit points, for the parts $03:F577 starts
    private static readonly int[] PartRing = [0, 0, 0, 0, 0, 0, 0xC8, 0x98, 0x00, 0xE0];
    private static readonly int[] PartSize = [0, 0, 0, 0, 0, 0, 0x01, 0xFF, 0x01, 0x01];

    // $01:F0FF: the first states of slots 1-11
    private static readonly int[] FirstStates = [0x19, 0x19, 0x2B, 0x2B, 0x29, 0x1C, 0x2D, 0x27, 0x27, 0x32, 0x32];

    // $01:F1E0: the debris offsets ($03:DC98 reads words at every byte: X from $F1E0 + 2i, Y from $F1E1 + 2i)
    private static readonly int[] DebrisBytes = [0x00, 0xF0, 0xF0, 0xEC, 0x10, 0x00, 0xEC, 0xF8, 0x00, 0x10, 0xF0, 0x23];

    private readonly EnemySystem _e;

    /// <summary>$060A: the leg the body stands on (its record address), 0 while no foot is down.</summary>
    public int StandingLeg { get; private set; }

    /// <summary>$060C: the tilt (an angle, 0-255: the mode-7 rotation and the parts' ring); $060D: the scale byte (4 from the
    /// opening on; the destruction shrinks it).</summary>
    public int Tilt { get; private set; }
    public int Scale { get; private set; }

    /// <summary>$0614: steps since the parts were made (the fade-in reads it), stops at $FFFF.</summary>
    public int Steps { get; private set; }

    /// <summary>$0616: the legs whose foot is down this step (bit 0 the first leg, bit 1 the second; the TSB of the leg's word
    /// +0E also sets its state in the high byte).</summary>
    public int FeetDown { get; private set; }

    /// <summary>$0618: the video-memory offset of the picture's upload (opening, destruction).</summary>
    public int Upload { get; private set; }

    /// <summary>$061A: the cables let go (set when the body has lowered itself).</summary>
    public int CablesFree { get; private set; }

    /// <summary>$061C: the phase's speed last seen (a change of direction fires the spread).</summary>
    private int _lastSpeed;

    /// <summary>The picture: <see cref="Stage2BossPicture"/>.</summary>
    public Stage2BossPicture Picture { get; } = new();

    public Stage2Boss(EnemySystem enemies)
    {
        _e = enemies;
        _e.RegisterInit(Type, Init);
        _e.RegisterEnemy(Type, Step);
        _e.RegisterParts(Type, IsPortedState);
        _e.RegisterBullet(GunShotType, StepGunShot);
        _e.RegisterBullet(BeamType, StepBeamPiece);
    }

    /// <summary>The ported states: all of them.</summary>
    public static bool IsPortedState(int state) => state <= 0x34;

    private ObjectRecord Slot(int s) => _e.PoolB.Slots[s];
    private ObjectRecord Body => Slot(0);
    private SpriteList? Sprites => _e.Sprites;

    // ---- record bytes ----
    private static int State(ObjectRecord r) => r.A >> 8;
    private static void SetState(ObjectRecord r, int state) => r.A = (ushort)(r.A & 0xFF | (state & 0xFF) << 8);
    private static void NextState(ObjectRecord r) => SetState(r, State(r) + 1);
    private static int Timer(ObjectRecord r) => r.C >> 8;   // +13
    private static void SetTimer(ObjectRecord r, int v) => r.C = (ushort)(r.C & 0xFF | (v & 0xFF) << 8);
    private static int XHigh(ObjectRecord r) => r.X >> 8;
    private static int YHigh(ObjectRecord r) => r.Y >> 8;
    private static void SetYHigh(ObjectRecord r, int v) => r.Y = (ushort)((v & 0xFF) << 8 | r.Y & 0xFF);
    private static int Signed(int word) => (short)(ushort)word;
    private int Sine(int angle) => _e.Tables.SineE329[angle & 0xFF];   // $02:BAA4

    // $03:EBFA: the body in slot 0 ($03:D592: +0E = 0, state 0, X $C000, no hit points, +14 = the body), $0600 = $71, the BG mode
    // below the HUD 7 ($0606), the BG1 fetch keeps no rows ($0830/$0832 = $FF/0), the window table $0920 off ($03:B500), and the
    // palette's first blend ($01:F1D7, weight $40)
    private void Init(ScriptRecord record)
    {
        MakeParts(0, [0]);
        _e.SectionMode = Type;
        Steps = 0;
        if (_e.SideGround is { } ground) (ground.ProtectFrom, ground.ProtectTo) = (0xFF, 0);
        Picture.Reset();
        _e.Blend(0xF1D7, 0x40);
    }

    // $03:D592: records from slot `first` on, one per state (word stores: +0E = slot index, +0F = state, +10's low byte 0)
    private void MakeParts(int first, IReadOnlyList<int> states)
    {
        for (int k = 0; k < states.Count; k++)
        {
            var r = Slot(first + k);
            r.A = (ushort)(first + k | states[k] << 8);
            r.B &= 0xFF00;
            r.Kind = Type;
            r.X = 0xC000;
            r.Size = 0;
            r.Hit = 0;
            r.D = (ushort)_e.PoolB.AddressOf(0);
        }
    }

    // $03:EC35: by state
    private After Step(int slot, ObjectRecord r)
    {
        int state = State(r);
        if (slot != 0) return StepPart(slot, r, state);
        switch (state)
        {
            case 0:   // $03:EC41
                Upload = CablesFree = 0;
                NextState(r);
                return After.Keep;
            case 1:   // $03:EC52: video memory $0000-$2000 cleared, $200 bytes a step
                Picture.Clear(Upload + 0x200);
                Upload += 0x200;
                if (Upload >= 0x2001) NextState(r);
                return After.Keep;
            case 2:   // $03:EC6C: the tilemap ($1B:F762 to word $20, rows of $80)
                Picture.Draw(_e, 0xF762, 0x20);
                Upload = 0;
                NextState(r);
                return After.Keep;
            case 3:   // $03:EC7E: the picture's tiles, $200 bytes a step
                if (UploadStep(out int size)) NextState(r);
                Upload = Upload + size & 0xFFFF;
                Tilt = 0;
                Scale = 4;
                return After.Keep;
            case 4: case 5:   // $03:EC78
                NextState(r);
                return After.Keep;
            case 6: return MakeAllParts(r);
            case 7: return Lower(r);
            case 8:   // $03:ED10: the phase on by $60 to the next turn, then the cables let go
                r.D += 0x60;
                if ((r.D & 0xFF00) == 0)
                {
                    NextState(r);
                    CablesFree = CablesFree + 1 & 0xFFFF;
                }
                return Lowered(r);
            case 9: return WaitForTheScroll(r);
            case 0x0A:   // $03:ED7A
                SetTimer(r, 0x40);
                NextState(r);
                return Walk(r);
            case 0x0B: return Walk(r);
            case 0x0C:   // $03:EE3E
                SetTimer(r, 0xC0);
                NextState(r);
                return TowardTheShip(r);
            case 0x0D: return Chase(r);
            case 0x0E:   // $03:EEA7: the legs stop, the cannon fires
                SetState(Slot(LegA), 0x1B);
                SetState(Slot(LegB), 0x1B);
                SetState(Slot(Cannon), 0x1E);
                SetTimer(Slot(Cannon), 0x40);
                NextState(r);
                return Common(r);
            case 0x0F:   // $03:EEBE: until the cannon is idle again, leaning toward its aim every 8 steps
                if (State(Slot(Cannon)) == 0x1D)
                {
                    NextState(r);
                    SetTimer(r, 0x20);
                }
                if ((_e.Clock & 7) == 0) TiltToward((Slot(Cannon).C & 0xFF) + 0x40);
                return LegsFollowTheTilt(r);
            case 0x10:   // $03:EEF6
                SetTimer(r, Timer(r) - 1);
                if (Timer(r) != 0) return LegsFollowTheTilt(r);
                SetState(Slot(LegA), 0x1A);
                SetState(Slot(LegB), 0x1A);
                SetState(r, 0x0A);
                return Common(r);
            case 0x11:   // $03:EF0B
                NextState(r);
                return Aim(r);
            case 0x12: return Aim(r);
            case 0x13: return FollowTheGun(r);
            case 0x14:   // $03:EF78
                SetTimer(r, 0x30);
                NextState(r);
                return Volley(r);
            case 0x15: return Volley(r);
            case 0x16: return Sink(r);
            case 0x17: return Dissolve(r);
            case 0x18: return Flash(r);
            default: throw new InvalidOperationException($"stage 2 boss state ${state:X2} is not the body's");
        }
    }

    // $03:F92E: the next $200 bytes (or the rest) of the picture's tiles ($7F:C000 + $0618, $35C0 bytes) to video memory; true
    // with the last ones
    private bool UploadStep(out int size)
    {
        int left = 0x35C0 - Upload & 0xFFFF;
        size = left < 0x200 ? left : 0x200;
        Picture.Uploaded = Upload + size;
        return left < 0x200;
    }

    // $03:EC96: slots 1-11 ($01:F0FF; the body keeps its state), the mode-7 registers ($03:F905), BG1's scroll $FF00, the body and
    // both legs at X $C000 / Y $2000, the body still with $C0 hit points, the phase and its speed $C000
    private After MakeAllParts(ObjectRecord r)
    {
        int keep = r.A >> 8 | (r.B & 0xFF) << 8;
        MakeParts(0, [0]);
        MakeParts(1, FirstStates);
        r.A = (ushort)(r.A & 0xFF | (keep & 0xFF) << 8);
        r.B = (ushort)(r.B & 0xFF00 | keep >> 8);
        Picture.Mode7 = true;
        Picture.ScrollX = Picture.ScrollY = 0xFF00;
        foreach (var p in new[] { r, Slot(LegA), Slot(LegB) })
        {
            p.X = 0xC000;
            p.Y = 0x2000;
        }
        r.Vx = r.Vy = 0;
        r.Size = 0xC0;
        r.Hit = 0;
        r.E = 0xC000;
        r.D = 0xC000;
        FeetDown = 0;
        NextState(r);
        return After.Keep;
    }

    // $03:ECDE: the split tables ($01:F11C, $01:F129: mode 7 from line 48), request 3 (the arena's IRQs); on once the body is left of X $8000
    private After Lower(ObjectRecord r)
    {
        Picture.Split = Stage2BossPicture.OpeningSplit;
        _e.Script!.PaletteRequest = 3;
        if (r.X < 0x8000) NextState(r);
        return Lowered(r);
    }

    // $03:ED22: the core $C0 hit points, the gun $FF; the legs' angles from the phase (the second mirrored about $C0)
    private After Lowered(ObjectRecord r)
    {
        SetSize(Slot(Core), 0xC0);
        SetSize(Slot(GunSlot), 0xFF);
        int phase = r.D >> 8;
        SetTimer(Slot(LegA), phase);
        SetTimer(Slot(LegB), 0x180 - phase);
        return TiltFromTheLegs(r);
    }

    private static void SetSize(ObjectRecord r, int size)
    {
        r.Size = (byte)size;
        r.Hit = 0;
    }

    // $03:ED40: until the stage scroll stops ($0810); then the arena's split (mode 7 from line 24), and it walks to X $6000
    private After WaitForTheScroll(ObjectRecord r)
    {
        if (_e.Scroll!.Bg1.Speed == 0)
        {
            NextState(r);
            Picture.Split = Stage2BossPicture.ArenaSplit;
        }
        SetSize(Slot(Core), 0xC0);
        SetSize(Slot(GunSlot), 0xFF);
        StartTheGun();
        SpeedToward(r, 0x6000, 0x100);
        return Phase(r, r.E);
    }

    // $03:ED84: walking; every 4 steps the timer down. With both feet down: the chase when the ship is below (or in reach) and
    // the timer under $40 on a step whose clock bit 7 is clear; past the edges of its walk it turns; at timer 0 the gun's volley
    // ($14) or the cannon ($0E) by where the ship and the cannon are
    private After Walk(ObjectRecord r)
    {
        if ((_e.Clock & 3) == 0 && Timer(r) != 0) SetTimer(r, Timer(r) - 1);
        if ((FeetDown + 1 & 3) != 0) return Stride(r);
        if (Timer(r) < 0x40 && (_e.Clock & 0x80) == 0 && ShipBelow(r))
        {
            SetState(r, 0x0C);
            return Stride(r);
        }
        int a = XHigh(Slot(LegB)), b = XHigh(Slot(LegA));
        bool turn;
        if ((r.E & 0x8000) != 0)
        {
            int x = (a - b & 0x80) == 0 ? a : b;
            turn = x >= 0x70;
        }
        else
        {
            int x = (a - b & 0x80) != 0 ? a : b;
            turn = (x & 0x80) != 0 || (x << 1 & 0xFF) < 0x30;
        }
        if (!turn)
        {
            if (Timer(r) != 0) return Stride(r);
            int attack = Attack(r);
            if (attack == 0) return Turn(r);
            SetState(r, attack);
        }
        return Turn(r);
    }

    // $03:EDD9: $14 (the volley) or $0E (the cannon), 0 for neither
    private int Attack(ObjectRecord r)
    {
        if (((_e.Ship.X >> 8) - XHigh(r) & 0x80) == 0) return 0x14;
        int cannon = XHigh(Slot(Cannon));
        if ((cannon & 0x80) != 0) return 0x14;
        if (cannon < 0x10) return 0;
        if (Slot(Core).Size < 0x90) return 0x0E;
        return (_e.Clock & 0x15) != 0 ? 0x14 : 0x0E;
    }

    // $03:EDFE: a change of direction fires the spread ($03:B27F); then the speed $C0 toward X $6000
    private After Turn(ObjectRecord r)
    {
        if (((r.E ^ _lastSpeed) & 0x8000) != 0) _e.Spread(r);
        _lastSpeed = r.E;
        SpeedToward(r, 0x6000, 0xC0);
        return Phase(r, r.E);
    }

    // $03:EE15: the phase on by the speed, or back by half of it while the core flashes from a hit
    private After Stride(ObjectRecord r)
    {
        if ((Slot(Core).Hit & 0xF8) != 0) return Phase(r, -(Signed(r.E) >> 1));
        return Phase(r, r.E);
    }

    // $03:EE87: the speed (+16) ±`speed`: positive while the target is left of the body
    private static void SpeedToward(ObjectRecord r, int target, int speed) =>
        r.E = (ushort)(((target - r.X) & 0x8000) != 0 ? speed : -speed);

    // $03:EE20: the phase on, the legs' angles from its high byte (the second half a turn on)
    private After Phase(ObjectRecord r, int by)
    {
        r.D = (ushort)(r.D + by);
        SetTimer(Slot(LegA), r.D >> 8);
        SetTimer(Slot(LegB), (r.D >> 8) + 0x80);
        return TiltFromTheLegs(r);
    }

    // $03:EE3E: toward the ship at speed $100
    private After TowardTheShip(ObjectRecord r)
    {
        SpeedToward(r, _e.Ship.X, 0x100);
        return Phase(r, r.E);
    }

    // $03:EE4A: the chase: $C0 steps (then twice the speed and the timer $FF); back to walking when the ship is above it; the gun
    // aims ($11) while the ship's X has bit 14 clear and the gun is still there; with both feet down it turns toward the ship
    private After Chase(ObjectRecord r)
    {
        SetTimer(r, Timer(r) - 1);
        if (Timer(r) == 0)
        {
            SetTimer(r, 0xFF);
            r.E = (ushort)(r.E << 1);
        }
        else if (!ShipBelow(r)) SetState(r, 0x0A);
        if ((_e.Ship.X & 0x4000) == 0 && Slot(GunSlot).Kind == r.Kind) SetState(r, 0x11);
        if ((FeetDown + 1 & 3) != 0) return Phase(r, r.E);
        return TowardTheShip(r);
    }

    // $03:EF0D: with both feet down and the body between X $4000 and $8000: back to walking when the ship is above it, else the
    // gun starts ($13) or, when it cannot, the volley ($14)
    private After Aim(ObjectRecord r)
    {
        if ((FeetDown + 1 & 3) != 0) return Stride(r);
        if (r.X is < 0x4000 or >= 0x8000) return Turn(r);
        if (!ShipBelow(r)) SetState(r, 0x0A);
        else if (StartTheGun()) NextState(r);
        else SetState(r, 0x14);
        return LegsFollowTheTilt(r);
    }

    // $03:EF43: while the gun fires, the body leans toward the gun's aim (every 4 steps, between $D0 and $40)
    private After FollowTheGun(ObjectRecord r)
    {
        var gun = Slot(GunSlot);
        if ((gun.Kind & 0xFF) != (r.Kind & 0xFF) || State(gun) == 0x31) SetState(r, 0x0A);
        else if ((_e.Clock & 3) == 0)
        {
            int aim = gun.C & 0xFF;
            if ((aim & 0x80) != 0) { if (aim < 0xD0) aim = 0xD0; }
            else if (aim >= 0x40) aim = 0x40;
            TiltToward(aim);
        }
        return LegsFollowTheTilt(r);
    }

    // $03:EF82: the volley: $30 steps, a spread every $20
    private After Volley(ObjectRecord r)
    {
        SetTimer(r, Timer(r) - 1);
        if (Timer(r) == 0) SetState(r, 0x0A);
        if ((Timer(r) & 0x1F) == 0) _e.Spread(r);
        return LegsFollowTheTilt(r);
    }

    // $03:EEDB: the legs' angles from the tilt (an eighth of it, signed) and the phase
    private After LegsFollowTheTilt(ObjectRecord r)
    {
        int a = (sbyte)Tilt >> 3;
        int angle = a + (r.D >> 8) & 0xFF;
        SetTimer(Slot(LegA), angle);
        SetTimer(Slot(LegB), angle + 0x80);
        return Common(r);
    }

    // $03:EFA0: the tilt toward the legs' mean angle + $90
    private After TiltFromTheLegs(ObjectRecord r)
    {
        int a = Slot(LegA).D & 0xFF, b = Slot(LegB).D & 0xFF;
        int half = (sbyte)(a - b & 0xFF) >> 1;
        TiltToward(half + b + 0x90);
        return Common(r);
    }

    // $03:F253: the tilt one step toward `target`
    private void TiltToward(int target)
    {
        int d = target - Tilt & 0xFF;
        if (d == 0) return;
        Tilt = (d & 0x80) != 0 ? Tilt - 1 & 0xFF : Tilt + 1 & 0xFF;
    }

    // $03:F22F: the ship is below the body (or less than $2000 above it)
    private bool ShipBelow(ObjectRecord r)
    {
        int d = _e.Ship.Y - r.Y;
        return d >= 0 || (d & 0xFFFF) >= 0xE000;
    }

    // $03:F23B: the gun (slot 7, still the boss's) idle at $2E starts aiming ($2F); false when it cannot
    private bool StartTheGun()
    {
        var gun = Slot(GunSlot);
        if ((gun.Kind & 0xFF) != Type || State(gun) != 0x2E) return false;
        SetState(gun, 0x2F);
        return true;
    }

    // $03:EFB5: the body stands on a leg whose foot is down (with both: the one whose hip is higher), or falls (vy + $20 up to
    // $200); a new standing leg makes a step's sound. Then the core's death, its flash, the fade-in, the body's sprite, the core
    // placed below the body, and the picture's matrix
    private After Common(ObjectRecord r)
    {
        int standing = 0;
        switch (FeetDown & 3)
        {
            case 0:
            {
                int vy = r.Vy + 0x20;
                int carry = vy >= 0x200 ? 1 : 0;
                if (carry == 0) r.Vy = (ushort)vy;
                _e.MoveWithVelocity(r, carry);
                break;
            }
            case 1: standing = 1; break;
            case 2: standing = 2; break;
            default:
            {
                var a = Slot(LegA);
                var b = Slot(LegB);
                int lb = YHigh(b) - (b.E >> 8) & 0xFF, la = YHigh(a) - (a.E >> 8) & 0xFF;
                standing = la >= lb ? 2 : 1;
                break;
            }
        }
        int address = 0;
        if (standing != 0)
        {
            var leg = Slot(standing);
            address = _e.PoolB.AddressOf(standing);
            int foot = Signed(leg.D >> 8 | (leg.E & 0xFF) << 8) >> 1;
            r.X = (ushort)(leg.X - foot);
            SetYHigh(r, YHigh(leg) - (leg.E >> 8));
            if (address != StandingLeg) _e.Sounds.Add(0x21);
        }
        StandingLeg = address;
        FeetDown = 0;
        var core = Slot(Core);
        if (core.Size == 0)
        {
            SetState(r, 0x16);
            _e.Ship.HoldBlink();
            _e.Sounds.Add(0x60);
            _e.Sounds.Add(0x47);
        }
        if (State(r) >= 0x0A)
        {
            if (core.Hit != 0) HitFlash((core.Hit & 1) != 0);
            else if ((Steps & 0xFF) < 0x40)
            {
                int w = (Steps & 0xFF) << 2 & 0xFF;
                if ((w & 0x80) != 0) w ^= 0xFF;
                _e.Blend(0xF1C1, w);
            }
        }
        return Drawn(r);
    }

    // $03:F05F: the hit flash: odd, the palette list $01:F1A0 ($00:8A2A); even, $01:F1A9 into entries 81-88 and $3CE0, $7DE0 into
    // entries 101 and 103
    private void HitFlash(bool odd)
    {
        Picture.Flash = odd ? Stage2BossPicture.FlashA : Stage2BossPicture.FlashB;
        if (_e.Data.Tables == null) return;
        if (odd) _e.Palette.LoadItems(_e.Data.Table("paletteListF1A0"));
        else
        {
            _e.Palette.Load(81, _e.Data.Table("flash71"));
            _e.Palette.Load(101, [0x3CE0]);
            _e.Palette.Load(103, [0x7DE0]);
        }
    }

    // $03:F0A7: the body's sprite ($9EC7), the core $B00 left of and $500 above the body, the matrix, the step count
    private After Drawn(ObjectRecord r)
    {
        Sprites?.DrawFlatAll(0x9EC7, r.X, r.Y >> 8);
        // $03:F0AE: entry 239 = bits 11-15 of |the word at $D5| (the clock $D6 above $D5, taken as 0 as on stage 1)
        int word = (_e.Clock & 0xFF) << 8;
        if ((word & 0x8000) != 0) word = 0x10000 - word;
        _e.Palette.Load(239, [(ushort)(word >> 11 & 0x1F)]);
        var core = Slot(Core);
        core.X = (ushort)(r.X - 0x0B00);
        core.Y = (ushort)(r.Y - 0x0500);
        return Counted();
    }

    // $03:F0D2: the matrix from the tilt and scale ($03:F923), the step count on (it stops at $FFFF)
    private After Counted()
    {
        Picture.SetMatrix(Tilt, Scale, _e.Tables.SineE129);
        if (Steps != 0xFFFF) Steps++;
        return After.Keep;
    }

    // $03:F0E2: killed: it sinks $29 a step with fires ($03:D69F) on 7 of 8 steps above Y $A000, flashing; at Y $B000 the
    // split tables are cleared ($03:F116: mode 7 ends), every part loses its hit points ($03:B262), five pieces of debris at the core, and the dissolve starts ($80)
    private After Sink(ObjectRecord r)
    {
        Picture.Sparkle = _e.Rng.Next() & 4;
        if (_e.Data.Tables != null)
        {
            var sparkle = _e.Data.Table("sparkle71");
            _e.Palette.Load(223, [sparkle[Picture.Sparkle / 2]]);
            _e.Palette.Load(255, [sparkle[Picture.Sparkle / 2 + 1]]);
        }
        r.Y += 0x29;
        if (r.Y >= 0xB000)
        {
            NextState(r);
            Picture.Split = null;
            Upload = 0;
            Picture.Dissolving = true;
            ShotDown(r);
            _e.Sounds.Add(0x60);
            SetTimer(r, 0x80);
            Debris(Slot(Core));
        }
        else if (r.Y < 0xA000 && (_e.Clock & 7) != 0) _e.FireOrBlast(r);
        HitFlash((_e.Clock & 1) != 0);
        return Drawn(r);
    }

    // $03:B262: every pool-B record of the boss's type gets +04 = 0, +05 = $FF (the legs and the cannon go)
    private void ShotDown(ObjectRecord r)
    {
        foreach (var p in _e.PoolB.Slots)
            if (p.Kind == r.Kind)
            {
                p.Size = 0;
                p.Hit = 0xFF;
            }
    }

    // $03:DC98: five type $15 (debris) at the core + the offsets $01:F1E0; the Y word's low byte is direct page $97 (left over)
    private void Debris(ObjectRecord core)
    {
        int y = (core.Y & 0xFF00) | DebrisYLow;
        for (int i = 0; i < 5; i++)
        {
            int s = _e.PoolB.Allocate();
            if (s < 0) return;
            var d = Slot(s);
            d.Kind = DebrisType;
            d.Mode = 0;
            d.Vx = 0x18;
            d.X = (ushort)(core.X + (DebrisBytes[2 * i] | DebrisBytes[2 * i + 1] << 8));
            d.Y = (ushort)(y + (DebrisBytes[2 * i + 1] | DebrisBytes[2 * i + 2] << 8));
        }
    }

    /// <summary>Direct page $97 when the debris is made (see <see cref="Debris"/>).</summary>
    public int DebrisYLow { get; set; }

    // $03:F155: the dissolve: fires, the picture's odd pixels cleared $200 bytes a step and uploaded again, the scale shrinks
    // over the last 8 steps; at the end the split tables are cleared again, the stage is won ($00:B9C1, $3000 points) and the white flash starts ($7C, the
    // same step)
    private After Dissolve(ObjectRecord r)
    {
        _e.FireOrBlast(r);
        Picture.DissolveStep(Upload, 0x200);
        _e.Palette.Load(80, new int[48]);   // $03:F187: entries 80-127 black
        if (UploadStep(out int size)) Upload = 0;
        else Upload = Upload + size & 0xFFFF;
        Picture.Zoom = 0x80 - Timer(r);
        if (Timer(r) >> 1 < 4) Scale = Timer(r) >> 1;
        SetTimer(r, Timer(r) - 1);
        if (Timer(r) == 0)
        {
            Picture.Split = null;
            _e.Ship.StartStageEnd();
            _e.AddScore(0x3000);
            NextState(r);
            SetTimer(r, 0x7C);
            return Flash(r);   // $03:F1E8 runs on into the flash
        }
        Picture.SetMatrix(Tilt, Scale, _e.Tables.SineE129);
        return Counted2();
    }

    private After Counted2()
    {
        if (Steps != 0xFFFF) Steps++;
        return After.Keep;
    }

    // $03:F1EA: the fixed colour fades from white; every 4 steps a piece of debris (type $15) at a random place
    private After Flash(ObjectRecord r)
    {
        int t = Timer(r);
        if (t != 0) SetTimer(r, t - 1);
        Picture.White = t >> 2;
        if ((_e.Clock & 3) == 0)
        {
            int s = _e.PoolB.Allocate();
            if (s >= 0)
            {
                var d = Slot(s);
                d.Kind = DebrisType;
                d.Mode = 0;
                d.Vx = 0x18;
                int n = _e.Rng.Next(out _) ;
                d.X = (ushort)(n >> 1);
                d.Y = (ushort)(((n & 1) != 0 ? 0xC000 : 0x1000) + ((n >> 1 & 0x0F) << 8 | FlashYLow));
            }
        }
        Picture.SetMatrix(Tilt, Scale, _e.Tables.SineE129);
        return Counted2();
    }

    /// <summary>Direct page $8F when the white flash's debris is made (its Y low byte; left over).</summary>
    public int FlashYLow { get; set; }

    // ---- the parts ----

    private After StepPart(int slot, ObjectRecord r, int state)
    {
        switch (state)
        {
            case 0x19: return StartLeg(r);
            case 0x1A: return Leg(slot, r);
            case 0x1B: return StraightenLeg(slot, r);
            case 0x1C:   // $03:F267
                r.Mode = 0x0804;
                r.Vx = 0;
                return StartPart(r);
            case 0x1D: return CannonIdle(r);
            case 0x1E:   // $03:F271: the beam's side (+12: the ship's half of the turn), $40 steps of charge, sound $31
                r.C = (ushort)(r.C & 0xFF00 | AimAtShip(r) + 0x40 & 0x80);
                r.Vx = 0x40;
                _e.Sounds.Add(0x31);
                NextState(r);
                return Charge(r);
            case 0x1F: return Charge(r);
            case 0x20:   // $03:F2F9: the beam's rows drawn into the picture, one a step, then the beam alone
                if (++r.Vx < 0x22) Picture.Draw(_e, 0xF750, 0x0122 - r.Vx);
                else NextState(r);
                return Beam(r);
            case 0x21: return Beam(r);
            case 0x22: case 0x25: return EraseBeamRow(r);   // $03:F3F2
            case 0x23:   // $03:F40D
                SetState(r, 0x1D);
                return CannonIdle(r);
            case 0x24: return EraseCannon(r);
            case 0x26: return _e.Explode(r, 1);   // $02:BCC4
            case 0x27:   // $03:F572
                r.Mode = CoreHitbox;
                return StartPart(r);
            case 0x28: return OnTheRing(r, 1);   // $03:F597
            case 0x29: case 0x2B:   // $03:F5D8, $03:F5D3
                r.Mode = CoreHitbox;
                SetSize(r, 0xC0);
                r.X = 0x8800;
                r.Y = 0;
                NextState(r);
                return After.Keep;
            case 0x2A:   // $03:F5EF: the core: hits flash it ($03:D5CE); the picture's scroll follows it
                if (r.Size != 0 && TakeHits(r)) SetSize(r, 0);
                Picture.ScrollTo(r);
                return After.Keep;
            case 0x2C: return After.Keep;   // the legs' hitboxes: the legs place them
            case 0x2D:   // $03:F445
                r.Mode = CoreHitbox;
                return StartPart(r);
            case 0x2E: return Gun(r);
            case 0x2F:   // $03:F45C: the gun's aim (+12) relative to its ring angle
                r.C = (ushort)(r.C & 0xFF00 | AimAtShip(r) - (r.B & 0xFF) & 0xFF);
                NextState(r);
                return Fire(r);
            case 0x30: return Fire(r);
            case 0x31:   // $03:F44D
                SetTimer(r, Timer(r) - 1);
                if (Timer(r) == 0) SetState(r, 0x2E);
                return Gun(r);
            case 0x32: return StartCable(r);
            case 0x33:   // $03:F8F1
                NextState(r);
                return CableToTheCore(r);
            case 0x34: return Cable(r);
            default: throw new InvalidOperationException($"stage 2 boss state ${state:X2} is not a part's");
        }
    }

    // $03:F577: the ring angle (+10) and hit points from $01:F100 by slot, at X $C000, Y 0
    private static After StartPart(ObjectRecord r)
    {
        int i = r.A & 0x0F;
        r.B = (ushort)(r.B & 0xFF00 | PartRing[i]);
        r.Size = (byte)PartSize[i];
        NextState(r);
        r.X = 0xC000;
        r.Y = 0;
        return After.Keep;
    }

    // $03:B56F
    private int AimAtShip(ObjectRecord r) => _e.Angle(r.X >> 8, r.Y >> 8, _e.Ship.X >> 8, _e.Ship.Y >> 8);

    // $03:F607 / $03:F78D: on the ring around the core at the tilt + +10: X by the sine x 2 x `scale`, Y by the cosine x 4 x `scale`
    private After OnTheRing(ObjectRecord r, int scale)
    {
        int angle = Tilt + r.B & 0xFF;
        int cos = Sine(angle - 0x40) << 2, sin = Sine(angle) << 1;
        var core = Slot(Core);
        r.X = (ushort)(core.X + sin * scale);
        r.Y = (ushort)(core.Y + cos * scale);
        return After.Keep;
    }

    // $03:F28D: the charge counts down (+0A). Each step the fixed colour $2132 = -count and a window wedge narrowing onto the beam's
    // direction ($03:B2CE, window 1 of <see cref="ColourWindow"/>), a spark thrown from the cannon at a random angle near the tilt, and the
    // cannon's colour (entry 102) reddening; at 0 the beam's first piece is drawn and the window table goes off ($03:B500)
    private After Charge(ObjectRecord r)
    {
        if (--r.Vx == 0)
        {
            NextState(r);
            Picture.Draw(_e, 0xF8C1, 0x0122);
            Picture.Window.Clear(0);
            return CannonIdle(r);
        }
        Picture.WriteFixedColour(-r.Vx & 0xFF);
        Picture.Window.Wedge(0, Tilt - 0x40 - ((r.Vx & 0xFF) >> 1), r.Vx + 1, r.X, r.Y, _e.Clock, _e.Tables.SineE129);
        int angle = (_e.Rng.Next() & 0x3F) + Tilt - 0x60;   // $02:BC15, $00:C65C
        _e.Effects?.Throw(r.X, r.Y, angle & 0xFF);
        if (_e.Data.Tables != null)
            _e.Palette.Load(102, [_e.Data.Table("cannon71")[0] & 0xFFE0 | 0x1F - (r.Vx - 1 >> 1) & 0xFFFF]);
        return CannonIdle(r);
    }

    // $03:F319: the beam: from the cannon along the tilt - $40 (steps of the sine, and twice the cosine), (+0A >> 1) + 1 pieces of
    // pool A $1D (each lives two steps: the ship's bullet check makes the beam deadly); one past the playfield's top or bottom
    // (Y - $2000 >= $B000) makes a spark there instead (type $11, the side view's small explosion, near it; sound $39 every 8
    // steps) and ends it, as do X going negative and a full pool. Every 4 steps the timer +13 down (sound $32), at 0 sound $33
    // and the beam goes ($03:F3DD)
    private After Beam(ObjectRecord r)
    {
        int dx = Sine(Tilt - 0x40), dy = Sine(Tilt - 0x80) << 1;
        int x = r.X, y = r.Y;
        for (int count = (r.Vx >> 1) + 1; count > 0; count--)
        {
            x = x + dx & 0xFFFF;
            if ((x & 0x8000) != 0) break;
            y = y + dy & 0xFFFF;
            if ((ushort)(y - 0x2000) >= 0xB000)
            {
                int s = _e.PoolB.Allocate();   // $02:AEAD
                if (s < 0) break;
                var spark = Slot(s);
                spark.Kind = _e.Explosion(EnemySystem.SmallExplosion);
                spark.Vx = 0x14;
                int n = _e.Rng.Next();   // $02:BC15: X and Y high bytes near the end ($1F0F), the low bytes left over
                spark.X = (ushort)(spark.X & 0xFF | ((n & 0x0F) - 8 + (x >> 8) & 0xFF) << 8);
                spark.Y = (ushort)(spark.Y & 0xFF | ((n >> 8 & 0x1F) - 0x10 + (y >> 8) & 0xFF) << 8);
                if ((_e.Clock & 7) == 0) _e.Sounds.Add(0x39);
                break;
            }
            int a = _e.PoolA.Allocate();   // $02:AE71
            if (a < 0) break;
            var piece = _e.PoolA.Slots[a];
            piece.Kind = BeamType;
            piece.X = (ushort)x;
            piece.Y = (ushort)y;
            piece.Mode++;
            piece.A = 0xFFFF;
        }
        if ((_e.Clock & 3) != 0) return CannonIdle(r);
        SetTimer(r, Timer(r) - 1);
        if (Timer(r) != 0)
        {
            _e.Sounds.Add(0x32);
            return CannonIdle(r);
        }
        _e.Sounds.Add(0x33);
        return EraseCannon(r);
    }

    // $03:F3DD: the cannon's beam picture erased and its colour back (state $22 after the beam, $25 at the boss's death)
    private After EraseCannon(ObjectRecord r)
    {
        NextState(r);
        Picture.Colour22CC = true;
        if (_e.Data.Tables != null) _e.Palette.Load(102, _e.Data.Table("cannon71"));   // $03:F3DF
        Picture.Draw(_e, 0xF8B0, 0x0122);
        return OnTheRing(r, 2);
    }

    // $03:F3F2: the beam's rows erased, one a step (+0A down to 0)
    private After EraseBeamRow(ObjectRecord r)
    {
        if (r.Vx == 0 || --r.Vx == 0) NextState(r);
        else Picture.Draw(_e, 0xF759, r.Vx + 0x100);
        return OnTheRing(r, 2);
    }

    // $03:C017: a piece of the beam: freed on its second step
    private static After StepBeamPiece(int slot, ObjectRecord r)
    {
        if (r.A == 0) return After.Free;
        r.A = 0;
        return After.Keep;
    }

    // $03:F415: idle; with no hit points left (the boss's death) its picture goes ($24, $22 beam rows)
    private After CannonIdle(ObjectRecord r)
    {
        if (r.Size == 0)
        {
            SetState(r, 0x24);
            r.Vx = (ushort)(r.Vx & 0xFF00 | 0x22);
            r.Size = 0;
        }
        return OnTheRing(r, 2);
    }

    // $03:F54C: the gun takes hits (sound 3; killed: $400 points, its picture erased, sound $45, a large explosion with sound
    // $23); on the ring
    private After Gun(ObjectRecord r)
    {
        if (r.Hit != 0)
        {
            if (EnemySystem.TakeDamage(r))
            {
                _e.AddScore(0x0400);
                Picture.Draw(_e, 0xF82F, 0x0224);
                _e.Sounds.Add(0x45);
                _e.Sounds.Add(0x23);
                return _e.Explode(r, 3);
            }
            _e.Sounds.Add(3);
        }
        return OnTheRing(r, 2);
    }

    // $03:F46A: the gun fires on odd timer values (its muzzle picture, a pool-A $0B along the tilt + $A8 at 8 x the speed of
    // $02:BBAE): with timer bit 1 a grenade (+0E = $8000 | timer word >> 2; sound $2E with bit 2; +10 ^= 5), else a casing
    // thrown back (+0E = $18, vx random) with smoke ($45) when bit 2 is set; on even values its picture. Every 8 steps it aims
    // again ($2F); at timer 0 it rests ($31)
    private After Fire(ObjectRecord r)
    {
        int timer = r.C >> 8 | (r.D & 0xFF) << 8;   // the word at +13
        if ((timer & 1) != 0)
        {
            Picture.Draw(_e, (timer & 2) != 0 ? 0xF8A9 : 0xF8A2, 0x04A4);
            int s = _e.SpawnBullet(GunShotType, r);
            if (s >= 0)
            {
                var b = _e.PoolA.Slots[s];
                var (vx, vy) = _e.Tables.VelocityBBAE(Tilt + 0xA8 & 0xFF);
                b.Vx = (ushort)(vx << 3);
                b.Vy = (ushort)(vy << 3);
                int t = 0x8000 | timer >> 2;
                if ((timer & 2) != 0)
                {
                    b.A = (ushort)t;
                    if ((t & 1) != 0) _e.Sounds.Add(0x2E);
                    r.B ^= 5;
                }
                else
                {
                    b.Vx = (ushort)(b.Vx << 1);
                    b.X -= b.Vx;
                    b.Vy = (ushort)(b.Vy << 1);
                    b.Y -= b.Vy;
                    b.Vx = (ushort)(((_e.Rng.Next() & 0xFF) << 1) + 0x100);
                    b.Vy = 0;
                    b.A = 0x18;
                    if ((timer & 4) != 0)
                    {
                        int m = _e.PoolB.Allocate();
                        if (m >= 0)
                        {
                            var smoke = Slot(m);
                            smoke.Kind = SmokeType;
                            smoke.X = b.X;
                            smoke.Y = b.Y;
                            smoke.Vx = (ushort)((_e.Rng.Next() & 0x7F) + 0x20);
                            smoke.Vy = 0xFE00;
                            smoke.A = 0x1C;
                        }
                    }
                }
            }
        }
        else Picture.Draw(_e, (timer & 2) != 0 ? 0xF88D : 0xF878, 0x0428);
        SetTimer(r, Timer(r) - 1);
        if (Timer(r) == 0) NextState(r);
        else if ((Timer(r) & 7) == 0) SetState(r, State(r) - 1);
        return Gun(r);
    }

    // $03:D5CE with the hitbox $0C06: a hit takes the damage, starts the flash (+05 = 8) and takes the hitbox away (sound 9);
    // while it has none the flash counts down and the hitbox comes back at 0. True when the hit killed it
    private bool TakeHits(ObjectRecord r)
    {
        if (r.Mode == 0)
        {
            if (r.Hit != 0) r.Hit--;
            if (r.Hit == 0) r.Mode = CoreHitbox;
            return false;
        }
        if (r.Hit == 0) return false;
        bool dead = EnemySystem.TakeDamage(r);
        r.Hit = 8;
        r.Mode = 0;
        _e.Sounds.Add(9);
        return dead;
    }

    // ---- the legs ----
    // +13 the leg's angle (the body sets it), +14/+15 the knee's two angles ($03:F807), +0A/+0B the thigh and +0C/+0D the shin
    // (dx, dy bytes), +16/+17 the foot from the hip (doubled)

    // $03:F62C: $40 hit points, hitbox $0C06, X $C000, the knee for angle 0, no vectors
    private After StartLeg(ObjectRecord r)
    {
        SetSize(r, 0x40);
        r.Mode = CoreHitbox;
        r.X = 0xC000;
        Knee(r, 0);
        r.Vx = r.Vy = 0;
        NextState(r);
        return After.Keep;
    }

    // $03:F656: the leg straightens toward $C0 one step at a time, then walks again
    private After StraightenLeg(int slot, ObjectRecord r)
    {
        DrawLeg(slot, r);
        int d = 0xC0 - Timer(r) & 0xFF;
        if (d == 0) SetState(r, 0x1A);
        else SetTimer(r, (d & 0x80) == 0 ? Timer(r) + 1 : Timer(r) - 1);
        return Bend(r);
    }

    // $03:F672
    private After Leg(int slot, ObjectRecord r)
    {
        DrawLeg(slot, r);
        return Bend(r);
    }

    // $03:F675: the knee from the angle, the scenery's move, the vectors; no hit points left: a burst (sound 6, $02:BD54)
    private After Bend(ObjectRecord r)
    {
        Knee(r, Timer(r));
        _e.MoveWithScenery(r);
        int a1 = r.D & 0xFF;
        int thighX = (Sine(a1) << 2) >> 8 & 0xFF, thighY = (Sine(a1 - 0x40) << 2) >> 8 & 0xFF;
        r.Vx = (ushort)(thighX | thighY << 8);
        int a2 = (r.D & 0xFF) + (r.D >> 8) & 0xFF;
        int shinX = (Sine(a2) << 2) >> 8 & 0xFF, shinY = (Sine(a2 - 0x40) << 2) >> 8 & 0xFF;
        r.Vy = (ushort)(shinX | shinY << 8);
        r.E = (ushort)((shinX + thighX) << 1 & 0xFF | ((shinY + thighY) << 1 & 0xFF) << 8);
        if (r.Size != 0) return After.Keep;
        _e.Sounds.Add(6);
        return _e.Explode(r, 2);
    }

    // $03:F807: the knee's two angles for the leg's angle `a` (+14 = the hip's, +15 = the knee's bend); also stage 6's walker $74 (Stage6Types)
    private static void Knee(ObjectRecord r, int a) => r.D = KneeAngles(a);

    /// <summary>$03:F807 as a word: the hip's angle in the low byte, the knee's bend in the high byte.</summary>
    public static ushort KneeAngles(int a)
    {
        int high, low;
        if ((a & 0x80) == 0)
        {
            int t = -(a >> 2) & 0xFF;
            high = t + 0x80 & 0xFF;
            low = 0x20 + t & 0xFF;
        }
        else
        {
            int d = a - 0xC0 & 0xFF;
            if ((d & 0x80) != 0) d = -d & 0xFF;
            int h = d >> 1;
            int d2 = d + h & 0xFF;
            int m = (a - 0x80 & 0xFF) >> 2;
            high = m + 0x40 + h & 0xFF;
            low = 0x60 - d2 + m & 0xFF;
        }
        return (ushort)(high | low << 8);
    }

    // $03:F6CB: the foot is down when its Y high + 8 is $C8 or more ($0616 |= +0E). A leg the body does not stand on hangs from
    // the hip (X from +16, Y halfway between its own and the hip's + +17). Drawn from the foot up (definitions from $01:F1EB by
    // the slot's parity: the foot by whether it is down and the knee's angle, the shin, the thigh, the knee joint by the angle);
    // the leg's hitbox (two slots on) sits at the knee
    private void DrawLeg(int slot, ObjectRecord r)
    {
        var body = Body;
        int y = r.Y;
        if ((YHigh(r) + 8 & 0xFF) >= 0xC8) FeetDown |= r.A;
        if (_e.PoolB.AddressOf(slot) != StandingLeg)
        {
            r.X = (ushort)(body.X + (Signed((r.E & 0xFF) << 8) >> 1));
            int sum = (YHigh(body) + (r.E >> 8) & 0xFF) + YHigh(r);
            y = (sum >> 1 & 0xFF) << 8 | y & 0xFF;
        }
        int defs = (r.A & 1) != 0 ? 0x9ECB : 0x9F23;
        int foot = (r.A & FeetDown & 3) != 0 ? 0x13 : r.D >= 0x2000 ? 0x15 : 0x14;
        Sprites?.DrawFlatAll(defs + 4 * foot, r.X, r.Y >> 8);
        int x0 = r.X, y0 = r.Y;
        var (x1, y1) = Up(x0, y0, r.Vy);
        var (x2, y2) = Up(x1, y1, r.Vy);
        var box = Slot(slot + 2);
        box.X = (ushort)x2;
        box.Y = (ushort)y2;
        Sprites?.DrawFlatAll(defs + 4, (ushort)x2, y2 >> 8);
        var (x3, y3) = Up(x2, y2, r.Vx);
        Sprites?.DrawFlatAll(defs, (ushort)x3, y3 >> 8);
        int joint = ((r.D & 0xFF) + (r.D >> 8) + 0x40 & 0x78) >> 1;
        Sprites?.DrawFlatAll(defs + 8 + joint, (ushort)x1, y1 >> 8);
        r.X = (ushort)x0;
        r.Y = (ushort)y;
    }

    // $03:F7A1: up one segment (dx, dy bytes): Y high - dy, X - dx x $100 / 2 (signed)
    private static (int X, int Y) Up(int x, int y, int vector)
    {
        int dy = vector >> 8, dx = vector & 0xFF;
        return (x - (Signed(dx << 8) >> 1) & 0xFFFF, ((y >> 8) - dy & 0xFF) << 8 | y & 0xFF);
    }

    // ---- the cables (slots 10-11) ----

    // $03:F849: from the top ($1000) at the body's X + $01:F1EF/$F1F3, piece $9F5B/$9F47 (+16); the end (vx, vy) at that X, $8000
    private After StartCable(ObjectRecord r)
    {
        bool second = (r.A & 1) != 0;
        r.X = (ushort)((second ? 0xE000 : 0x5000) + Body.X);
        r.Vx = r.X;
        r.E = (ushort)(second ? 0x9F47 : 0x9F5B);
        r.Y = 0x1000;
        r.Vy = 0x8000;
        NextState(r);
        return After.Keep;
    }

    // $03:F871: a chain of 7 pieces toward its end (an eighth of the way each); freed once the end is less than $800 below
    // or above... (|dy| / 8 under $100). Once the cables let go the end follows the chain's last piece, else the core
    private After Cable(ObjectRecord r)
    {
        _e.MoveWithScenery(r);
        int dx = Signed(r.Vx - r.X) >> 3;
        int dy = (r.Vy - r.Y) >> 1;   // the 17-bit difference halved, then signed / 4
        dy = Signed(dy & 0xFFFF) >> 2;
        if ((dy < 0 ? -dy : dy) < 0x100) return After.Free;
        int x = r.X, y = r.Y;
        for (int k = 0; k < 7; k++)
        {
            Sprites?.DrawFlatAll(r.E, (ushort)x, (y & 0xFFFF) >> 8);
            x = x + dx & 0xFFFF;
            y = y + dy & 0xFFFF;
        }
        if (CablesFree == 0) return CableToTheCore(r);
        r.Vx = (ushort)(x + (dx >> 1));
        r.Vy = (ushort)(y + (dy >> 1));
        return After.Keep;
    }

    // $03:F8F3
    private After CableToTheCore(ObjectRecord r)
    {
        r.Vx = Slot(Core).X;
        r.Vy = Slot(Core).Y;
        return After.Keep;
    }

    // ---- pool A $0B: the gun's shots ($03:D41C) ----

    // +0E negative: a grenade: moves (carry 0), bursts at Y $2000 + $A800 or more (a small explosion when +0E & 3 = 3), freed
    // past X $9800 ($A000 - $800), drawn $DFD5 ($01:DEF9). Else a casing: +0E counts down to its end; below Y $C800 it bounces
    // (vy a quarter, upward; Y on the tile row above), falls $80 a step, freed at Y $F000 or X $9000, drawn $01:EFAD by +0E
    private After StepGunShot(int slot, ObjectRecord r)
    {
        if ((r.A & 0x8000) != 0)
        {
            _e.MoveWithVelocity(r, 0);
            if ((ushort)(r.Y - 0x2000) >= 0xA800)
            {
                if ((r.A & 3) == 3)
                {
                    int s = _e.PoolB.Allocate();
                    if (s >= 0)
                    {
                        var b = Slot(s);
                        b.Kind = _e.Explosion(EnemySystem.SmallExplosion);
                        b.Mode = 0;
                        b.X = r.X;
                        b.Y = r.Y;
                        b.Vx = 0x1C;
                    }
                }
                return After.Free;
            }
            if ((ushort)(r.X + 0x800) >= 0xA000) return After.Free;
            Sprites?.DrawBulletFlat(0xDFD5, r.X, r.Y, carry: 0);
            return After.Keep;
        }
        if (--r.A == 0) return After.Free;
        if (r.Y >= 0xC800)
        {
            int vy = (r.Vy & 0x8000) != 0 ? r.Vy : -r.Vy & 0xFFFF;
            vy = 0x8000 | vy >> 1;
            r.Vy = (ushort)(0x8000 | vy >> 1);
            r.Y = (ushort)(((r.Y >> 8 & 0xF8) - 1 & 0xFF) << 8);
        }
        int fall = r.Vy + 0x80;
        r.Vy = (ushort)fall;
        _e.MoveWithVelocity(r, fall >> 16);   // the carry of CLC ADC #$80
        if (r.Y >= 0xF000 || r.X >= 0x9000) return After.Free;
        Sprites?.DrawBulletFlat(CasingFrames[(r.A << 1 & 0x0C) >> 2], r.X, r.Y, carry: 0);
        return After.Keep;
    }

    // $01:EFAD + 4k: the casing's spin
    private static readonly int[] CasingFrames = [0xEFBD, 0xEFC1, 0xEFC5, 0xEFBD];
}
