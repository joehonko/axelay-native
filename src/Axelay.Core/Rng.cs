namespace Axelay.Core;

/// <summary>
/// The game's random generator ($02:BC15, state $7E:0056; docs/ship-findings.md section 6b): state = state x 5 + $43C3,
/// and the value handed back is the new state with its bytes swapped. Shared by everything that draws random numbers
/// (sparks, bombs, enemies), so the order of the calls matters.
/// </summary>
public sealed class Rng
{
    public ushort State { get; set; }

    public Rng(ushort state = 0) => State = state;

    /// <summary>The next value (byte-swapped state).</summary>
    public ushort Next() => Next(out _);

    /// <summary>The next value and the carry the 65816 code leaves after the final add (some callers subtract with it).</summary>
    public ushort Next(out int carry)
    {
        int sum = (ushort)(State * 5) + 0x43C3;
        carry = sum > 0xFFFF ? 1 : 0;
        State = (ushort)sum;
        return (ushort)(State >> 8 | State << 8);
    }
}
