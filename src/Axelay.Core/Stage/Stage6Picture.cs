namespace Axelay.Core.Stage;

/// <summary>
/// Stage 6's vertical camera (docs/stage6-findings.md section 11): the first part of the stage routine, gate $0358 = 1 ($00:D0EE, frames 98,132-104,307).
/// The camera ($58-$5B, 1/256 px) follows the ship: d = (ship's pixel height - $70) x 8 (16 bits); d >= 0 adds d to the camera and takes it off the ship's
/// height word ($1008), d &lt; 0 the reverse; the camera's middle word ($59) is masked to 9 bits. $1E22 = $59 (BG1's vertical scroll and what the objects read),
/// $1E26 = $59 + $100 (BG2's). Compare stage 4's camera (x 16, 10 bits).
/// </summary>
public sealed class Stage6Camera
{
    private readonly byte[] _camera = new byte[4];   // $58, $59, $5A, $5B

    public ushort Bg1V { get; private set; }
    public ushort Bg2V { get; private set; }

    /// <summary>The camera words $58 and $5A as the stage left them.</summary>
    public void Seed(ushort word58, ushort word5A, ushort bg1V, ushort bg2V)
    {
        _camera[0] = (byte)word58; _camera[1] = (byte)(word58 >> 8);
        _camera[2] = (byte)word5A; _camera[3] = (byte)(word5A >> 8);
        Bg1V = bg1V;
        Bg2V = bg2V;
    }

    /// <summary>The final boss's shake (M5 step 12al2): it writes BG1's height $1E22 itself (BG2's $1E26 is left).</summary>
    public void SetBg1V(ushort bg1V) => Bg1V = bg1V;

    public ushort Word58 => (ushort)(_camera[0] | _camera[1] << 8);
    public ushort Word5A => (ushort)(_camera[2] | _camera[3] << 8);

    /// <summary>One step of $00:D0EE's camera part for the ship's height word <paramref name="shipY"/> ($1008 as the step began); returns the new height word.</summary>
    public ushort Step(ushort shipY)
    {
        int pixel = shipY >> 8 & 0xFF;
        int d = (pixel - 0x70) * 8 & 0xFFFF;
        uint value = (uint)(Word58 | Word5A << 16);
        if ((d & 0x8000) == 0) value += (uint)d; else value -= (uint)(-d & 0xFFFF);
        _camera[0] = (byte)value; _camera[1] = (byte)(value >> 8); _camera[2] = (byte)(value >> 16); _camera[3] = (byte)(value >> 24);
        int middle = (_camera[1] | _camera[2] << 8) & 0x01FF;   // $59 = $59 & $1FF
        _camera[1] = (byte)middle; _camera[2] = (byte)(middle >> 8);
        Bg1V = (ushort)middle;
        Bg2V = (ushort)(middle + 0x100);
        return (ushort)(shipY - d);
    }
}

/// <summary>
/// Stage 6's starfield rows (docs/stage6-findings.md section 11): BG3's horizontal scroll per line, HDMA channel 6 -> $2111 from the indirect table $7E:F600
/// (lines 0-23 the word at $F700, then lines 24-223 repeating the 19 words $F702-$F726). $00:B0AB, run in the stage routine's gates 1-3, adds to each of the 19
/// rows' 32-bit position (word $F702 + 2i high, $F742 + 2i low) the row's speed ($F782 + 2i, the 16-bit random value | $0100, from $00:B02A) plus 3 whole pixels.
/// </summary>
public sealed class Stage6Stars
{
    public const int Rows = 19, FirstLine = 24;

    private readonly ushort[] _whole = new ushort[Rows], _fraction = new ushort[Rows], _speed = new ushort[Rows];

    public void Seed(IReadOnlyList<ushort> whole, IReadOnlyList<ushort> fraction, IReadOnlyList<ushort> speed)
    {
        for (int i = 0; i < Rows; i++) { _whole[i] = whole[i]; _fraction[i] = fraction[i]; _speed[i] = speed[i]; }
    }

    public IReadOnlyList<ushort> Whole => _whole;
    public IReadOnlyList<ushort> Fraction => _fraction;

    /// <summary>$00:B0AB.</summary>
    public void Step()
    {
        for (int i = 0; i < Rows; i++)
        {
            int sum = _fraction[i] + _speed[i];
            _fraction[i] = (ushort)sum;
            _whole[i] = (ushort)(_whole[i] + 3 + (sum >> 16));
        }
    }

    /// <summary>BG3's horizontal scroll on screen line <paramref name="line"/> (0-223): the word at $F700 (0) for lines 0-23, then row (line - 24) mod 19.</summary>
    public int Scroll(int line) => line < FirstLine ? 0 : _whole[(line - FirstLine) % Rows];
}

/// <summary>
/// Stage 6's colour animation (docs/stage6-findings.md section 12): the palette-buffer writes of the stage routine $00:CF9C. Gate 1 ($00:D0EE, from $00:D18B)
/// cycles entries 49-53 through the five words at $04:E32B (<c>$C0</c> counts 39..0, one word per 4 counts) and blends entries 72-75, 78-79, 46-47, 110-111 and 63 with
/// triangle weights from <c>$C2</c> (+16), <c>$C4</c> (+2) and <c>$C6</c> (+1); the other gates ($00:D048) scale entries 46-47, 60-63, 88-89 and 95 by a triangle of
/// <c>$C0</c> (+2). Every colour is a pack table word (colours6lo from $04:E325, colours6hi from $04:E78B), scaled by <see cref="PaletteBuffer.Scale"/> ($00:D2A8, $D2AF)
/// or whitened by <see cref="PaletteBuffer.Whiten"/> ($00:D2FF).
/// </summary>
public sealed class Stage6Colours(IReadOnlyList<int> low, IReadOnlyList<int> high)
{
    /// <summary>$C0 (a word: the gate 1 code counts it as one, the others add to its low byte), $C2, $C4, $C6.</summary>
    public ushort C0 { get; set; }
    public byte C2 { get; set; }
    public byte C4 { get; set; }
    public byte C6 { get; set; }

    private int Lo(int address) => low[(address - 0xE325) >> 1];
    private int Hi(int address) => high[(address - 0xE78B) >> 1];

    // the triangle $00:D1D8 etc.: the sign of the sum flips it
    private static int Triangle(int value) => (value & 0x80) != 0 ? value ^ 0xFF : value;

    /// <summary>$00:D18B-$D28E: gate 1's colours.</summary>
    public void Gate1(PaletteBuffer palette)
    {
        C0 = (ushort)(C0 - 1);
        if ((short)C0 < 0) C0 = 0x27;
        int x = (C0 >> 2) & 0xFE;
        for (int entry = 49; entry <= 53; entry++)
        {
            palette.Set(entry, Lo(0xE32B + x));
            x += 2;
            if (x == 10) x = 0;
        }
        C2 = (byte)(C2 + 0x10);
        int m = (Triangle(C2) + 0x80) & 0xFF;
        foreach (var (entry, address) in new[] { (72, 0xE359), (73, 0xE35B), (74, 0xE35D), (75, 0xE35F), (78, 0xE365), (79, 0xE367) })
            palette.Set(entry, PaletteBuffer.Scale(Lo(address), m));
        C4 = (byte)(C4 + 2);
        m = Triangle(C4) << 1 & 0xFF;
        foreach (var (entry, address) in new[] { (46, 0xE325), (47, 0xE327), (110, 0xE3A5), (111, 0xE3A7) })
            palette.Set(entry, PaletteBuffer.Scale(Lo(address), m));
        C6 = (byte)(C6 + 1);
        m = Triangle(C6) << 1 & 0xFF;
        palette.Set(63, PaletteBuffer.Whiten(Lo(0xE347), m));
    }

    /// <summary>$00:D048-$D0ED: the colours of the gates 2-5.</summary>
    public void Later(PaletteBuffer palette)
    {
        C0 = (ushort)(C0 & 0xFF00 | (byte)(C0 + 2));
        int c0 = C0 & 0xFF;
        int m96 = Triangle(c0) << 1 & 0xFF, half = (m96 >> 1) + 0x80 & 0xFF;
        palette.Set(46, PaletteBuffer.Scale(Hi(0xE78B), m96));
        palette.Set(47, PaletteBuffer.Scale(Hi(0xE78D), m96));
        foreach (var (entry, address) in new[] { (60, 0xE7A7), (61, 0xE7A9), (62, 0xE7AB), (63, 0xE7AD), (88, 0xE7DF) })
            palette.Set(entry, PaletteBuffer.Scale(Hi(address), half));
        palette.Set(89, PaletteBuffer.Scale(Hi(0xE7E1), 0xFF - (m96 >> 1) & 0xFF));
        palette.Set(95, PaletteBuffer.Scale(Hi(0xE7ED), c0));
    }
}

/// <summary>
/// Stage 6's picture state (docs/stage6-findings.md sections 11-12): the camera, the star rows and the colours, with the stage routine's gate logic ($00:CF9C: gate
/// 1 = $D0EE, 2 = $D016, 3 = $D00A (gate 4 after this step), 4 = $D01A, 5 = $CFC2).
/// </summary>
public sealed class Stage6Picture(Stage6Colours colours)
{
    public Stage6Camera Camera { get; } = new();
    public Stage6Stars Stars { get; } = new();
    public Stage6Colours Colours { get; } = colours;

    /// <summary>Gate 5's end ($00:CFF4): HDMA channel 6 only ($420C = $40), no window, the fixed colour $E0, and the gate becomes 2.</summary>
    public bool Gate5Ended { get; private set; }

    /// <summary>The fixed colour value $2132 the fade last wrote (gate 5, $00:CFE7/$CFEF); null before its first write.</summary>
    public int? FixedColourWrites { get; private set; }

    /// <summary>
    /// Gate 5's fade ($00:CFC2): while section mode ($0600) is $74 the low byte of $0602 counts up to $FF, then (section mode anything else) down by one a step; when it
    /// reaches 0 the gate ends (the register stays at its last value). Returns the new gate (5 or 2).
    /// </summary>
    public int Fade(int sectionMode, ref ushort register0602)
    {
        Gate5Ended = false;
        int q = register0602 & 0xFF;
        int add;
        if (sectionMode == 0x74) { if (q >= 0xFF) return 5; add = 1; } else add = 0xFF;
        int sum = q + add & 0xFF;
        if (sum == 0) { Gate5Ended = true; return 2; }
        register0602 = (ushort)(register0602 & 0xFF00 | sum);
        FixedColourWrites = sum;
        return 5;
    }
}
