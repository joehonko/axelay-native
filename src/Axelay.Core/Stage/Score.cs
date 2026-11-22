namespace Axelay.Core.Stage;

/// <summary>
/// The score ($02:B91F; docs/enemy-findings.md section 2): six BCD digits ($0300 low word, $0302 high byte), shown with a
/// trailing 0, capped at 999999; the hi score ($1E4C/$1E4E) follows it; when the score reaches the extend threshold
/// ($0304/$0306) the threshold rises by 7000 (BCD $70 added at $0305) and the ship gains a life (sound $4B).
/// </summary>
public sealed class Score
{
    /// <summary>The score as BCD: 0x00XXYYYY = digits XX YYYY.</summary>
    public uint Value { get; set; }

    public uint HiScore { get; set; }

    /// <summary>The next extend threshold, BCD like <see cref="Value"/>.</summary>
    public uint NextExtend { get; set; } = 0x3000;

    /// <summary>Adds BCD points; returns the number of lives gained (0 or 1).</summary>
    public int Add(int bcdPoints)
    {
        uint low = AddBcd(Value & 0xFFFF, (uint)bcdPoints, out bool carry);
        uint high = AddBcd(Value >> 16, 0, out _, carry);
        Value = high >= 0x100 ? 0x999999 : high << 16 | low;
        if (Value >= HiScore) HiScore = Value;   // compared high word first, then low: the same order as a plain compare
        if (Value < NextExtend) return 0;
        // $0305 (middle byte and top byte as one word) + $70 in BCD
        uint middle = AddBcd(NextExtend >> 8 & 0xFFFF, 0x70, out _);
        NextExtend = middle << 8 | NextExtend & 0xFF;
        return 1;
    }

    /// <summary>16-bit decimal-mode addition as the 65816 does it (valid BCD operands).</summary>
    private static uint AddBcd(uint a, uint b, out bool carry, bool carryIn = false)
    {
        uint result = 0;
        int c = carryIn ? 1 : 0;
        for (int nibble = 0; nibble < 4; nibble++)
        {
            int d = (int)(a >> 4 * nibble & 0xF) + (int)(b >> 4 * nibble & 0xF) + c;
            c = d > 9 ? 1 : 0;
            if (c == 1) d -= 10;
            result |= (uint)d << 4 * nibble;
        }
        carry = c == 1;
        return result;
    }
}
