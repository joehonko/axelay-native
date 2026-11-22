namespace Axelay.Core.Objects;

/// <summary>
/// One slot of an object pool (24-byte records in the original; docs/ship-findings.md section 6b). The port keeps a slot's
/// fields across occupants on purpose: freeing clears only <see cref="Kind"/> and <see cref="Mode"/>, and some handlers read
/// fields their creator never set (type 5 counts <see cref="E"/> up), so exact behaviour needs the leftovers. The meaning
/// of <see cref="A"/>-<see cref="E"/> depends on the kind; the handlers name them where they use them.
/// </summary>
public sealed class ObjectRecord
{
    /// <summary>+00: object type, 0 = free.</summary>
    public ushort Kind;
    /// <summary>+02: mode word (0 for the trailing segments of a bomb; non-zero objects take part in the ground check).</summary>
    public ushort Mode;
    /// <summary>+04: size byte (collision box class, read by the enemy collision code, M4).</summary>
    public byte Size;
    /// <summary>+05: hit byte, set by the enemy collision code or the ground check ($FF).</summary>
    public byte Hit;
    /// <summary>+06/+08: position in the original's units (high byte about 2 pixels).</summary>
    public ushort X, Y;
    /// <summary>+0A/+0C: velocity per update.</summary>
    public ushort Vx, Vy;
    /// <summary>+0E, +10, +12, +14, +16: per-kind fields.</summary>
    public ushort A, B, C, D, E;

    public bool IsFree => Kind == 0;

    /// <summary>$02:9C41: only the type and the mode word are cleared.</summary>
    public void Free()
    {
        Kind = 0;
        Mode = 0;
    }

    /// <summary>The 24 bytes as the original stores them (for replays and debugging).</summary>
    public byte[] ToBytes()
    {
        var b = new byte[24];
        void W(int o, ushort v) { b[o] = (byte)v; b[o + 1] = (byte)(v >> 8); }
        W(0, Kind); W(2, Mode); b[4] = Size; b[5] = Hit; W(6, X); W(8, Y); W(10, Vx); W(12, Vy);
        W(14, A); W(16, B); W(18, C); W(20, D); W(22, E);
        return b;
    }

    /// <summary>Loads the 24 bytes as the original stores them (replay set-up).</summary>
    public void FromBytes(byte[] b)
    {
        ushort R(int o) => (ushort)(b[o] | b[o + 1] << 8);
        Kind = R(0); Mode = R(2); Size = b[4]; Hit = b[5]; X = R(6); Y = R(8); Vx = R(10); Vy = R(12);
        A = R(14); B = R(16); C = R(18); D = R(20); E = R(22);
    }
}
