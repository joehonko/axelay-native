namespace Axelay.Core.Stage;

/// <summary>
/// Stage 4's per-stage routine beside the scroll (docs/stage4-findings.md section 9; entry 3 of $00:C94E, $00:CC29): the vertical
/// camera that follows the ship, the water line with BG2's ripple below it, the water surface's animation frame and the colour
/// cycle. Values are kept as the original keeps them in work RAM; what the renderer makes of them is <see cref="WaterPicture"/>.
/// The splash and the deep-water effect the routine also creates are made by <see cref="StageRun"/>: <see cref="SplashWanted"/>, <see cref="DeepWater"/>.
/// </summary>
public sealed class Stage4Water
{
    /// <summary>The camera keeps the ship at this screen height while it can move ($00:CCD8).</summary>
    public const int ShipCentre = 0x70;

    /// <summary>The camera's limit ($00:CCF1): its position runs from 0 to this.</summary>
    public const int CameraMax = 0x120;

    /// <summary>The water's height in BG1's picture: the screen line of the surface is this minus the camera ($00:CC63).</summary>
    public const int WaterLevel = 0x140;

    /// <summary>Lines of one ripple period (blocks of 32 repeated lines of the table $7E:F600).</summary>
    public const int RippleLines = 32;

    /// <summary>Screen lines; a water line at or past this has no ripple ($00:AE7F).</summary>
    public const int ScreenLines = 224;

    /// <summary>The window of ship height + camera in which a splash is made ($00:CC79).</summary>
    public const int SplashFrom = 0x138, SplashTo = 0x148;

    /// <summary>The camera position from which the deep-water effect can appear ($00:CCB4).</summary>
    public const int DeepWaterFrom = 0xF0;

    private readonly IReadOnlyList<int> _sine;
    private readonly IReadOnlyList<int> _colours;
    private readonly ushort[] _ripple = new ushort[RippleLines];
    private uint _camera;   // $58-$5B: the camera in 1/256 pixel; the word at $59 is the position

    // $7E:F7FE at the start of stage 4 in the capture: a value left in work RAM by earlier code (only the ripple's phase depends on it)
    private const ushort RippleStartPhase = 0x1FE0;

    /// <param name="cameraStart">$59 from the stage setup ($00:E812).</param>
    /// <param name="sine">The table the ripple reads ($01:E129, 256 words).</param>
    /// <param name="colours">The colour cycle's two runs of <see cref="ColourRun"/> + 1 words ($04:C875 and $04:C8B5).</param>
    public Stage4Water(int cameraStart, IReadOnlyList<int> sine, IReadOnlyList<int> colours)
    {
        _camera = (uint)cameraStart << 8;
        _sine = sine;
        _colours = colours;
    }

    /// <summary>$59: the camera's position.</summary>
    public ushort Camera => (ushort)(_camera >> 8);

    /// <summary>The camera's 32 bits as the original's bytes $58-$5B hold them.</summary>
    public uint CameraBytes => _camera;

    /// <summary>$1E22: BG1's vertical position (the NMI writes it minus 1; the IRQ at line 24 writes it to BG3). Starts at 0 and is
    /// first written by the routine at position 384.</summary>
    public ushort Bg1V { get; private set; }

    /// <summary>$1E26: BG2's vertical position, half of BG1's.</summary>
    public ushort Bg2V { get; private set; }

    /// <summary>The boss writes $1E26 itself (from the request $0C on; step 12r).</summary>
    public void SetBg2V(ushort value) => Bg2V = value;

    /// <summary>$C2: the routine's counter (the surface animation).</summary>
    public ushort Counter { get; private set; }

    /// <summary>The water surface's animation frame (0-3), $00:CC35: a new one every 4 steps.</summary>
    public int SurfaceFrame => (Counter & 0x0C) >> 2;

    /// <summary>$C0 while the colour cycle runs.</summary>
    public ushort ColourClock { get; private set; }

    /// <summary>The screen line the ripple starts on ($140 - camera), as the last table was built.</summary>
    public int WaterLine { get; private set; }

    /// <summary>$7E:F7FE: the ripple's phase.</summary>
    public ushort RipplePhase { get; private set; } = RippleStartPhase;

    /// <summary>$7E:F702 on: BG2's horizontal scroll on the ripple's lines.</summary>
    public IReadOnlyList<ushort> Ripple => _ripple;

    /// <summary>$7E:F700: BG2's horizontal scroll above the water line.</summary>
    public ushort FlatScroll { get; private set; }

    /// <summary>The script's sub-command $0B ran ($3E = $8005): HDMA channel 7 writes the table to BG2's horizontal scroll.</summary>
    public bool RippleOn { get; private set; }

    /// <summary>The ship is at the water line: a pool-A object $08 (the splash, $00:CC83) is due this step.</summary>
    public bool SplashWanted { get; private set; }

    /// <summary>The surface's screen line for a splash this step ($140 - $1E22 as the routine found it; can be past 255).</summary>
    public int SplashLine { get; private set; }

    /// <summary>The camera is deep enough for the effect at the ship's position ($00:CCB4: one random number, 15 in 256 make an effect
    /// in the list $0D00).</summary>
    public bool DeepWater { get; private set; }

    /// <summary>Colours per run of the cycle: entries 81-86 and 113-118.</summary>
    public const int ColourRun = 6;

    /// <summary>First palette entries of the two runs of the colour cycle.</summary>
    public const int FirstColourA = 81, FirstColourB = 113;

    /// <summary>
    /// The per-stage routine $00:CC29 (while $0358 != 0, after the scroll). <paramref name="shipY"/> is $1008 (pixels in the high
    /// byte); while the camera can move, it takes the ship's offset from the centre and the ship is moved back by the same amount.
    /// The ripple is rebuilt from the previous step's camera and this step's BG2 position.
    /// </summary>
    public void StageRoutine(int gate, ref ushort shipY, int bg2Position, PaletteBuffer? palette = null)
    {
        Counter++;
        BuildRipple(bg2Position);

        int y = shipY >> 8;
        SplashWanted = y + Bg1V is >= SplashFrom and < SplashTo;
        SplashLine = WaterLevel - Bg1V & 0x1FF;
        DeepWater = Bg1V >= DeepWaterFrom;

        // $90 = (height - centre) x 16: 1/256 px per step, a sixteenth of the distance
        int pull = (ushort)((y - ShipCentre) * 16);
        if ((pull & 0x8000) == 0)
        {
            _camera += (uint)pull;
            if (Camera >= CameraMax) SetCamera(CameraMax);
            else shipY = (ushort)(shipY - pull);
        }
        else
        {
            _camera -= (ushort)-pull;
            if ((Camera & 0x8000) != 0) SetCamera(0);
            else shipY = (ushort)(shipY - pull);
        }
        Bg1V = Camera;
        Bg2V = (ushort)(Camera >> 1);

        if (gate == 1) ColourCycle(palette);
    }

    private void SetCamera(int position) => _camera = (_camera & 0xFF0000FF) | (uint)position << 8;

    /// <summary>Script sub-command $0B ($02:C087, position 384): the first ripple table and the picture request $8005 (HDMA channel 7
    /// to BG2's horizontal scroll, from the NMI after this step).</summary>
    public void TurnRippleOn(int bg2Position)
    {
        BuildRipple(bg2Position);
        RippleOn = true;
    }

    // $00:AE7C (the table's shape: the lines down to the water line) and $00:AEEA (the values)
    private void BuildRipple(int bg2Position)
    {
        WaterLine = WaterLevel - (Bg1V & 0x1FF);
        RipplePhase = (ushort)(RipplePhase + 2);
        int angle = ((Bg2V - Bg1V) & 0x1F) * 8 + RipplePhase;
        for (int i = 0; i < RippleLines; i++, angle += 8)
        {
            // the sine's high byte after doubling, sign extended: a sideways offset of at most a few pixels
            int offset = (sbyte)(_sine[angle & 0xFF] * 2 >> 8);
            _ripple[i] = (ushort)(offset + bg2Position);
        }
        FlatScroll = (ushort)bg2Position;
    }

    /// <summary>$00:CD4A (while $0358 = 1): $C0 rises by 1 and its low bit picks one of two offsets in each run of the table:
    /// the six colours shift by one entry every step.</summary>
    private void ColourCycle(PaletteBuffer? palette)
    {
        ColourClock++;
        int shift = ColourClock & 1;
        for (int i = 0; i < ColourRun; i++)
        {
            palette?.Load(FirstColourA + i, [(ushort)_colours[shift + i]]);
            palette?.Load(FirstColourB + i, [(ushort)_colours[ColourRun + 1 + shift + i]]);
        }
    }

    /// <summary>The frame view of a picture: BG1 at vertical scroll camera - 1 (the NMI's $1E22 - 1), BG2 at its own, the water.</summary>
    public SideViewFrame Frame(StageScroll scroll) =>
        new(scroll.Bg1.Position, (Bg1V - 1) & 0x3FF, scroll.Bg2.Position, Bg2V, null, false, null, null) { Water = Picture() };

    /// <summary>What the renderer needs: the camera and the water for one picture.</summary>
    public WaterPicture Picture() => new(Bg1V, Bg2V, SurfaceFrame, WaterLine, RippleOn && WaterLine < ScreenLines ? [.. _ripple] : null);
}

/// <summary>
/// Stage 4's water and camera for the renderer: BG1 at vertical scroll <see cref="Bg1V"/> - 1, BG2 at <see cref="Bg2V"/>, BG3 at
/// <see cref="Bg1V"/> below the HUD lines; BG3's surface rows show <see cref="SurfaceFrame"/>; below <see cref="WaterLine"/> BG2's
/// horizontal scroll is <see cref="Ripple"/> repeated every 32 lines (null: no ripple).
/// </summary>
public sealed record WaterPicture(int Bg1V, int Bg2V, int SurfaceFrame, int WaterLine, IReadOnlyList<ushort>? Ripple)
{
    /// <summary>The first screen line with BG3's camera scroll and the water's colour maths (the IRQ at line 24); above it the HUD.</summary>
    public const int FirstLine = 24;

    /// <summary>The line of the boss's second interrupt ($00:910B sets it from the one at line 24).</summary>
    public const int BossCutLine = 128;

    /// <summary>BG1's tilemap as video memory holds it (<see cref="Bg1VideoMemory"/>; null: the static map).</summary>
    public ushort[]? Bg1Tilemap { get; init; }

    /// <summary>The lines BG1 is on the sub screen: from here ... </summary>
    public int Bg1FirstLine { get; init; }

    /// <summary>... to before this line (the boss's interrupts).</summary>
    public int Bg1EndLine { get; init; } = Stage4Water.ScreenLines;

    /// <summary>The boss's death wave: BG1's horizontal scroll on even and odd lines (HDMA channel 6, $7E:F400: 112 entries of 2 lines; null: none).</summary>
    public (ushort Even, ushort Odd)? Bg1Wave { get; init; }
}
