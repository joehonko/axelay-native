using Axelay.Core.Objects;
using Axelay.Core.Stage;

namespace Axelay.Core.Player;

/// <summary>The ship record's state byte (+02).</summary>
public enum ShipState : byte
{
    Flying = 0,
    Entering = 1,
    Destroyed = 2,
}

/// <summary>
/// The top-view ship (stage 1 type; record $7E:1000 and the globals around it), ported from $00:BB1A and $00:C243
/// (docs/ship-findings.md section 4). Positions are in the original's units (1/256 pixel steps, see <see cref="ShipMovement"/>).
/// Not here: what sets <see cref="Hit"/> and the knock-back velocity (enemy collision, M4), the spark and debris objects the
/// recoil and the explosion spawn with the random generator (object system, M4), the attract demo. The stage-end path ($0328,
/// M4 step 9e) is here.
/// </summary>
public sealed partial class Ship
{
    public const byte ShipType = 3;

    /// <summary>The ship's sprite definition ($01:8785), and the explosion definitions by round ($01:8462, rounds 1-12).</summary>
    public const int ShipDefinition = 0x8785;

    // $01:84C8: per direction nibble (Up Down Left Right): tilt target (high nibble) and frame column (low 2 bits: 1 up, 2 down)
    private static readonly byte[] TiltTargets = [0x80, 0xA0, 0x60, 0x80, 0x82, 0x92, 0x72, 0x80, 0x81, 0x91, 0x71, 0x80, 0x80, 0x80, 0x80, 0x80];
    // $01:84D8: frame base by tilt row (4, 8, 12, 16, 20) + column
    private static readonly byte[] FrameBases =
        [0x02, 0x02, 0x02, 0x00, 0x02, 0x02, 0x02, 0x00, 0x04, 0x04, 0x04, 0x00, 0x06, 0x0C, 0x0E, 0x00,
         0x08, 0x08, 0x08, 0x00, 0x0A, 0x0A, 0x0A, 0x00, 0x0A, 0x0A, 0x0A, 0x00];
    // $01:8514 (low nibbles): recoil frames by (timer >> 2) & 3
    private static readonly byte[] RecoilFrames = [0x06, 0x0A, 0x06, 0x02];
    // $01:8462: explosion frame and definition by round - 1
    private static readonly (ushort Frame, int Definition)[] Explosion =
        [(0x15, 0x896D), (0x15, 0x8969), (0x15, 0x8965), (0x15, 0x8961), (0x14, 0x895D), (0x14, 0x8959),
         (0x13, 0x8955), (0x13, 0x8951), (0x12, 0x894D), (0x12, 0x8949), (0x11, 0x8785), (0x10, 0x8785)];

    // record $1000
    public byte Type { get; private set; }
    public ShipState State { get; private set; }
    /// <summary>+05: 1 = hit (costs the current weapon, or the ship if it is already lost), 2 = destroying hit. Set by collisions.</summary>
    public byte Hit { get; set; }
    public ushort X { get; private set; }
    public ushort Y { get; private set; }

    /// <summary>Stage 4's routine ($00:CC29) moves the ship by what the camera moved (<see cref="Stage.Stage4Water"/>).</summary>
    public void MoveWithCamera(ushort y) => Y = y;

    /// <summary>Replays: enemy code not ported yet moves the ship (stage 6's machine group); the position comes from the capture.</summary>
    public void PlaceFromCapture(ushort x, ushort y) { X = x; Y = y; }

    /// <summary>Enemy code moves the ship (stage 6's $2D pulls it, $05:B536-B558).</summary>
    public void PlaceAt(ushort x, ushort y) { X = x; Y = y; }

    /// <summary>+0A/+0C: knock-back velocity during the recoil (set by the collision with the hit), entry speed.</summary>
    public ushort Vx { get; set; }
    public ushort Vy { get; set; }
    /// <summary>+0E: selected weapon slot.</summary>
    public ushort Slot { get; set; }
    /// <summary>+10/+11: explosion steps left in the round (6 each) and rounds left (12).</summary>
    public byte ExplosionStep { get; private set; }
    public byte ExplosionRound { get; private set; }
    /// <summary>+16: 2-bit animation counter (engine flicker).</summary>
    public ushort Anim { get; private set; }

    // globals
    public ushort RecoilTimer { get; private set; }     // $0322
    public ushort BlinkTimer { get; private set; }      // $0324 (odd: not drawn)
    public ushort Tilt { get; private set; }            // $032A
    public ushort Frame { get; private set; }           // $60: frame to show (selects the streamed tiles)
    public ushort Glow { get; private set; }            // $1014: engine glow colour phase

    /// <summary>The engine glow colour as the last step wrote it ($00:BB01, sprite colour 142 = palette 0 colour 14, every step;
    /// a respawn later in the step resets <see cref="Glow"/>, not the colour): 15-bit BGR with
    /// red 2, green = glow / 2, blue = glow / 4.</summary>
    public ushort GlowColour { get; private set; }

    /// <summary>Whether a step has written the glow colour yet ($00:BB19 writes entry 142 of the palette buffer; until the
    /// ship's first step, frame 89 on stage 1, the entry keeps the stage palette's colour).</summary>
    public bool GlowWritten { get; private set; }

    public static ushort ColourOfGlow(int glow) => (ushort)((((glow & 0x7FFC) << 8) & 0x7C00) + ((glow & 0x7FFC) << 4) + 2);

    /// <summary>The sprite colour the glow is written to (CGRAM index).</summary>
    public const int GlowColourIndex = 142;
    public ushort LostSlot { get; internal set; }       // $0364: slot lost last, until the weapon change ($FFFF none)
    public ushort Lives { get; set; }                   // $5E

    /// <summary>$5E when $00:BAAE last drew the lives (the stage start, each respawn after the life is taken, an extra life).</summary>
    public ushort HudLives { get; private set; }

    /// <summary>The most ship icons the HUD shows ($00:BAC4).</summary>
    public const int MaxHudLives = 9;

    private readonly bool[] _hudLivesRow = new bool[MaxHudLives + 1];

    /// <summary>The HUD's lives row from its first column: a ship icon or not. Each drawing writes lives - 1 icons and one
    /// blank, so icons further right stay from an earlier drawing.</summary>
    public IReadOnlyList<bool> HudLivesRow => _hudLivesRow;

    /// <summary>$00:BAAE: draws the lives into the HUD.</summary>
    public void DrawLives()
    {
        HudLives = Lives;
        int icons = Math.Clamp(Lives - 1, 0, MaxHudLives);
        for (int k = 0; k < icons; k++) _hudLivesRow[k] = true;
        _hudLivesRow[icons] = false;
    }

    /// <summary>The weapon icons' highlight as the HUD last drew it.</summary>
    public HudIcons HudIcons { get; } = new();
    public ushort AutoMoveTimer { get; set; }           // $0368 (never set in stage 1 so far)
    public bool SlowMove { get; set; }                  // $0362: held by the final boss's arm (FinalBoss.Chains)
    public int SpeedSetting { get; set; }               // $1E3A: 0 half, 1 quarter, else an eighth while SlowMove
    public bool GameOver { get; private set; }          // $0326 bit 0

    /// <summary>The demo runs this ship ($1E36): losing a life ends the demo ($00:BD2D, $C10B) instead of a new ship.</summary>
    public bool Demo { get; set; }

    /// <summary>$0326 bit 2: the demo's ship lost a life (mode $0E follows).</summary>
    public bool DemoOver { get; private set; }
    public bool StageCleared { get; private set; }      // $0326 = 2: the stage-end countdown ran out
    public ushort StageEnd { get; private set; }        // $0328: the stage-end countdown (0 = playing)
    public bool Leaving { get; private set; }           // $4E bit 15 as $00:B9C1 sets it: Start cannot pause any more

    /// <summary>(M7) The sound commands the ship pushed this step ($00:9C0E), in order; the run hands them to its queue and clears them.</summary>
    public List<int> Sounds { get; } = [];

    /// <summary>$1E62, the stage index (the side view's stage end differs on the last stage, index 5).</summary>
    public int StageIndex { get; set; }

    /// <summary>$00:B9C1 (stage 1; another stage counts $100 with its own sound): the stage is won. The ship cannot be hit any
    /// more, stops, keeps its weapons, and <see cref="StageEnd"/> counts $200 steps to the stage clear.</summary>
    public void StartStageEnd()
    {
        BlinkTimer = 0xFFFF;
        StageEnd = 0x200;
        Vx = Vy = 0;   // $100A, $100C
        LostSlot = 0xFFFF;   // $0364
        Leaving = true;
    }

    /// <summary>$00:B9C1 on the last stage ($1E62 = 5): $0328 = $100 (the stage end counts from there: no roll-out), $0364 = $FFFF, $4E
    /// bit 15; the ship keeps its blink and velocity (the caller adds sound $74).</summary>
    public void StartLastStageEnd()
    {
        StageEnd = 0x100;
        LostSlot = 0xFFFF;
        Leaving = true;
    }

    /// <summary>$0324 = $FFFF: the ship blinks and cannot be hit for a long while (written by $00:B9C1 above, and by a dying boss:
    /// $03:F03A on stage 2, before the stage end starts).</summary>
    public void HoldBlink() => BlinkTimer = 0xFFFF;

    /// <summary>New mode's boss rush (not the original's): the ship blinks for <paramref name="steps"/> steps after a skip, as after a spawn.</summary>
    internal void Blink(ushort steps) => BlinkTimer = steps;

    /// <summary>$60 written by the weapons' $0368 state: a random frame.</summary>
    public void ShowFrame(ushort frame) => Frame = frame;

    /// <summary>$00:A35D-$A36A: leaving play for mode 7, $0B or $0E clears the frame to show ($60).</summary>
    public void LeavePlay() => Frame = 0;

    // $01:851C: the roll's frames (low nibbles of the words) by step, $0328 = $13F down to $100
    private static readonly byte[] RollFrames = [0x06, 0x04, 0x02, 0x04, 0x06, 0x08, 0x0A, 0x08];

    // $00:BB36 -> $00:BBFA (top view): the countdown; the screen fades with it (StageRun). Above $140 the ship flies as usual
    // (no hits), $13F-$100 it rolls in place, then it climbs off the top (and once at $1E0, where the code takes the climb's
    // path for a step: sound $61 at $1E0 ($00:BC3C), $75 at $78 ($00:BC33))
    private void StepStageEnd(Pad word)
    {
        if (StageEnd == 1)
        {
            StageCleared = true;   // $00:BB47 ($0328 stays 1: the decrement is not stored)
            return;
        }
        StageEnd--;
        if (StageEnd == 0x1E0) Sounds.Add(0x61);
        else if (StageEnd == 0x78) Sounds.Add(0x75);
        if (StageEnd != 0x1E0 && StageEnd != 0x78 && StageEnd >= 0x100)
        {
            if (StageEnd >= 0x140)
            {
                Fly(word);
                return;
            }
            if ((BlinkTimer & 1) != 0) return;
            Frame = RollFrames[(StageEnd - 0x100) >> 3];
            Vx = Vy = 0;
            DrawShip();
            return;
        }
        Vy = (ushort)(Vy - 4);
        ushort y = (ushort)(Y + Vy);
        if (y >= 0xE000) return;
        Y = y;
        if ((BlinkTimer & 1) != 0) return;
        TiltAndDraw(8);
    }


    /// <summary>The bullet pool (pool A) the explosion throws its debris into ($02:AE71). Without room the original throws
    /// neither the debris nor its spark.</summary>
    public ObjectPool? DebrisPool { get; set; }

    /// <summary>Drawn this step, and with which definition (<see cref="ShipDefinition"/> or an explosion definition).</summary>
    public bool Visible { get; private set; }
    public int Definition { get; private set; }

    private PlayerObjects _objects = null!;
    private Rng _rng = null!;

    public Ship(ushort lives = 3) => Lives = lives;

    /// <summary>Spawns so far ($00:BA07 also starts the rank's grace period, $0376 = $100: <see cref="Stage.Rank"/>).</summary>
    public int Spawns { get; private set; }

    /// <summary>$00:BA07: a new ship at the bottom of the screen, entering; lost weapons come back.</summary>
    public void Spawn(WeaponSlots weapons)
    {
        DrawLives();                                      // $00:BA60 -> $BA78 -> $BAAE
        Spawns++;
        Type = ShipType;
        State = ShipState.Entering;
        Hit = 0;
        Tilt = 0x80;
        Glow = 1;
        LostSlot = 0xFFFF;
        if (SideView)
        {
            // $00:BA34: from the left edge, slowing down ($00:BCCA)
            X = 0;
            Vx = 0x0280;
            Y = 0x7000;
            Vy = 0;
        }
        else
        {
            X = 0x3F00;
            Vx = 0;
            Y = 0x00DD;
            Vy = 0xFB00;
        }
        Slot = 0;
        BlinkTimer = 0x80;
        Frame = 1;
        weapons.RestoreAll();
        HudIcons.Redraw(Slot);                            // $00:BA78
        Visible = false;
    }

    /// <summary>Replay set-up: the record fields a spawn does not reset, as the stage before left them (+16, +10/+11, $0322).</summary>
    public void LoadLeftovers(ushort anim, byte explosionStep, byte explosionRound, ushort recoilTimer)
    {
        Anim = anim;
        ExplosionStep = explosionStep;
        ExplosionRound = explosionRound;
        RecoilTimer = recoilTimer;
    }

    /// <summary>One play step ($00:BB1A, then $00:C243). <paramref name="word"/> is the step's input word.</summary>
    public void Step(Pad word, WeaponSlots weapons, PlayerObjects objects, Rng rng)
    {
        _objects = objects;
        _rng = rng;
        if (AutoMoveTimer != 0) AutoMoveTimer--;
        StepGlow();
        if (RecoilTimer != 0) RecoilTimer--;
        if (BlinkTimer != 0) BlinkTimer--;
        Visible = false;
        if (StageEnd != 0)
        {
            if (SideView) StepStageEndSide(word);
            else StepStageEnd(word);
            return;
        }
        if (Type != ShipType) return;
        switch (State)
        {
            case ShipState.Entering when SideView: StepEnteringSide(); break;
            case ShipState.Entering: StepEntering(); break;
            case ShipState.Destroyed: StepDestroyed(weapons); break;
            default:
                if (RecoilTimer != 0) StepRecoil();
                else StepFlying(word, weapons);
                break;
        }
    }

    /// <summary>The centring pull ($00:C989) moves the ship; <see cref="Stage.HorizontalScroll"/> applies it.</summary>
    internal void PullX(ushort pull) => X = (ushort)(X - pull);

    // $00:BAE5: counts 1 -> 0, then $8000 -> $8030, then $30 -> 0, ...
    private void StepGlow()
    {
        GlowWritten = true;
        if ((Glow & 0x8000) != 0)
        {
            Glow++;
            if (Glow == 0x8030) Glow &= 0x7FFF;
        }
        else
        {
            Glow--;
            if (Glow == 0) Glow |= 0x8000;
        }
        GlowColour = ColourOfGlow(Glow);
    }

    // $00:C0A8
    private void StepEntering()
    {
        Y = (ushort)(Y + Vy);
        Vy = (ushort)(Vy + 0x20);
        if (Vy == 0xFF00) State = ShipState.Flying;
        if ((BlinkTimer & 1) != 0) return;
        TiltAndDraw(8);   // drawn as if Up were held
    }

    // $00:C26C
    private void StepFlying(Pad word, WeaponSlots weapons)
    {
        if (Hit != 0)
        {
            if (Hit == 2 || weapons.IsLost(Slot))
            {
                State = ShipState.Destroyed;   // the hit byte stays set; the move and drawing below still run this step
                ExplosionStep = 6;
                ExplosionRound = 12;
                Sounds.Add(0x49);                         // $00:BF40 (side view $00:C299)
            }
            else
            {
                Sounds.Add(0x4A);                         // $00:BF49 (side view $00:C2A2): the weapon is lost
                Hit = 0;
                RecoilTimer = 0x20;
                BlinkTimer = 0x80;
                LostSlot = Slot;
                weapons.Lose(Slot);
                HudIcons.Lost(Slot);                      // $00:BF7E
            }
        }
        if (SideView) FlySide(word);                      // $00:BF13: the side view takes hits the same way
        else Fly(word);
    }

    // $00:C2DC: the move by the pad (slowed while the final boss's arm holds the ship), the tilt and the drawing
    private void Fly(Pad word)
    {
        int directions = (ushort)word >> 8 & 0x0F;
        if (AutoMoveTimer == 0)
        {
            var (dx, dy) = ShipMovement.Speed((Directions)directions);
            if (SlowMove)
            {
                int shift = SpeedSetting switch { 0 => 1, 1 => 2, _ => 3 };
                dx = (short)(dx >> shift);
                dy = (short)(dy >> shift);
            }
            (X, Y) = ShipMovement.BoundedMove(X, Y, dx, dy);
        }
        if ((BlinkTimer & 1) != 0) return;
        TiltAndDraw(directions);
    }

    // $00:C04A: knock-back, halving every 8 steps; the adds use the carry the 65816 code leaves (see ship-findings.md)
    private void StepRecoil()
    {
        Hit = 0;
        int carry = _objects.SpawnSpark(X, Y, out _) ? 0 : 1;   // $00:BE64 leaves the carry set when the pool is full
        if ((RecoilTimer & 7) == 0)
        {
            Vx = (ushort)((short)Vx >> 1);
            carry = Vy & 1;
            Vy = (ushort)((short)Vy >> 1);
        }
        // the side view ($00:BC6C) is the same with its own bounds
        var (minX, maxX, minY, maxY) = SideView
            ? (ShipMovement.SideMinX, ShipMovement.SideMaxX, ShipMovement.SideMinY, ShipMovement.SideMaxY)
            : (ShipMovement.MinX, ShipMovement.MaxX, ShipMovement.MinY, ShipMovement.MaxY);
        ushort x = (ushort)(X + Vx + carry);
        if (x >= minX && x < maxX) X = x;
        carry = x >= minX ? 1 : 0;
        ushort y = (ushort)(Y + Vy + carry);
        if (y >= minY && y < maxY) Y = y;
        Frame = RecoilFrames[(RecoilTimer >> 2) & 3];
        DrawShip();
    }

    // $00:C0DB
    private void StepDestroyed(WeaponSlots weapons)
    {
        if (--ExplosionStep == 0)
        {
            ExplosionStep = 6;
            if (--ExplosionRound == 0)
            {
                Lives--;
                if (Lives == 0)
                {
                    Type = 0;
                    GameOver = true;
                }
                else if (Demo) DemoOver = true;   // $00:C10B: in the demo $0326 = 4 (mode $0E) instead of a new ship
                else Spawn(weapons);
                return;
            }
        }
        // the side view ($00:BCFD) is the same with its own table ($01:8432: its ship definition) and its own throws
        var (frame, definition) = (SideView ? SideExplosion : Explosion)[ExplosionRound - 1];
        Frame = frame;
        Draw(definition);

        int timer = ExplosionRound << 8 | ExplosionStep;
        if (timer == 0x0C05)
        {
            if (SideView) ThrowSparksSide();
            else ThrowSparks();
        }
        else if (timer >= 0x0200) ThrowDebris();
    }

    // $00:C1AE, first step of the explosion: four sparks with fixed motions (each spawn may fail when the pool is full)
    private void ThrowSparks()
    {
        foreach (var (mode, animation, definition, vx, vy, centred) in new (ushort, ushort, ushort, ushort, ushort, bool)[]
                 {
                     (1, 3, 0x8971, 0xFFE0, 0xFF80, false), (1, 5, 0xDF39, 0, 0xFFE0, false),
                     (1, 4, 0x8975, 0x0020, 0, false), (0, 6, 0xDF49, 0, 0xFFE0, true),
                 })
        {
            if (!_objects.SpawnSpark(X, Y, out var s)) return;
            if (mode != 0) s.Mode = mode;   // the fourth keeps the spark's mode word
            if (centred) s.X = X;
            s.A = animation;
            s.C = definition;
            s.Vx = vx;
            s.Vy = vy;
        }
    }

    // $00:C142, later steps while at least two rounds are left: a debris piece (pool A type $3A) within +-4 sideways and
    // +-8 up and down of the ship, falling at $100; then a spark flying off at a random angle
    private void ThrowDebris()
    {
        if (DebrisPool is { } pool)
        {
            int slot = pool.Allocate();
            if (slot < 0) return;
            var d = pool.Slots[slot];
            d.Kind = 0x3A;
            d.Mode = 0;
            d.Size = 0;
            d.Hit = 0;
            // the side view ($00:BD69) throws it +-8 both ways, drifting left
            d.X = (ushort)((_rng.Next() & (SideView ? 0x0FFF : 0x07FF)) - (SideView ? 0x0800 : 0x0400) + X);
            d.Y = (ushort)((_rng.Next() & 0x0FFF) - 0x0800 + Y);
            d.Vx = SideView ? (ushort)0xFEC0 : (ushort)0;
            d.Vy = SideView ? (ushort)0 : (ushort)0x0100;
            d.A = 0;
            d.B = 0;
        }
        if (!_objects.SpawnSpark(X, Y, out var s)) return;
        s.A = 2;
        s.C = 0xDF4D;
        var (vx, vy) = _objects.Tables.VelocityE129(_rng.Next());
        s.Vx = (ushort)(vx << 1);
        s.Vy = SideView ? (ushort)(vy << 1) : vy;   // $02:BBDA (side view) doubles both
    }

    // $00:C386-$C3D9
    private void TiltAndDraw(int directions)
    {
        byte e = TiltTargets[directions];
        int target = e & 0xF0;
        if (target > Tilt) Tilt += 2;
        else if (target < Tilt) Tilt -= 2;
        int row = ((Tilt - 0x48) & 0xF0) >> 2;
        Anim = (ushort)((Anim + 1) & 3);
        Frame = (ushort)((FrameBases[row + (e & 3)] + (Anim >> 1)) & 0x0F);
        DrawShip();
    }

    /// <summary>The ship's own definition: top view $02:AFC8 with $01:8785; side view ($00:C036) $02:B143 with $01:8781 and the
    /// engine flame $01:DE9D with $02:B2B2.</summary>
    private void DrawShip()
    {
        Draw(SideView ? SideShipDefinition : ShipDefinition);
        Flame = SideView;
    }

    private void Draw(int definition)
    {
        Visible = true;
        Definition = definition;
        Flame = false;
    }
}
