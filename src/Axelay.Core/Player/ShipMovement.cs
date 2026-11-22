namespace Axelay.Core.Player;

/// <summary>The four direction buttons, in the bit order the original uses (Up bit 3 ... Right bit 0).</summary>
[Flags]
public enum Directions
{
    None = 0,
    Right = 1,
    Left = 2,
    Down = 4,
    Up = 8,
}

/// <summary>
/// Ship position in the original's units: X in 1/256 pixel steps around 0x3B00 (idle centre), Y likewise.
/// Not a pixel position; the picture position is derived from these values.
/// </summary>
public readonly record struct ShipPosition(ushort X, ushort Y);

/// <summary>
/// One logic step of the ship's movement as read from the original (rom-notes.md, "Ship movement, as read from the ROM"):
/// a push from the direction buttons (table at $13:8B34), a bounded move, and a centring pull on X only.
/// </summary>
public static class ShipMovement
{
    public const ushort CenterX = 0x3B00;

    /// <summary>X moves only if the result is in [MinX, MaxX); otherwise X is left unchanged (not clamped).</summary>
    public const ushort MinX = 0x0500, MaxX = 0x7900;

    /// <summary>Y moves only if the result is in [MinY, MaxY); otherwise Y is left unchanged (not clamped).</summary>
    public const ushort MinY = 0x6000, MaxY = 0xBD00;

    private const short Straight = 294;   // 0x0126
    private const short Diagonal = 208;   // 0x00D0, about 294 / sqrt(2)

    /// <summary>Speed (dx, dy) for a combination of direction buttons; opposite buttons together cancel to zero.</summary>
    public static (short Dx, short Dy) Speed(Directions held) => held switch
    {
        Directions.Right => (Straight, 0),
        Directions.Left => (-Straight, 0),
        Directions.Down => (0, Straight),
        Directions.Up => (0, -Straight),
        Directions.Down | Directions.Right => (Diagonal, Diagonal),
        Directions.Down | Directions.Left => (-Diagonal, Diagonal),
        Directions.Up | Directions.Right => (Diagonal, -Diagonal),
        Directions.Up | Directions.Left => (-Diagonal, -Diagonal),
        _ => (0, 0),
    };

    /// <summary>The centring pull: how far X is pulled back towards <see cref="CenterX"/> this step (1/32 of the offset).</summary>
    public static ushort CentringPull(ushort x) => (ushort)(((x >> 8) - (CenterX >> 8)) * 8);

    /// <summary>
    /// Advances the ship by one logic step. The pull uses the X before the move (checked against the first steps of
    /// a captured run: 0x3C58 with Right held becomes 0x3D76); the order relative to the bounds check is checked by the replay test.
    /// </summary>
    public static ShipPosition Step(ShipPosition ship, Directions held)
    {
        var (dx, dy) = Speed(held);
        var (x, y) = BoundedMove((ushort)(ship.X - CentringPull(ship.X)), ship.Y, dx, dy);
        return new ShipPosition(x, y);
    }

    /// <summary>$00:C358-$C37B: each axis moves only if the result stays inside its bounds.</summary>
    public static (ushort X, ushort Y) BoundedMove(ushort x, ushort y, short dx, short dy)
    {
        ushort movedX = (ushort)(x + dx);
        if (movedX >= MinX && movedX < MaxX) x = movedX;
        ushort movedY = (ushort)(y + dy);
        if (movedY >= MinY && movedY < MaxY) y = movedY;
        return (x, y);
    }

    // ---- side view ($00:BEEA, docs/ship-findings.md section 9): X in half pixels, Y in pixels ----

    /// <summary>Side-view bounds ($00:BFC3-$BFE0): X moves only inside [SideMinX, SideMaxX), Y inside [SideMinY, SideMaxY).</summary>
    public const ushort SideMinX = 0x0600, SideMaxX = 0x7000, SideMinY = 0x0C00, SideMaxY = 0xD400;

    private const short SideStraightY = 588;   // 0x024C: twice the sideways speed (Y counts pixels, X half pixels)
    private const short SideDiagonalY = 416;   // 0x01A0

    /// <summary>Side-view speed (table $13:8AF4) for a combination of direction buttons.</summary>
    public static (short Dx, short Dy) SideSpeed(Directions held) => held switch
    {
        Directions.Right => (Straight, 0),
        Directions.Left => (-Straight, 0),
        Directions.Down => (0, SideStraightY),
        Directions.Up => (0, -SideStraightY),
        Directions.Down | Directions.Right => (Diagonal, SideDiagonalY),
        Directions.Down | Directions.Left => (-Diagonal, SideDiagonalY),
        Directions.Up | Directions.Right => (Diagonal, -SideDiagonalY),
        Directions.Up | Directions.Left => (-Diagonal, -SideDiagonalY),
        _ => (0, 0),
    };

    /// <summary>$00:BFBD-$BFE0 (and the recoil's move, with its carries): each axis moves only inside the side-view bounds.</summary>
    public static (ushort X, ushort Y) SideBoundedMove(ushort x, ushort y, short dx, short dy)
    {
        ushort movedX = (ushort)(x + dx);
        if (movedX >= SideMinX && movedX < SideMaxX) x = movedX;
        ushort movedY = (ushort)(y + dy);
        if (movedY >= SideMinY && movedY < SideMaxY) y = movedY;
        return (x, y);
    }
}
