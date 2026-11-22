namespace Axelay.Core.Enemies;

/// <summary>
/// Stage 2's boss arena window table, $0920-$0C9F (docs/stage2-findings.md section 18): per screen line 0-223 four bytes, window
/// 1's left and right edge, then window 2's (empty while left &gt; right: $FF, $00), read by HDMA channel 4 ($01:82E3: 112 lines
/// from $0920, 112 from $0AE0). The arena uses the windows only for colour maths: inside them the fixed colour is added
/// (<see cref="Stage2BossPicture.Glow"/>). The cannon's charge draws a wedge into it ($03:B2CE); $03:B500 empties a window.
/// The routines are ported with the original's arithmetic (its 8 x 8 multiplier and 16 / 8 divider) since the edges come out
/// of it byte for byte.
/// </summary>
public sealed class ColourWindow
{
    public const int Lines = 224;

    // the direct page $0900 as the routines address it: the table is at $20-$39F; $0900-$091F (their variables) are locals here
    private readonly byte[] _page = new byte[0x400];


    /// <summary>Changed with every write (the renderer copies the table when it changes).</summary>
    public int Version { get; private set; }

    /// <summary>Line <paramref name="line"/>'s edges: window 1 left, right, window 2 left, right.</summary>
    public (int L1, int R1, int L2, int R2) Edges(int line)
    {
        int i = 0x20 + 4 * line;
        return (_page[i], _page[i + 1], _page[i + 2], _page[i + 3]);
    }

    /// <summary>The table's 896 bytes ($0920-$0C9F).</summary>
    public byte[] Table() => _page[0x20..0x3A0];

    /// <summary>$03:B500: window 0 or 1 empty on every line ($00FF words).</summary>
    public void Clear(int window)
    {
        if (window >= 2) return;
        for (int x = 0x20 + 2 * window; x < 0x3A0; x += 4) Word(x, 0x00FF);
        Version++;
    }

    /// <summary>Everything as the boss leaves it ($03:B51F: both windows empty).</summary>
    public void Reset()
    {
        Array.Clear(_page);
        Clear(0);
        Clear(1);
    }

    // ---- $03:B2CE ----
    private int _a0, _a1;          // $0A, $0B: the edges' angles
    private int _at;               // $0C: the apex line's byte in the table (4 x line + $20, + 2 for window 1, + 1 the right edge)
    private int _slope;            // $08: x per line (8.8)
    private int _x0;               // $04: the apex x (8.8)
    private int _sign;             // $06: 0 when the edge runs left, $FFFF right
    private int _cx, _cy;          // $0E, $10: the apex in the object's units (X high byte = 2 pixels, Y high byte = a line)

    /// <summary>
    /// $03:B2CE: a wedge into window <paramref name="window"/> (0 or 1), drawn only on steps whose clock parity differs from the
    /// window number (sine: $01:E129): from the apex (the object's X and Y high bytes) between the angles <paramref name="angle"/> and angle +
    /// <paramref name="width"/>; the lines it does not cross are emptied. Off the right half or below line $F0 it empties the window.
    /// </summary>
    public void Wedge(int window, int angle, int width, int x, int y, int clock, IReadOnlyList<int> sine)
    {
        if (window >= 2 || ((window ^ clock) & 1) == 0) return;
        _sine = sine;
        Version++;
        _a0 = angle & 0xFF;
        _cx = x >> 8 & 0xFF;
        _cy = y >> 8 & 0xFF;
        int column = 0x20 + 2 * window;   // $12
        _at = 4 * _cy + column;
        if ((_cx & 0x80) != 0 || _cy >= 0xF0)
        {
            FillDown(column, 0x00FF, word: true);
            return;
        }
        _a1 = _a0 + width & 0xFF;
        int t = _a0 - 0x40 & 0xFF, w = width & 0xFF, sum = t + w;
        bool carry = sum > 0xFF, overflow = ((t ^ sum) & (w ^ sum) & 0x80) != 0;
        if (overflow || carry)
        {
            // the wedge holds the vertical: one edge column filled on every line, both edges on the same side byte
            int fill = 0;
            if ((_a1 & 0x80) != 0) _at++;
            else { fill = 0xFF; column++; }
            FillDown(column, fill, word: false);
            Edge();
            Swap();
            Edge();
            return;
        }
        if ((sum & 0x80) == 0)
        {
            Swap();
            FillUp(_at, 0x00FF, word: true);
        }
        else FillDown(_at, 0x00FF, word: true);
        Edge();
        Swap();
        _at++;
        Edge();
    }

    private void Swap() => (_a0, _a1) = (_a1, _a0);

    // $03:B389: one edge from the apex at the angle $0A, up or down to the screen's top ($E0 lines below) or its side
    private void Edge()
    {
        _slope = Tangent(_a0, out _);
        _x0 = (_cx << 1 & 0xFF) << 8 | (_cx << 1) >> 8;
        int x = _at;
        if ((_a0 - 0x40 & 0x80) == 0)
        {
            int lines = 0xE0 - _cy;
            int n = LinesToTheSide();
            if (n >= lines)
            {
                if (lines != 0) Down(x, _x0, lines);
                return;
            }
            if (n == 0) return;
            int end = x + 4 * n & 0xFFFF;
            _slope = -_slope & 0xFFFF;
            var (fill, word, at) = SideFill(end);
            FillDown(at, fill, word);
            Up(end, _sign, n);
        }
        else
        {
            int lines = _cy;
            _slope = -_slope & 0xFFFF;
            int n = LinesToTheSide();
            if (n >= lines)
            {
                if (lines != 0) Up(x, _x0, lines);
                return;
            }
            if (n == 0) return;
            int end = x - 4 * n & 0xFFFF;
            _slope = -_slope & 0xFFFF;
            var (fill, word, at) = SideFill(end);
            FillUp(at, fill, word);
            Down(end, _sign, n);
        }
    }

    // $03:B3BD: x on by the slope, then its high byte stored, a line up
    private void Up(int at, int a, int count)
    {
        for (; count > 0; count--, at -= 4)
        {
            a = a + _slope & 0xFFFF;
            _page[at & 0x3FF] = (byte)(a >> 8);
        }
    }

    // $03:B431: the high byte stored, then x on by the slope, a line down
    private void Down(int at, int a, int count)
    {
        for (; count > 0; count--, at += 4)
        {
            _page[at & 0x3FF] = (byte)(a >> 8);
            a = a + _slope & 0xFFFF;
        }
    }

    // $03:B445: what fills the lines past where the edge leaves the screen: $FF on the right side; on the left 0 for a left edge,
    // an empty window ($00FF) for a right edge
    private (int Fill, bool Word, int At) SideFill(int at)
    {
        if ((_sign & 0xFF) != 0) return (0xFF, false, at);
        return (at & 1) == 0 ? (0, false, at) : (0x00FF, true, at - 1);
    }

    // $03:B458 / $03:B464
    private void FillDown(int at, int value, bool word)
    {
        do { Store(at, value, word); at += 4; } while ((at & 0xFFFF) < 0x3A0);
    }

    private void FillUp(int at, int value, bool word)
    {
        do { Store(at, value, word); at = at - 4 & 0xFFFF; } while (at >= 0x20);
    }

    private void Store(int at, int value, bool word)
    {
        if (word) Word(at, value);
        else _page[at & 0x3FF] = (byte)value;
    }

    private void Word(int at, int value)
    {
        _page[at & 0x3FF] = (byte)value;
        _page[at + 1 & 0x3FF] = (byte)(value >> 8);
    }

    // $03:B470: lines until the edge reaches the screen's side: the distance (to X $7B on the right, to 0 on the left) times the
    // tangent of $40 - angle, halved
    private int LinesToTheSide()
    {
        _sign = (_slope & 0x8000) != 0 ? 0 : 0xFFFF;
        int d = _sign != 0 ? 0x7B - _cx & 0xFF : _cx;
        int r = Tangent(0x40 - _a0, out bool infinite);
        if (infinite) return r;
        if ((r & 0x8000) != 0) r = -r & 0xFFFF;
        int low = d * (r & 0xFF), high = d * (r >> 8);
        return ((low >> 8) + high & 0xFFFF) >> 1;
    }

    // $03:B4B7: ((|sine| >> 1) & $FF) << 8 / ((|cosine| >> 2) & $FF), negative when one of them is; $7FFF when the divisor is 0
    private int Tangent(int angle, out bool infinite)
    {
        int flips = 0;
        int s = Sine(angle);
        if ((s & 0x8000) != 0) { s = -s & 0xFFFF; flips++; }
        int dividend = (s >> 1 & 0xFF) << 8;
        int c = Sine(angle - 0x40);
        if ((c & 0x8000) != 0) { c = -c & 0xFFFF; flips++; }
        c >>= 2;
        infinite = c == 0;
        if (infinite) return 0x7FFF;
        int divisor = c & 0xFF;
        int q = divisor == 0 ? 0xFFFF : dividend / divisor;
        return (flips & 1) != 0 ? -q & 0xFFFF : q;
    }

    private IReadOnlyList<int> _sine = [];
    private int Sine(int angle) => _sine[angle & 0xFF] & 0xFFFF;   // $02:BA55
}
