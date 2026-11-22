namespace Axelay.Core.Objects;

/// <summary>
/// How far the scenery moved ($02:ACFF, first of the object routines each step; docs/ship-findings.md section 6b), for objects
/// that move with the ground. Enemies (updated every step) add this step's shifts (<see cref="ShiftX"/> = $7A,
/// <see cref="ShiftY"/> = $7C, halved on top-view stages after the sum below; <see cref="ShiftYSign"/> = $7E); player objects
/// (updated every other step) add the sum of the last two (<see cref="X"/> = $84, <see cref="Y"/> = $86). Also BG2's shift
/// (<see cref="Bg2Shift"/> = $80) and the halved scroll bytes the ground check uses (<see cref="GroundX"/> = $B8,
/// <see cref="GroundY"/> = $B9). The stage section mode ($0600, set by bosses) picks other paths that leave some values as
/// they were.
/// </summary>
public sealed class SceneryOffsets
{
    // $74/$76/$78: the scroll values of the previous step (sideways pixels, BG1 position, BG2 position)
    private ushort _lastPixels, _lastPosition, _lastBg2Position;

    public ushort X { get; private set; }         // $84
    public ushort Y { get; private set; }         // $86
    public ushort ShiftX { get; private set; }    // $7A
    public ushort ShiftY { get; private set; }    // $7C
    public ushort ShiftYSign { get; private set; } // $7E: 0 or $FFFF
    public ushort Bg2Shift { get; private set; }  // $80
    public byte GroundX { get; private set; }     // $B8
    public byte GroundY { get; private set; }     // $B9
    public ushort Alternate { get; set; } // $BA: bit 3 flips every step ($02:AD36; it runs on from before a stage: only the phase of the every-other-step checks depends on it)

    /// <summary>The stage section modes ($0600) on which the vertical offset is not used ($02:ADCC).</summary>
    public static bool NoVerticalOffset(int mode) => mode is 0x2B or 0x92;

    private static ushort Shift(ushort last, ushort now) => (ushort)(((last - now) & 0xFF) << 8);
    private static ushort Half(ushort v) => (ushort)((short)v >> 1);

    /// <summary>One step with the horizontal scroll pixels ($1E20), BG1's position ($1E22) and BG2's ($1E26), all after this
    /// step's scrolling.</summary>
    public void Step(ushort pixels, ushort position, ushort bg2Position, int sectionMode, bool topView)
    {
        GroundX = (byte)(pixels >> 1);
        GroundY = (byte)(position >> 1);
        Alternate ^= 8;

        if (sectionMode is 0x3A or 0x41)   // $02:ADEF: nothing moves with the scenery
        {
            ShiftX = X = ShiftY = Y = 0;
            return;
        }
        if (sectionMode == 0xBA)           // $02:ADF3: no vertical shift, the rest as it was
        {
            ShiftY = Y = 0;
            return;
        }

        X = ShiftX;
        ShiftX = Half(Shift(_lastPixels, pixels));
        X = (ushort)(X + ShiftX);
        _lastPixels = pixels;

        if (NoVerticalOffset(sectionMode)) // $02:ADCC
        {
            ShiftY = Y = 0;
            return;
        }
        Bg2Shift = Half(Shift(_lastBg2Position, bg2Position));
        _lastBg2Position = bg2Position;
        Y = ShiftY;
        ShiftY = Shift(_lastPosition, position);
        Y = (ushort)(Y + ShiftY);
        _lastPosition = position;
        if (topView) ShiftY = Half(ShiftY);
        ShiftYSign = (ushort)((short)ShiftY < 0 ? 0xFFFF : 0);
    }

    /// <summary>$76: BG1's position as the last step left it (the mid-boss saves it and puts it back when it is gone).</summary>
    public ushort LastPosition { get => _lastPosition; set => _lastPosition = value; }

    /// <summary>$74 written by enemy code (stage 6's final boss, every step once BG1 stands): the pixels the next step's shift is taken from.</summary>
    public void HoldPixels(ushort pixels) => _lastPixels = pixels;

    /// <summary>$7A = 0 (stage 6's final boss as it takes the section: with $0600 = $BA the sideways shift then stays 0).</summary>
    public void ClearShiftX() => ShiftX = 0;

    /// <summary>$7A written by enemy code (stage 6's final boss, state 7: $FE00; with $0600 = $BA it then stays).</summary>
    public void SetShiftX(ushort shift) => ShiftX = shift;

    /// <summary>Replay set-up: the remembered values as the original holds them ($74, $76, $7A, $7C).</summary>
    public void Load(ushort lastPixels, ushort lastPosition, ushort shiftX, ushort shiftY)
    {
        _lastPixels = lastPixels;
        _lastPosition = lastPosition;
        ShiftX = shiftX;
        ShiftY = shiftY;
    }
}
