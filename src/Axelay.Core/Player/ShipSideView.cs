namespace Axelay.Core.Player;

/// <summary>
/// The side-view ship ($00:BEEA, run by $00:BB1A when $5C = 0; docs/ship-findings.md section 9): the same record, hits, recoil
/// and explosion as the top view, with its own movement table and bounds, its own tilt table (it banks up and down), an entry
/// from the left edge, its own sparks and debris, and its own stage-end flight (off to the right).
/// </summary>
public sealed partial class Ship
{
    /// <summary>The side-view ship's sprite definition ($01:8781, drawn with $02:B143) and its engine flame ($01:DE9D, $02:B2B2).</summary>
    public const int SideShipDefinition = 0x8781, FlameDefinition = 0xDE9D;

    /// <summary>Side view ($5C = 0): the ship flies right and uses $00:BEEA. Set before the first spawn.</summary>
    public bool SideView { get; set; }

    /// <summary>Drawn this step with the engine flame too (side view, every drawing but the explosion's).</summary>
    public bool Flame { get; private set; }

    // $01:84B8: per direction nibble, tilt target (Up $60, Down $A0) and frame column (low 2 bits: 1 Right, 2 Left)
    private static readonly byte[] SideTiltTargets = [0x80, 0x81, 0x82, 0x80, 0xA0, 0x91, 0x92, 0x80, 0x60, 0x71, 0x72, 0x80, 0x80, 0x80, 0x80, 0x80];
    // $01:8432: as $01:8462 with the side-view ship definition in rounds 11 and 12
    private static readonly (ushort Frame, int Definition)[] SideExplosion =
        [(0x15, 0x896D), (0x15, 0x8969), (0x15, 0x8965), (0x15, 0x8961), (0x14, 0x895D), (0x14, 0x8959),
         (0x13, 0x8955), (0x13, 0x8951), (0x12, 0x894D), (0x12, 0x8949), (0x11, 0x8781), (0x10, 0x8781)];

    private const int RightOnly = 1;   // the direction nibble the entry and the stage end draw with

    // $00:BCCA: in from the left, slowing by $10 a step until vx is $80 (32 steps)
    private void StepEnteringSide()
    {
        X = (ushort)(X + Vx);
        Vx = (ushort)(Vx - 0x10);
        if (Vx == 0x0080) State = ShipState.Flying;
        if ((BlinkTimer & 1) != 0) return;
        TiltAndDrawSide(RightOnly);
    }

    // $00:BF83: the move by the pad (a quarter while held: $0362, whatever the speed setting), the tilt and the drawing
    private void FlySide(Pad word)
    {
        int directions = (ushort)word >> 8 & 0x0F;
        if (AutoMoveTimer == 0)
        {
            var (dx, dy) = ShipMovement.SideSpeed((Directions)directions);
            if (SlowMove)
            {
                dx = (short)(dx >> 2);
                dy = (short)(dy >> 2);
            }
            (X, Y) = ShipMovement.SideBoundedMove(X, Y, dx, dy);
        }
        if ((BlinkTimer & 1) != 0) return;
        TiltAndDrawSide(directions);
    }

    // $00:BFEB-$C045: as the top view's tilt with the side-view targets
    private void TiltAndDrawSide(int directions)
    {
        byte e = SideTiltTargets[directions];
        int target = e & 0xF0;
        if (target > Tilt) Tilt += 2;
        else if (target < Tilt) Tilt -= 2;
        int row = ((Tilt - 0x48) & 0xF0) >> 2;
        Anim = (ushort)((Anim + 1) & 3);
        Frame = (ushort)((FrameBases[row + (e & 3)] + (Anim >> 1)) & 0x0F);
        DrawShip();
    }

    // $00:BDCF, first step of the explosion: four sparks with fixed motions (each spawn may fail when the pool is full)
    private void ThrowSparksSide()
    {
        foreach (var (mode, animation, definition, vx, vy, centred) in new (ushort, ushort, ushort, ushort, ushort, bool)[]
                 {
                     (1, 3, 0x8971, 0x0080, 0xFF00, false), (1, 5, 0xDF39, 0x00C0, 0xFFE0, false),
                     (1, 4, 0x8975, 0, 0x0100, false), (0, 6, 0xDF49, 0, 0xFFE0, true),
                 })
        {
            if (!_objects.SpawnSpark(X, Y, out var s)) return;
            if (mode != 0) s.Mode = mode;   // the fourth keeps the spark's mode word
            if (centred) s.X = X;
            s.A = animation;
            s.C = definition;
            s.Vx = vx;
            s.Vy = vy;
        }
    }

    // $00:BB78 (side view, stage index != 5): above $140 the ship flies as usual, $13F-$100 it rolls in place, then (and once
    // at $1F0 and at $88, where the code takes this path for a step) it speeds off to the right
    private void StepStageEndSide(Pad word)
    {
        if (StageEnd == 1)
        {
            StageCleared = true;
            return;
        }
        StageEnd--;
        if (StageIndex != 5 && StageEnd == 0x1F0) Sounds.Add(0x61);      // $00:BBCA
        else if (StageIndex != 5 && StageEnd == 0x88) Sounds.Add(0x75);  // $00:BBB9 (the last stage takes neither, $00:BB7E)
        if (StageEnd != 0x1F0 && StageEnd != 0x88 && StageEnd >= 0x100)
        {
            if (StageEnd >= 0x140)
            {
                FlySide(word);
                return;
            }
            if ((BlinkTimer & 1) != 0) return;
            Frame = RollFrames[(StageEnd - 0x100) >> 3];
            Vx = Vy = 0;
            DrawShip();
            return;
        }
        Vx = (ushort)(Vx + 2);
        ushort x = (ushort)(X + Vx);
        if (x >= 0xC000) return;
        X = x;
        if ((BlinkTimer & 1) != 0) return;
        TiltAndDrawSide(RightOnly);
    }
}
