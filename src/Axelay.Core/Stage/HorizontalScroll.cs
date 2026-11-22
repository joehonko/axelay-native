using Axelay.Core.Player;

namespace Axelay.Core.Stage;

/// <summary>
/// The sideways scroll that follows the ship (stage 1's per-stage routine $00:C95C -> centring $00:C989; docs/ship-findings.md
/// section 5). Each step the ship is pulled 1/32 of its offset back towards the centre and the scroll accumulator moves twice
/// that pull: the scenery takes over the ship's sideways offset.
/// </summary>
public sealed class HorizontalScroll
{
    /// <summary>Palette request of stage 1's first section, while BG1 scrolls at a quarter of the ship value.</summary>
    public const int QuarterSpeedPaletteRequest = 0x15;

    /// <summary>Stage 3's centring ($00:CAA2; 0 = stage 1's, unlimited): the accumulator's pixels stay within 0 to this value
    /// (255); at either end the clamp leaves the ship where it is.</summary>
    public int Range
    {
        get => _range;
        init
        {
            _range = value;
            if (value != 0) Accumulator = 0x8000;   // the stage 3 setup leaves $58-$5A at 128 pixels (capture; the routine is not read)
        }
    }

    private readonly int _range;

    /// <summary>Stage 3: added to $1E20 and $1E24 ($00:CB10, CB19; 256).</summary>
    public int Base { get; init; }

    /// <summary>$58-$5B: the scroll in 1/256 pixel (32 bits; the original adds with carry into the high word).</summary>
    public uint Accumulator { get; private set; }

    /// <summary>$1E20: whole pixels of the accumulator (plus <see cref="Base"/>), written by each centring step; the final boss
    /// writes it from its own position (<see cref="SetPixels"/>, $03:DBBE) while the centring is off.</summary>
    public ushort Pixels { get; private set; }

    /// <summary>$1E24: half of the accumulator's pixels (the BG2 clouds; the final boss leaves it), plus <see cref="Base"/>.</summary>
    public ushort Half => (ushort)(((ushort)(Accumulator >> 8) >> 1) + Base);

    /// <summary>Puts the accumulator back to a state read from the original ($58-$5B; replays).</summary>
    public void Load(uint accumulator) => Accumulator = accumulator;

    /// <summary>A boss sets BG1's horizontal scroll itself ($1E20).</summary>
    public void SetPixels(ushort pixels) => Pixels = pixels;

    /// <summary>$0602: a quarter, updated only while palette request $15 is active (BG1 below the split line then); the mid-boss
    /// writes it from its own position ($03:E5BC).</summary>
    public ushort Quarter { get; set; }

    /// <summary>One step of the centring, with the ship's X and the current palette request.</summary>
    public void Centre(Ship ship, int paletteRequest)
    {
        ushort pull = Centre(ship.X, paletteRequest);
        if (!Clamped) ship.PullX(pull);
    }

    /// <summary>True when the last <see cref="Centre(ushort, int)"/> hit an end of the range (the ship is not pulled then).</summary>
    public bool Clamped { get; private set; }

    /// <summary>The centring on the ship's X alone: returns the pull the ship must take (0 when clamped).</summary>
    public ushort Centre(ushort shipX, int paletteRequest)
    {
        short pull = (short)(((shipX >> 8) - (ShipMovement.CenterX >> 8)) << 3);
        Accumulator = (uint)(Accumulator + (short)(pull << 1));
        bool clamped = false;
        if (Range != 0)
        {
            // $00:CAC6-CB02: past either end the accumulator is set to the end (0, or 255 pixels and a fraction of 255) and the
            // ship is not pulled
            ushort word = (ushort)(Accumulator >> 8);
            if (pull >= 0 && word >= Range) { Accumulator = Accumulator & 0xFF000000 | (uint)(Range << 8 | 0xFF); clamped = true; }
            else if (pull < 0 && (short)word < 0) { Accumulator &= 0xFF000000; clamped = true; }
        }
        Pixels = (ushort)((ushort)(Accumulator >> 8) + Base);
        if (paletteRequest == QuarterSpeedPaletteRequest) Quarter = (ushort)(Half >> 1);
        Clamped = clamped;
        return clamped ? (ushort)0 : (ushort)pull;
    }

    /// <summary>BG1's horizontal scroll register (below the split line) for the palette request in force: $0602 with request $15
    /// (the first section) and with the mid-boss's $13/$14 (it writes $0602 itself; replays), else the pixels.</summary>
    public int Bg1(int paletteRequest) => Range != 0 ? Pixels : paletteRequest is QuarterSpeedPaletteRequest or 0x13 or 0x14 ? Quarter : Pixels;

    /// <summary>BG2's horizontal scroll register.</summary>
    public int Bg2 => Half;
}
