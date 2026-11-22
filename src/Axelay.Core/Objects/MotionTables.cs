namespace Axelay.Core.Objects;

/// <summary>
/// The motion tables objects use (the pack's tables.json; docs/ship-findings.md section 6b): three signed word tables read by
/// angle (0-255 = a full turn) and the perspective byte table by Y high byte. The host passes them; Core knows no packs.
/// </summary>
public sealed record MotionTables(IReadOnlyList<int> SineE129, IReadOnlyList<int> SineE329, IReadOnlyList<int> SineE529,
    IReadOnlyList<int> Perspective)
{
    /// <summary>The wind laser's data in bank $13 from <see cref="WindLaserBase"/> (its pieces at $8000-$807F, the path table at $8080,
    /// the paths of 6-byte entries from $8098; M6 step 6), or null when the pack has none.</summary>
    public IReadOnlyList<byte>? WindLaser { get; init; }

    /// <summary>The bank-$13 address of <see cref="WindLaser"/>'s first byte.</summary>
    public const int WindLaserBase = 0x8000;

    /// <summary>$02:BC02: velocity for angle <paramref name="angle"/> from the $01:E329 table: vx = table[a], vy = 2 x table[(a ^ $80) + $40].</summary>
    public (ushort Vx, ushort Vy) VelocityE329(int angle) =>
        ((ushort)SineE329[angle & 0xFF], (ushort)(SineE329[((angle ^ 0x80) + 0x40) & 0xFF] << 1));

    /// <summary>$02:BBAE: velocity for an angle from the $01:E129 table: vx = table[a] / 2 (arithmetic), vy = table[(a ^ $80) + $40].</summary>
    public (ushort Vx, ushort Vy) VelocityBBAE(int angle) =>
        ((ushort)(SineE129[angle & 0xFF] >> 1), (ushort)SineE129[((angle ^ 0x80) + 0x40) & 0xFF]);

    /// <summary>$02:BBC7: the same from the $01:E129 table (vx = table[a], vy = 2 x table[(a ^ $80) + $40]).</summary>
    public (ushort Vx, ushort Vy) VelocityE129(int angle) =>
        ((ushort)SineE129[angle & 0xFF], (ushort)(SineE129[((angle ^ 0x80) + 0x40) & 0xFF] << 1));
}
