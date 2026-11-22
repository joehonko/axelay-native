using Axelay.Core.Objects;
using Axelay.Core.Stage;

namespace Axelay.Core.Enemies;

/// <summary>
/// Stage 1's final boss (type $3A; docs/enemy-findings.md section 11): one script object that becomes nine pool-B records of
/// type $3A, told apart by their state byte +0F (the run handler $03:D7A2 jumps by it): the body (slot 0, states 0-$0F), the
/// arm (slot 1, $10-$1A), the legs (slots 2-5, $1B-$1F) and three contact boxes (slots 6-8, $20-$22). The body is drawn on
/// BG1 (tilemap pieces from bank $1B, asked for as <see cref="EnemySystem.TilemapPieces"/>), so it takes over BG1's scroll:
/// $1E22 and $1E20 follow it. Ported (M4 steps 9a-9e): the init, the body's states 0-$0F (the destruction), the arm with its segments,
/// the legs (their fall with pool A $1A), the contact boxes, the children (type $89) and the kill's debris (type $15).
/// Record (body): +0E slot index, +0F state, +13 timer (some states store a word there, which clears +14's low byte), +14 the
/// leg it bent (states $0D/$0E); the rest of its state is in $0600-$064B (fields below).
/// </summary>
public sealed class FinalBoss
{
    public const int Type = 0x3A;

    /// <summary>The ported states: all of them (since M4 step 9e; the parts stayed stand-ins by state while they were ported).</summary>
    public static bool IsPortedState(int state) => state <= 0x22;

    // $01:EFE1: the parts' first states, slots 0-8
    private static readonly int[] FirstStates = [0x00, 0x16, 0x1B, 0x1B, 0x1B, 0x1B, 0x20, 0x20, 0x20];

    private const ushort BodyHitbox = 0x0C06, Slot8Hitbox = 0x140A;
    private const int Arm = 1, ArmStart = 0x10, ArmIdle = 0x16, ArmGone = 0x17, ArmSweeping = 0x12, Segment = 0x19;
    private const int ArmPieces = 0x8E93, ArmGlow = 0x8F13, ArmShotType = 0x10;
    private const int LegWalking = 0x1C, LegBending = 0x1D;
    private const int ChildType = 0x89, ChildKind = 8, ChildPicture = 0x8F5F;
    private const int Thread = 0x8F33, GlowList = 0xF08D, FlashList = 0xF095, FlashListB = 0xF09F, FlashListC = 0xF0A9;
    private const int DestructionPieces = 0x8C25, DestructionList = 0xF079, DestructionListB = 0xF083, DebrisType = 0x15, LegFalling = 0x1F, LegWeight = 0x1A;

    private readonly EnemySystem _e;
    private readonly IReadOnlyList<int> _table, _pieces, _opening, _parts, _arm;

    /// <summary>$0604: the script record's trigger word.</summary>
    public int ScriptWord { get; private set; }

    /// <summary>$0612: the walking phase (a byte; the legs' +11 follow it).</summary>
    public int Phase { get; private set; }

    /// <summary>$0614: the children ($89) that ran since the body's last step (each adds 1; the body clears it).</summary>
    public int Children { get; set; }

    /// <summary>$0616 and $061A: the mouth's two counters; $0618 and $061C: the values last drawn.</summary>
    public int MouthA { get; private set; }
    public int MouthB { get; private set; }
    private int _shownMouthA, _shownMouthB;

    /// <summary>$060C and $060E: the phase's bit 7 (as $8000) last drawn in the picture's two halves.</summary>
    private int _shownHalfA, _shownHalfB;

    /// <summary>$061E: the picture for fewer than 60 hit points was drawn.</summary>
    public bool Weakened { get; private set; }

    /// <summary>$0622: the arm's segment records (pool-B addresses, 0 = none) by index & $0F.</summary>
    private readonly int[] _segments = new int[16];

    /// <summary>$0642, $0644/$0646: the side branch the segments draw (the last chain's angle - $48, its two sines).</summary>
    private int _branchAngle, _branchVx, _branchVy;

    /// <summary>$9E (direct page): the chain piece's definition, as the arm left it (the segments draw with it).</summary>
    private int _chainPiece = ArmPieces;

    /// <summary>$0648: times it was killed.</summary>
    public int Killed { get; private set; }

    /// <summary>$064A: the descent's picture pieces drawn (0-6).</summary>
    public int PictureStep { get; private set; }

    public FinalBoss(EnemySystem enemies)
    {
        _e = enemies;
        _table = enemies.Data.Table("finalBoss");
        _pieces = enemies.Data.Table("finalBossPieces");
        _opening = enemies.Data.Table("finalBossOpening");
        _parts = enemies.Data.Table("finalBossParts");
        _arm = enemies.Data.Table("finalBossArm");
        _e.RegisterInit(Type, Init);
        _e.RegisterEnemy(Type, Step);
        _e.RegisterParts(Type, IsPortedState);
        _e.RegisterEnemy(ChildType, StepChild);
        _e.RegisterEnemy(DebrisType, StepDebris);
        _e.RegisterBullet(LegWeight, StepLegWeight);
    }

    private StageScroll Scroll => _e.Scroll ?? throw new InvalidOperationException("the final boss needs the stage scroll");
    private ObjectRecord Slot(int s) => _e.PoolB.Slots[s];

    // ---- record bytes ----
    private static int State(ObjectRecord r) => r.A >> 8;
    private static void SetState(ObjectRecord r, int state) => r.A = (ushort)(r.A & 0xFF | state << 8);
    private static void NextState(ObjectRecord r) => SetState(r, State(r) + 1);   // INC +0F (it never wraps)
    private static int Timer(ObjectRecord r) => r.C >> 8;                           // +13
    private static void SetTimer(ObjectRecord r, int v) => r.C = (ushort)(r.C & 0xFF | (v & 0xFF) << 8);
    private static int TimerWord(ObjectRecord r) => r.C >> 8 | (r.D & 0xFF) << 8;  // +13/+14
    private static void SetTimerWord(ObjectRecord r, int v)
    {
        SetTimer(r, v);
        r.D = (ushort)(r.D & 0xFF00 | v >> 8 & 0xFF);
    }
    private static void SetPhaseByte(ObjectRecord r, int v) => r.B = (ushort)(r.B & 0xFF | (v & 0xFF) << 8);   // +11

    // $03:D764 (no common init): $0600-$064B cleared, then the section mode, the palette request, $1E1A; $03:D6FB clears every
    // pool-B record (+00, +02) and $03:D592 writes slots 0-8 directly (not through the allocator)
    private void Init(ScriptRecord record)
    {
        ScriptWord = record.TriggerWord;
        Phase = Children = MouthA = MouthB = _shownMouthA = _shownMouthB = _shownHalfA = _shownHalfB = Killed = PictureStep = 0;
        Weakened = false;
        Array.Clear(_segments);
        _branchAngle = _branchVx = _branchVy = 0;
        _e.HScroll!.Quarter = 0;   // $0602
        _e.SectionMode = Type;
        _e.Script!.PaletteRequest = 0x0E;
        _e.MainScreen = 0x16;
        foreach (var r in _e.PoolB.Slots) r.Free();
        for (int s = 0; s < FirstStates.Length; s++)
        {
            var r = Slot(s);
            r.A = (ushort)(s | FirstStates[s] << 8);   // +0E slot index, +0F state (two word stores: +10's low byte is cleared)
            r.B &= 0xFF00;
            r.Kind = Type;
            r.X = 0xC000;
            r.Size = 0;
            r.Hit = 0;
            r.D = (ushort)_e.PoolB.AddressOf(0);   // +14: the body
        }
    }

    // $03:D7A2: by state
    private After Step(int slot, ObjectRecord r)
    {
        switch (State(r))
        {
            case 0x10: return StartArm(r);
            case 0x11: return ArmWait(r);
            case 0x12: return ArmCharge(r);
            case 0x13: return ArmFire(r);
            case 0x14: return ArmTrack(r);
            case 0x15: case 0x17: return Retract(r);
            case 0x16: case 0x18:   // $03:DEC5: idle
                _e.Ship.SlowMove = false;
                return After.Keep;
            case 0x19: return StepSegment(r);
            case 0x1A: return FreeSegment(r);
            case 0x1B: return StartLeg(r);
            case 0x1C: return Walk(r, 0);
            case 0x1D: return Bend(r);
            case 0x1E: return Straighten(r);
            case 0x1F: return Fall(r);
            case 0x20: return StartBox(r);
            case 0x21: return FollowWith(r, Slot(Arm));
            case 0x22: return FollowWith(r, Slot(0));
            case 0: return WaitForTheScroll(r);
            case 1: return Descend(r);
            case 2: return Open(r);
            case 3: return PickDirection(r);
            case 4: return MoveOn(r);
            case 5: case 0x0C: return PhaseBack(r);
            case 6:   // $03:D948
                SetTimerWord(r, 9);
                NextState(r);
                return Tail(r);
            case 7: return OpenMouth(r);
            case 8: return MakeChildren(r);
            case 9:   // $03:D9C6: the phase on by 1 for 32 steps
                Phase = Phase + 1 & 0xFF;
                SetTimer(r, Timer(r) - 1);
                if (Timer(r) == 0) NextState(r);
                return Tail(r);
            case 0x0A: return ArmOrFire(r);
            case 0x0B: return WaitForTheArm(r);
            case 0x0F: return Destroy(slot, r);
            case 0x0D: return BendALeg(r);
            case 0x0E:   // $03:D922: until the bent leg walks again
                if (State(_e.PoolB.Slots[(r.D - _e.PoolB.AddressOf(0)) / 24]) == LegWalking) SetState(r, 3);
                return AfterPicture(r);
            default: throw new InvalidOperationException($"final boss state ${State(r):X2} is not the body's");
        }
    }

    // $03:D7AE: HDMA channel 7 off (BG1 flat); until the stage scroll stops ($0810 = 0), then above the screen, descending,
    // with 240 hit points
    private After WaitForTheScroll(ObjectRecord r)
    {
        _e.Bg1Flat = true;   // $420C = $78
        if (Scroll.Bg1.Speed != 0) return After.Keep;
        r.X = 0x4000;
        r.Y = 0xFFC0;
        r.D = 1;
        r.Vy = 0x80;
        r.Vx = 0;
        r.Size = 0xF0;
        r.E &= 0xFF00;
        NextState(r);
        Phase = 0;
        return Descending(r);
    }

    // $03:D7E8: down to Y $7000, then up; the picture in six steps
    private After Descend(ObjectRecord r)
    {
        _e.MainScreen = 0x17;
        if (r.Y < 0x8000 && r.Y >= 0x7000)
        {
            r.Vy = 0xFF80;
            NextState(r);
        }
        if (PictureStep < 6)
        {
            if (PictureStep == 4) Piece(_pieces[1], 0x82);
            else if (PictureStep == 5) Piece(_pieces[2], 0x90);
            else Piece(_opening[PictureStep], (PictureStep << 7) + 0x86);
            PictureStep++;
        }
        return Descending(r);
    }

    // $03:D840: rising; the phase up to $40; below Y $3000 it opens (its hitbox and slot 8's)
    private After Open(ObjectRecord r)
    {
        if (Phase < 0x40)
        {
            Phase++;
            for (int leg = 2; leg <= 5; leg++) SetPhaseByte(Slot(leg), Phase);
        }
        if (r.Y >= 0x3000) return Descending(r);
        var box = Slot(8);
        box.Mode = Slot8Hitbox;
        SetState(box, 0x22);
        r.Mode = BodyHitbox;
        NextState(r);
        return Tail(r);
    }

    // $03:D877: a random direction ($01:F031 by the quarter it is in, + 0-$1E), at double speed on a random bit; for $40 steps
    private After PickDirection(ObjectRecord r)
    {
        int quarter = (r.Y >> 15) << 1 | r.X >> 14 & 1;
        ushort v = _e.Rng.Next();
        int angle = (v & 0x1E) + _table[quarter] & 0xFF;
        var (vx, vy) = _e.Tables.VelocityBBAE(angle);
        if ((v & 1) != 0)
        {
            vx = (ushort)(vx << 1);
            vy = (ushort)(vy << 1);
        }
        r.Vx = vx;
        r.Vy = vy;
        SetTimer(r, 0x40);
        NextState(r);
        return Tail(r);
    }

    // $03:D8B3: on until a bound (X $3000-$5000, Y $0800-$8000, in the direction it moves) or the timer; then a random bit picks
    // the mouth (state 5) or straight to the arm (state $0A)
    private After MoveOn(ObjectRecord r)
    {
        bool stop;
        if ((r.X & 0x8000) != 0) stop = true;
        else stop = (r.Vx & 0x8000) != 0 ? r.X < 0x3000 : r.X >= 0x5000;
        if (!stop) stop = (r.Vy & 0x8000) != 0 ? r.Y < 0x0800 : r.Y >= 0x8000;
        if (!stop)
        {
            SetTimer(r, Timer(r) - 1);
            if (Timer(r) != 0) return Tail(r);
        }
        r.Vx = 0;
        r.Vy = 0;
        if ((_e.Rng.Next() & 1) == 0) NextState(r);
        else SetState(r, 0x0A);
        return Tail(r);
    }

    // $03:DA11 (states 5 and $0C): the phase back to 0 by 1 a step
    private After PhaseBack(ObjectRecord r)
    {
        Phase = ((Phase & 0x80) != 0 ? Phase + 1 : Phase - 1) & 0xFF;
        if (Phase == 0) NextState(r);
        return Tail(r);
    }

    // $03:D952: the mouth opens (both counters + 1 every 4 steps) for 9 steps, then the children
    private After OpenMouth(ObjectRecord r)
    {
        SetTimer(r, Timer(r) - 1);
        if (Timer(r) != 0)
        {
            if ((Timer(r) & 3) == 0)
            {
                MouthA++;
                MouthB++;
            }
            return Tail(r);
        }
        SetTimerWord(r, 0x0A);
        NextState(r);
        return MakeChildren(r);
    }

    // $03:D975: sound $1D; a child $89 a step (common init kind 8; at most 4 alive, beside the body by $01:F039) for 10 steps;
    // then the mouth closes and the phase runs on for 32 steps
    private After MakeChildren(ObjectRecord r)
    {
        _e.Sounds.Add(0x1D);
        if (Children < 4)
        {
            int s = _e.CreateOfKind(ChildKind, default);   // placement mode 7: nothing from the record
            if (s >= 0)
            {
                var c = Slot(s);
                c.Kind = ChildType;
                c.Vx = 0;
                c.Vy = 0;
                c.A = 0;
                c.D = (ushort)(_table[8 + 2 * Children] | _table[9 + 2 * Children] << 8);
                c.X = (ushort)(c.D + r.X);
                c.Y = r.Y;
            }
        }
        int timer = TimerWord(r) - 1 & 0xFFFF;   // a word: +14's low byte was cleared by the stores of states 6 and 7
        SetTimerWord(r, timer);
        if (timer != 0) return Tail(r);
        MouthA = MouthB = 0;
        SetTimerWord(r, 0x20);
        NextState(r);
        return Tail(r);
    }

    // $03:D9D5: once no child is left: the arm starts (if it is idle), or an aimed bullet (once the arm is gone); then moves on
    private After ArmOrFire(ObjectRecord r)
    {
        if (Children != 0) return Tail(r);
        var arm = Slot(Arm);
        int armState = State(arm);
        if (armState >= ArmGone)
        {
            _e.Fire(r);   // $02:C327
            SetState(r, 3);
        }
        else if (armState == ArmIdle)
        {
            arm.A = (ushort)(arm.A & 0xFF | ArmStart << 8);   // $03:DD2E: a word store, +10's low byte cleared
            arm.B &= 0xFF00;
            arm.Kind = r.Kind;
            NextState(r);
        }
        else SetState(r, 3);
        return Tail(r);
    }

    // $03:D9FC: until the arm sweeps; then the bend (state $0C) if the ship is held ($0362), else moves on
    private After WaitForTheArm(ObjectRecord r)
    {
        if (State(Slot(Arm)) < ArmSweeping) return Tail(r);
        if (_e.Ship.SlowMove) NextState(r);
        else SetState(r, 3);
        return Tail(r);
    }

    // $03:D902: one of two legs ($01:F035, by a random bit) bends; the phase and picture wait
    private After BendALeg(ObjectRecord r)
    {
        int bit = _e.Rng.Next() & 1;
        int address = _e.PoolB.AddressOf(0) + (_table[4 + 2 * bit] | _table[5 + 2 * bit] << 8);
        r.D = (ushort)address;
        SetState(_e.PoolB.Slots[(address - _e.PoolB.AddressOf(0)) / 24], LegBending);
        NextState(r);
        return AfterPicture(r);
    }

    // ---- every body step ----

    // $03:DA22: the phase (+ |vx| / 16) into the legs' +11 (offsets $80, 0, $C0, $40: the walking cycle), then one picture piece
    // when a value it shows changed (else the eye by the clock); fewer than 60 hit points once: the arm leaves
    private After Tail(ObjectRecord r)
    {
        int speed = (r.Vx & 0x8000) != 0 ? -r.Vx & 0xFFFF : r.Vx;
        Phase = Phase + (speed >> 4) & 0xFF;
        SetPhaseByte(Slot(3), Phase);
        SetPhaseByte(Slot(2), Phase + 0x80);
        SetPhaseByte(Slot(5), Phase + 0x40);
        SetPhaseByte(Slot(4), Phase + 0xC0);

        int half = (Phase & 0x80) << 8;
        if (half != _shownHalfA)
        {
            _shownHalfA = half;
            Piece(_pieces[half != 0 ? 1 : 0], 0x82);
        }
        else if (half != _shownHalfB)
        {
            bool carry = half >= _shownHalfB;   // left by the comparison
            _shownHalfB = half;
            Piece(_pieces[carry ? 3 : 2], 0x90);
        }
        else if (MouthA != _shownMouthA)
        {
            _shownMouthA = MouthA;
            Piece(_pieces[4 + (MouthA & 3)], 0x108);
        }
        else if (MouthB != _shownMouthB)
        {
            _shownMouthB = MouthB;
            Piece(_pieces[8 + (MouthB & 3)], 0x10D);
        }
        else if (!Weakened && (r.Size | r.Hit << 8) < 0x3C)   // $15BC as a word: not while it flashes
        {
            Weakened = true;
            Piece(0xF5C6, 0x16A);
            SetState(Slot(Arm), ArmGone);
            Debris(r, 1, PieceRunHigh);
            _e.Sounds.Add(0x39);
        }
        else Piece(_pieces[12 + (_e.Clock >> 4 & 3)], 0x10B);
        return AfterPicture(r);
    }

    // $03:EB3F leaves $96 at the start of the last run it drew; for the piece $F5C6 that is $1B:F5E4, and $03:DCB3 reads its
    // high byte ($97) as the debris' Y low byte
    private const int PieceRunHigh = 0xF5;

    // $03:DCB3: <paramref name="count"/> records of type $15 (debris; its step comes in M4 step 9e) in pool B, at the body + the
    // offsets $01:F040 + 2i (X) and $F041 + 2i (Y, added to the perspective row at the body's Y with <paramref name="yLow"/>), vx $18
    private void Debris(ObjectRecord r, int count, int yLow)
    {
        int row = _e.Tables.Perspective[r.Y >> 8] << 8 | yLow;
        for (int i = 0; i < count; i++)
        {
            int s = _e.PoolB.Allocate();
            if (s < 0) return;
            var d = Slot(s);
            d.Kind = DebrisType;
            d.Mode = 0;
            d.Vx = 0x18;
            d.X = (ushort)(r.X + (_table[0x0F + 2 * i] | _table[0x10 + 2 * i] << 8));
            d.Y = (ushort)(row + (_table[0x10 + 2 * i] | _table[0x11 + 2 * i] << 8));
        }
    }

    // $03:DB0B: the glow (not while it flashes), the move, the hit flash's blends, damage, then BG1 follows
    private After AfterPicture(ObjectRecord r)
    {
        if (r.Hit == 0) _e.Glow(GlowList, _e.Clock);   // $03:D710
        Move(r);
        if (r.Mode == 0 && (r.Hit & 1) != 0)
        {
            int weight = (r.Hit >> 2) << 5;
            if ((r.Hit & 2) == 0) _e.Blend(FlashList, weight);
            else
            {
                _e.Blend(FlashListB, weight);
                _e.Blend(FlashListC, weight);
            }
        }
        if (TakeHits(r)) Kill(r);
        return FollowFromTable(r);
    }

    // $03:DB7D: BG1 follows the body through the perspective table at its Y
    private After FollowFromTable(ObjectRecord r)
    {
        int yHigh = r.Y >> 8;
        if (yHigh == 0xFF) throw new NotSupportedException("final boss at Y high $FF: the word read of $01:E729 leaves the table");
        // $03:DB7D: the perspective table at Y's high byte, read as a word (the next entry is its low byte)
        int word = _e.Tables.Perspective[yHigh + 1] | _e.Tables.Perspective[yHigh] << 8;
        return Follow(r, word);
    }

    // $03:D5CE with the hitbox $0C06: a hit takes the damage, starts the flash (+05 = 8) and takes the hitbox away (sound 9);
    // while it has none the flash counts down and the hitbox comes back at 0. True when the hit killed it
    private bool TakeHits(ObjectRecord r)
    {
        if (r.Mode == 0)
        {
            if (r.Hit != 0) r.Hit--;
            if (r.Hit == 0) r.Mode = BodyHitbox;
            return false;
        }
        if (r.Hit == 0) return false;
        bool dead = EnemySystem.TakeDamage(r);
        r.Hit = 8;
        r.Mode = 0;
        _e.Sounds.Add(9);
        return dead;
    }

    // $03:DB56: killed: the destruction (state $0F, 127 steps), the arm retracts, every part loses its hit points ($03:B262),
    // and $00:B9C1 starts the stage end (the ship cannot be hit, $0328 = $200). The children see Killed and die
    private void Kill(ObjectRecord r)
    {
        Killed = Killed + 1 & 0xFF;
        SetState(r, 0x0F);
        SetState(Slot(Arm), ArmGone);
        SetTimer(r, 0x7F);
        ShotDown(r);   // $03:B262
        _e.Sounds.Add(0x60);
        _e.Ship.StartStageEnd();
    }

    // $03:B262: every pool-B record of the body's type (all its parts, the arm's segments included) gets +04 = 0, +05 = $FF;
    // the legs fall when they see it
    private void ShotDown(ObjectRecord r)
    {
        foreach (var p in _e.PoolB.Slots)
            if (p.Kind == r.Kind)
            {
                p.Size = 0;
                p.Hit = 0xFF;
            }
    }

    // $03:DC14 (state $0F): 8 explosion sprites scattered over it, the destruction's blends (weight 255 - timer), sinking at vy $40
    // without a hitbox; debris ($03:D69F) while the timer word is $25 or more, seven type $15 at 5; at the timer's end (or below
    // the screen) the parts lose their hit points again, BG1 goes off ($1E1A = $16) and it dies (score $2000, a large explosion)
    private After Destroy(int slot, ObjectRecord r)
    {
        for (int n = 8; n != 0; n--)
        {
            var (x, y) = Scatter(r, 0x1F1F);
            _e.Sprites?.DrawLarge(DestructionPieces + ((n & 6) << 1), x, y);   // $02:B3E0
        }
        int weight = 0xFF - Timer(r) & 0xFF;
        _e.Blend(DestructionList, weight);
        _e.Blend(DestructionListB, weight);
        if (r.Y < 0xFE00)
        {
            r.Vy = 0x40;
            r.Vx = 0;
            Move(r);
            r.Mode = 0;   // no hitbox
            SetTimer(r, Timer(r) - 1);
            if (Timer(r) != 0)
            {
                int left = TimerWord(r) - 5 & 0xFFFF;   // a word: +14 is 0 here; below 5 it wraps (debris)
                if (left == 0) Debris(r, 7, _e.Palette.End >> 8 & 0xFF);   // $97: left by the blend just before ($F083: $23E0)
                else if (left >= 0x20) _e.FireOrBlast(r);
                return FollowFromTable(r);
            }
        }
        ShotDown(r);   // again
        _e.MainScreen = 0x16;   // BG1 off
        return _e.Die(slot, r);
    }

    // $03:D295: a point within +-mask of the record (one random number for each half of the mask, both as words): A = the mask,
    // the Y half's mask is the word at $8F, i.e. $1F in its high byte and $8F's own byte below (Hypothesis: taken as $1F; it moves
    // the sprite by a fraction at most)
    private (ushort X, ushort Y) Scatter(ObjectRecord r, int mask)
    {
        int x = (Swap(_e.Rng.Next()) & mask) << 1 & 0xFFFF;
        x = x - mask + r.X & 0xFFFF;
        int y = (Swap(_e.Rng.Next()) & mask) << 1 & 0xFFFF;
        y = y - mask + r.Y & 0xFFFF;
        return ((ushort)x, (ushort)y);
    }

    private static int Swap(int v) => (v << 8 | v >> 8) & 0xFFFF;

    // $03:DBCA (states 0-2 before it opens): the move, the thread above it, BG1 by its Y alone
    private After Descending(ObjectRecord r)
    {
        Move(r);
        DrawThread(r.X, r.Y - 0x1000 & 0xFFFF);
        return Follow(r, (r.Y >> 8) * 0x101);
    }

    // $03:DBE4: thread pieces every $1000 upward from <paramref name="y"/> (none from $F000 on), through a record at direct page $8C
    private void DrawThread(ushort x, int y)
    {
        for (; y < 0xF000; y = y - 0x1000 & 0xFFFF)
        {
            int definition = Thread + (_e.Rng.Next() & 0x1C);
            _e.Sprites?.DrawFlatAll(definition, x, y >> 8);
        }
    }

    // $03:DB88: BG1 follows the body: $1E22 = the high byte of $5000 - the word (sign from the borrow), the arm's Y = the
    // perspective index nearest the word's low byte + $28 ($03:DD08), its X the body's, $1E20 = the high byte of
    // 2 x ($3080 - X) (sign from the doubling); the children's count starts again
    private After Follow(ObjectRecord r, int word)
    {
        int up = 0x5000 - word;
        ushort bg1 = (ushort)((up & 0xFFFF) >> 8 | (up < 0 ? 0xFF00 : 0));
        Scroll.Bg1.SetPosition(bg1);
        _e.ScrollPosition = bg1;
        var arm = Slot(Arm);
        arm.Y = (ushort)(NearestRow(word + 0x28 & 0xFF) << 8);
        arm.X = r.X;
        int across = 0x3080 - r.X & 0xFFFF;
        ushort pixels = (ushort)((across << 1 & 0xFFFF) >> 8 | ((across & 0x8000) != 0 ? 0xFF00 : 0));
        _e.HScroll!.SetPixels(pixels);
        _e.ScrollPixels = pixels;
        Children = 0;
        return After.Keep;
    }

    // $03:DD08: a binary search of the perspective table (bytes 0-254) for a value
    private int NearestRow(int value)
    {
        int low = 0, at = 0;
        for (int step = 0x7F; step != 0; step >>= 1)
        {
            at = low + step & 0xFF;
            int v = _e.Tables.Perspective[at];
            if (v == value) break;
            if (v < value) low = at;
        }
        return at;
    }

    // ---- the arm (slot 1) ----
    // The body places it every step (X its own, Y a perspective row, $03:DB88). +10 the aim (the angle to the ship, held to
    // $70-$90), +12 the chains' length, +13 timer, +14 the tip's angle (it follows the ship). Four chains of pieces fan out from it
    // ($01:F04F offsets from the aim; the one within 4 of the tip points at the tip and holds the ship, $0362); one chain a step is
    // drawn, and along three of them every second piece from the fourth gets a segment record (state $19)

    private static int Length(ObjectRecord r) => r.C & 0xFF;                                         // +12
    private static void SetLength(ObjectRecord r, int v) => r.C = (ushort)(r.C & 0xFF00 | v & 0xFF);
    private static int Aim(ObjectRecord r) => r.B & 0xFF;                                            // +10
    private static int Tip(ObjectRecord r) => r.D & 0xFF;                                            // +14

    // $03:DD35: the segment list cleared, one piece long, aimed at the ship (held to $70-$90), 64 steps
    private After StartArm(ObjectRecord r)
    {
        Array.Clear(_segments);
        SetLength(r, 1);
        int aim = Math.Clamp(AimAtShip(r), 0x70, 0x90);
        r.B = (ushort)aim;   // +11 = 0
        SetTimer(r, 0x40);
        NextState(r);
        return After.Keep;
    }

    // $03:DD6D: 64 steps with a thread above it (from $3000 above its perspective row); then sound $35 and the charge
    private After ArmWait(ObjectRecord r)
    {
        SetTimer(r, Timer(r) - 1);
        if (Timer(r) == 0)
        {
            SetTimer(r, 0x40);
            NextState(r);
            _e.Sounds.Add(0x35);
        }
        int yHigh = r.Y >> 8;
        if (yHigh == 0xFF) throw new NotSupportedException("final boss arm at Y high $FF: the word read of $01:E729 leaves the table");
        int word = _e.Tables.Perspective[yHigh + 1] | _e.Tables.Perspective[yHigh] << 8;
        DrawThread(r.X, word - 0x3000 & 0xFFFF);
        return After.Keep;
    }

    // $03:DDD3: a glow at the arm (by the clock), then as $14 (its 64 steps)
    private After ArmCharge(ObjectRecord r)
    {
        _e.Sprites?.DrawLargeAll(ArmGlow + (_e.Clock & 0x0C), r.X, r.Y);
        return ArmTrack(r);
    }

    // $03:DDB3: shots (pool A $10) at the aim + $01:F053 offsets, one more on each difficulty setting; then 32 steps of tracking
    private After ArmFire(ObjectRecord r)
    {
        for (int y = _e.Difficulty + 1; y != 0; y--) Shoot(r, _arm[3 + y] + Aim(r) & 0xFF);
        SetTimer(r, 0x20);
        NextState(r);
        return Chains(r);
    }

    // $03:D3B0: a falling shot (pool A $10, run by Stage1Types.StepBomb) at the arm along the angle, drawn $8F13 + its frame
    private void Shoot(ObjectRecord r, int angle)
    {
        int s = _e.SpawnBullet(ArmShotType, r);
        if (s < 0) return;
        var b = _e.PoolA.Slots[s];
        b.D = (ushort)(b.D & 0xFF00 | angle);
        (b.Vx, b.Vy) = _e.Tables.VelocityE129(angle);   // $03:BD98
        b.E = ArmGlow;
        b.B = 0x0C;
        _e.Sounds.Add(0x1B);
    }

    // $03:DDE2: until the timer runs out the tip follows the ship and the chains grow by one every second step (up to $17)
    private After ArmTrack(ObjectRecord r)
    {
        _e.Ship.SlowMove = false;
        SetTimer(r, Timer(r) - 1);
        if (Timer(r) == 0)
        {
            NextState(r);
            return After.Keep;
        }
        r.D = (ushort)AimAtShip(r);   // +15 = 0
        if ((_e.Clock & 1) == 0 && Length(r) < 0x17) SetLength(r, Length(r) + 1);
        return Chains(r);
    }

    // $03:DD9B ($15, and $17 once the arm is lost): the tip at 0, the chains shrink by one every second step; at 0 it is idle
    private After Retract(ObjectRecord r)
    {
        _e.Ship.SlowMove = false;
        r.D = 0;
        if ((_e.Clock & 1) == 0)
        {
            if (Length(r) == 0)
            {
                NextState(r);
                return After.Keep;
            }
            SetLength(r, Length(r) - 1);
            if (Length(r) == 0)
            {
                NextState(r);
                return After.Keep;
            }
        }
        return Chains(r);
    }

    // $03:DE05: the four chains, from the last offset ($01:F052) to the first; the one within 4 of the tip takes the tip's
    // angle and holds the ship. Only chain y with (y ^ clock) & 3 = 0 is drawn; chains 4-2 make segments (chain 1 none); each
    // drawn chain leaves the side branch at its angle - $48 for the segments
    private After Chains(ObjectRecord r)
    {
        for (int y = 4; y != 0; y--)
        {
            int angle = _arm[y - 1] + Aim(r) & 0xFF;
            if ((angle + 4 - Tip(r) & 0xFF) < 8)
            {
                _e.Ship.SlowMove = true;
                angle = Tip(r);
            }
            if (((y ^ _e.Clock) & 3) != 0) continue;
            _chainPiece = ChainPiece(angle);
            int countdown = y == 1 ? 0 : 4;
            Chain(r, angle, Length(r), countdown, y == 1 ? 0 : 1);
            _branchAngle = angle - 0x48 & 0xFF;
            _branchVx = _e.Tables.SineE329[_branchAngle];
            _branchVy = _e.Tables.SineE329[_branchAngle - 0x40 & 0xFF];
            _chainPiece = ChainPiece(_branchAngle);
        }
        return After.Keep;
    }

    // $03:DF20: the chain piece by angle (32 directions)
    private static int ChainPiece(int angle) => ArmPieces + ((angle + 4 & 0xF8) >> 1);

    // $03:DECC: a chain along the angle (vx, vy from the sines $02:BAA4)
    private void Chain(ObjectRecord from, int angle, int count, int countdown, int index) =>
        Chain(from, _e.Tables.SineE329[angle], _e.Tables.SineE329[angle - 0x40 & 0xFF], count, countdown, index);

    // $03:DEE0: <paramref name="count"/> pieces (a byte: 0 is 256) from the record on by (vx, vy) until Y would go above $1000,
    // through a record at direct page $8E; when the countdown (a byte) reaches 0 the piece there gets segment `index`, and the
    // countdown starts again at 2
    private void Chain(ObjectRecord from, int vx, int vy, int count, int countdown, int index)
    {
        int x = from.X, y = from.Y;
        do
        {
            x = x + vx & 0xFFFF;
            int next = y + vy & 0xFFFF;
            if (next < 0x1000) return;
            y = next;
            _e.Sprites?.DrawLarge(_chainPiece, (ushort)x, (ushort)y);   // $02:B3E4
            countdown = countdown - 1 & 0xFF;
            if (countdown == 0)
            {
                PlaceSegment(index, (ushort)x, (ushort)y);
                countdown = 2;
                index = index + 1 & 0xFF;
            }
            count = count - 1 & 0xFF;
        } while (count != 0);
    }

    // $03:DE81: segment `index` (list $0622 by index & $0F) moved to the piece, or made there (pool B, $02:AEAD; type $3A,
    // state $19, +12 the index) when the list has none
    private void PlaceSegment(int index, ushort x, ushort y)
    {
        int i = index & 0x0F;
        if (_segments[i] != 0)
        {
            var seg = SlotAt(_segments[i]);
            seg.X = x;
            seg.Y = y;
            return;
        }
        int s = _e.PoolB.Allocate();
        if (s < 0) return;
        var r = Slot(s);
        r.Kind = Type;
        r.X = x;
        r.Y = y;
        SetLength(r, index);
        SetState(r, Segment);
        _segments[i] = _e.PoolB.AddressOf(s);
    }

    // $03:DF35: a segment the arm did not move this step (Y 0) is freed; else it draws +12 pieces of the side branch and waits
    // (Y = 0) for the arm to move it again
    private After StepSegment(ObjectRecord r)
    {
        if (r.Y == 0) return FreeSegment(r);
        Chain(r, _branchVx, _branchVy, Length(r), 0, 0);
        r.Y = 0;
        return After.Keep;
    }

    // $03:DF5A: off the list (by its index & $0F), freed
    private After FreeSegment(ObjectRecord r)
    {
        _segments[r.C & 0x0F] = 0;
        return After.Free;
    }

    // Type $89, the children the body makes in state 8 (pool B, X beside the body, +14 the angle out from it). +0E (a word) the
    // state: 0 aim, 1 move away (48 steps), 2 fire at the ship (16 steps), 3 on: move until it leaves the screen. +10 timer,
    // +12 a length that grows while it moves: every 4th step (by $0614) a short arm back toward the body, +12 >> 3 pieces

    // $03:E149: damage; it dies with the body too; counts itself in $0614
    private After StepChild(int slot, ObjectRecord r)
    {
        if (EnemySystem.TakeDamage(r) || Killed != 0) return _e.Die(slot, r);   // $03:E145
        Children++;
        switch (r.A)
        {
            case 0:   // $03:E19D
                r.C = 1;
                (r.Vx, r.Vy) = _e.Tables.VelocityE129(r.D);   // $03:BD98
                r.B = 0x30;
                r.A++;
                break;
            case 1:
                MoveChild(r);
                break;
            case 2:   // $03:E185: a shot at the ship when the timer's low bits (by difficulty, $01:F06F) are 0
                if ((r.B & _parts[0x11 + _e.Difficulty] & 0xFF) == 0) Shoot(r, AimAtShip(r));   // $03:D3A9
                r.B--;
                if (r.B == 0) r.A++;
                break;
            default:   // $03:E161: freed below Y $F000 or right of X $9000
                if (r.Y >= 0xF000 || r.X >= 0x9000) return After.Free;   // $02:BE7D
                MoveChild(r);
                break;
        }
        _e.Sprites?.DrawShip(ChildPicture + ((_e.Clock & 0x0C) == 0 ? 4 : _e.Clock & 0x0C), r.X, r.Y);   // $02:AFC8
        int count = (r.C & 0xFF) >> 3;
        if (((Children ^ _e.Clock) & 3) == 0 && count != 0)
        {
            int angle = r.D & 0xFF ^ 0x80;
            _chainPiece = ChainPiece(angle);   // $9E: the arm's segments draw with it if they run after
            Chain(r, angle, count, 0, 0);   // countdown 0: no segments
        }
        return After.Keep;
    }

    // $03:E173: move; the length grows; at the timer's end +10 = 16 and the next state
    private static void MoveChild(ObjectRecord r)
    {
        Move(r);
        r.C++;
        r.B--;
        if (r.B != 0) return;
        r.B = 0x10;
        r.A++;
    }

    // $03:B56F: the angle from the record to the ship (position high bytes)
    private int AimAtShip(ObjectRecord r) => _e.Angle(r.X >> 8, r.Y >> 8, _e.Ship.X >> 8, _e.Ship.Y >> 8);

    private ObjectRecord SlotAt(int address) => Slot((address - _e.PoolB.AddressOf(0)) / 24);

    // ---- the legs (slots 2-5) ----
    // +10 the knee value last turned into an angle, +11 the knee value (the body writes it: the walking phase), +12 the body,
    // +14's low byte the angle (vx/vy follow it), +16 the upper piece's definition

    private static int Knee(ObjectRecord r) => r.B >> 8;   // +11

    // $03:DFAD: hitbox $0804, 128 hit points, the body; the knee straight
    private After StartLeg(ObjectRecord r)
    {
        r.Mode = 0x0804;
        r.Size = 0x80;
        r.Hit = 0;
        r.C = (ushort)_e.PoolB.AddressOf(0);
        NextState(r);
        r.B = 0;   // +11 = 0, then +10 = +11 (two byte stores)
        return Angle(r, 0);
    }

    // $03:DFC8 (state $1C, and $1D/$1E when they are done): the angle from the knee when it changed (halved unless
    // <paramref name="full"/>), then placed under the body and drawn. With no hit points left (the kill, $03:B262) it falls
    private After Walk(ObjectRecord r, int full)
    {
        if (r.Size == 0) return StartFall(r);
        return WalkOn(r, full);
    }

    // $03:DFD1
    private After WalkOn(ObjectRecord r, int full)
    {
        if (Knee(r) == (r.B & 0xFF)) return PlaceLeg(r);
        r.B = (ushort)(r.B & 0xFF00 | Knee(r));
        return Angle(r, full);
    }

    // $03:DF7A: a pool-A record of type $1A at the body (vx by slot & 3 from $01:F057, vy 0) that the leg hangs from from now on
    // (+12), state $1F. Without room in pool A it explodes (Hypothesis: the code pushes X once more there; not reached)
    private After StartFall(ObjectRecord r)
    {
        int s = _e.SpawnBullet(LegWeight, Slot(0));
        if (s < 0)
        {
            EnemySystem.Explode(r);
            return After.Keep;
        }
        var w = _e.PoolA.Slots[s];
        w.Vx = (ushort)(_arm[8 + 2 * (r.A & 3)] | _arm[9 + 2 * (r.A & 3)] << 8);
        w.Vy = 0;
        r.C = (ushort)_e.PoolA.AddressOf(s);
        SetState(r, LegFalling);
        return Fall(r);
    }

    // $03:E12C (state $1F): below Y $C000 it explodes; else a small blast every 4th step (by slot and clock), then as it walks,
    // hanging from its falling record (the angle is not halved again: $90 as earlier code left it, Hypothesis: 0)
    private After Fall(ObjectRecord r)
    {
        if (r.Y >= 0xC000)
        {
            EnemySystem.Explode(r);
            return After.Keep;
        }
        if (((r.A ^ _e.Clock) & 3) == 0) _e.SmallBlastAt(r);
        return WalkOn(r, 0);
    }

    // pool A type $1A, $03:BD7A: a fallen leg's weight: falls faster by 8 a step, freed off the screen (Y >= $F000 or X >= $9000);
    // not drawn
    private After StepLegWeight(int slot, ObjectRecord r)
    {
        int vy = r.Vy + 8;
        r.Vy = (ushort)vy;
        _e.MoveWithVelocity(r, vy >> 16);   // $02:AF18 with the carry of the add
        return r.Y >= 0xF000 || r.X >= 0x9000 ? After.Free : After.Keep;
    }

    // type $15, $02:C55D: the kill's debris: rides on the scenery, freed when X + $800 reaches $A000 or its timer (+0A) runs out;
    // drawn $8C41 with $02:B143
    private After StepDebris(int slot, ObjectRecord r)
    {
        _e.MoveWithScenery(r);
        if ((r.X + 0x800 & 0xFFFF) >= 0xA000) return After.Free;
        if (--r.Vx == 0) return After.Free;
        _e.Sprites?.DrawFlatAll(0x8C41, r.X, r.Y >> 8);
        return After.Keep;
    }

    // a record by its address in pool A or B
    private ObjectRecord RecordAt(int address) =>
        address >= _e.PoolB.FirstAddress ? _e.PoolB.Slots[(address - _e.PoolB.FirstAddress) / 24] : _e.PoolA.Slots[(address - _e.PoolA.FirstAddress) / 24];

    // $03:DFD9: |knee| (halved unless full) + 8, negated on odd slots, is the angle; vx = sine x 8, vy = cosine x 16 ($03:E116)
    private After Angle(ObjectRecord r, int full)
    {
        int knee = Knee(r);
        int v = (knee & 0x80) != 0 ? -knee & 0xFF : knee;
        if (full == 0) v >>= 1;
        v = v + 8 & 0xFF;
        if ((r.A & 1) != 0) v = -v & 0xFF;
        r.D = (ushort)(r.D & 0xFF00 | v);
        r.E = (ushort)(0x8F6F + (v >> 2 & 0x3C));
        r.Vx = (ushort)(_e.Tables.SineE129[v] << 3);
        r.Vy = (ushort)(_e.Tables.SineE129[v - 0x40 & 0xFF] << 4);
        return PlaceLeg(r);
    }

    // $03:E01F: under the body by slot & 3 ($01:F05E; Y through the perspective table once the body walks, else the body's Y
    // high byte with its vx's low byte), then three pieces down the angle; the record ends at the perspective row below the second
    private After PlaceLeg(ObjectRecord r)
    {
        var body = RecordAt(r.C);   // the body, or the pool-A record it falls with
        int n = 2 * (r.A & 3);
        int lower = PartsWord(9 + n);
        r.X = (ushort)((PartsWord(n) & 0xFF00) + body.X);
        int yHigh = body.Y >> 8;
        var b = Slot(0);   // $15C7, $15C1: the body itself, not +12
        int y = State(b) < 3 ? b.Y >> 8 | (b.Vx & 0xFF) << 8 : _e.Tables.Perspective[yHigh] | _e.Tables.Perspective[yHigh + 1] << 8;
        y = y + PartsWord(2 + n) & 0xFFFF;
        r.Y = (ushort)(y >> 8 | (y & 0xFF) << 8);
        r.X = (ushort)(r.X + r.Vx);
        r.Y = (ushort)(r.Y + r.Vy);
        ushort x1 = r.X, y1 = r.Y;
        r.X = (ushort)(r.X + r.Vx);
        r.Y = (ushort)(r.Y + r.Vy);
        ushort y2 = r.Y;
        r.Y = (ushort)(r.Y + 0x800);
        _e.Sprites?.DrawFlatAll(lower, r.X, r.Y >> 8);
        r.Y = (ushort)(NearestRow((r.Y >> 8) + 0x20 & 0xFF) << 8);
        _e.Sprites?.DrawFlatAll(lower + 4, r.X, y2 >> 8);   // through a record at direct page $8C
        _e.Sprites?.DrawFlatAll(r.E, x1, y1 >> 8);
        return After.Keep;
    }

    // $03:E0CC: the knee towards straight by 3 a step (its quarter, rounded down, decides the side); straight: on to $1E
    private After Bend(ObjectRecord r)
    {
        int quarter = (sbyte)(-Knee(r) & 0xFF) >> 2;
        if (quarter == 0)
        {
            r.B &= 0x00FF;
            NextState(r);
            return Walk(r, 0);
        }
        r.B = (ushort)(r.B & 0x00FF | (Knee(r) + (quarter > 0 ? 3 : -3) & 0xFF) << 8);
        return Walk(r, 0);
    }

    // $03:E0F6: the knee on by 5 a step, the angle not halved; past $FF it walks again ($1C)
    private After Straighten(ObjectRecord r)
    {
        int knee = Knee(r) + 5;
        if (knee <= 0xFF)
        {
            r.B = (ushort)(r.B & 0x00FF | knee << 8);
            return Walk(r, 1);
        }
        r.B &= 0x00FF;
        SetState(r, LegWalking);
        return Walk(r, 0);
    }

    private int PartsWord(int at) => _parts[at] | _parts[at + 1] << 8;

    // ---- the contact boxes (slots 6-8) ----

    // $03:E1F4: hitbox $0C04 (the same word in +04/+05), the offset from $01:F073 by slot - 2 (vy; swapped, vx), then on the arm
    private After StartBox(ObjectRecord r)
    {
        r.Mode = 0x0C04;
        r.Size = 0x04;
        r.Hit = 0x0C;
        int offset = PartsWord(0x15 + 2 * ((r.A & 0xFF) - 2 & 3));
        r.Vy = (ushort)offset;
        r.Vx = (ushort)(offset << 8 & 0xFF00);
        NextState(r);
        return FollowWith(r, Slot(Arm));
    }

    // $03:E211 (on the arm, $21) and $03:E1EF (on the body, $22): the part's position + the offset
    private static After FollowWith(ObjectRecord r, ObjectRecord part)
    {
        r.X = (ushort)(part.X + r.Vx);
        r.Y = (ushort)(part.Y + r.Vy);
        return After.Keep;
    }

    // $03:DF6B: X += vx, Y += vy (no carry between them)
    private static void Move(ObjectRecord r)
    {
        r.X = (ushort)(r.X + r.Vx);
        r.Y = (ushort)(r.Y + r.Vy);
    }

    // $03:EB3F: a BG1 tilemap piece from bank $1B
    private void Piece(int source, int destination) => _e.DrawPicture(source, destination);
}
