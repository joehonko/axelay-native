namespace Axelay.Core.Stage;

/// <summary>
/// Stage 3's colour animation ($00:CB33, the end of the per-stage routine $00:CAA2): $C0 runs a triangle that scales entries 68-70
/// every step, entries 40-44 while the gate $0358 is 3; with the gate at 4 the words of a six-colour ring turn through entries 81-86
/// ($C2). Colours from the pack table colours3b ($04:BDBB on). stage3-findings.md section 15.
/// </summary>
public sealed class Stage3Colours(PaletteBuffer palette, IReadOnlyList<int> colours)
{
    /// <summary>The first word of the pack table colours3b.</summary>
    public const int Base = 0xBDBB;

    private byte _c0;   // $C0
    private int _c2;    // $C2

    private int Word(int address) => colours[(address - Base) / 2];

    public void Step(int gate)
    {
        _c0 += 4;
        int t = (_c0 & 0x80) != 0 ? _c0 ^ 0xFF : _c0;
        t &= 0x7F;
        palette.Set(68, PaletteBuffer.Scale(Word(0xBDE3), t / 2 + 0xC0));
        palette.Set(69, PaletteBuffer.Scale(Word(0xBDE5), 0xFF - t));
        palette.Set(70, PaletteBuffer.Scale(Word(0xBDE7), t + 0x80));
        if (gate == 3)
        {
            for (int k = 0; k < 5; k++) palette.Set(40 + k, PaletteBuffer.Scale(Word(0xBE6D + 2 * k), t + 0x80));
        }
        else if (gate == 4)
        {
            _c2 = (_c2 & 0x1F) - 1;
            if (_c2 < 0) _c2 = 0x17;
            int x = _c2 >> 1 & 0xFE;
            for (int k = 0; k < 6; k++)
            {
                palette.Set(81 + k, Word(0xBEBF + x));
                x += 2;
                if (x == 0xC) x = 0;   // $00:CF91
            }
        }
    }
}
