using Axelay.Core.Player;

namespace Axelay.Core.Tests;

public class ShipMovementTests
{
    // Numbers below come from the Mesen2 capture of 2026-10-10 (docs/rom-notes.md), not from guesses.

    [Fact]
    public void RightFromNearCentre_FirstStepsMatchTheCapture()
    {
        var ship = new ShipPosition(0x3C58, 0x9EDD);
        ship = ShipMovement.Step(ship, Directions.Right);
        Assert.Equal(0x3D76, ship.X);
        ship = ShipMovement.Step(ship, Directions.Right);
        Assert.Equal(0x3E8C, ship.X);
        Assert.Equal(0x9EDD, ship.Y);
    }

    [Fact]
    public void ReleaseFarFromCentre_IsPulledBack()
    {
        // Capture frames 319-321: X 0x5FF6 (Right released) then 0x5ED6, 0x5DBE
        var ship = new ShipPosition(0x5FF6, 0x9EDD);
        ship = ShipMovement.Step(ship, Directions.None);
        Assert.Equal(0x5ED6, ship.X);
        ship = ShipMovement.Step(ship, Directions.None);
        Assert.Equal(0x5DBE, ship.X);
    }

    [Fact]
    public void IdleAtCentre_DoesNotMove()
    {
        var ship = new ShipPosition(ShipMovement.CenterX, 0x9EDD);
        Assert.Equal(ship, ShipMovement.Step(ship, Directions.None));
    }

    [Fact]
    public void YHasNoCentring()
    {
        var ship = new ShipPosition(ShipMovement.CenterX, 0x7000);
        Assert.Equal(0x7000, ShipMovement.Step(ship, Directions.None).Y);
    }

    [Theory]
    [InlineData(Directions.Right, 294, 0)]
    [InlineData(Directions.Left, -294, 0)]
    [InlineData(Directions.Down, 0, 294)]
    [InlineData(Directions.Up, 0, -294)]
    [InlineData(Directions.Up | Directions.Right, 208, -208)]
    [InlineData(Directions.Down | Directions.Left, -208, 208)]
    [InlineData(Directions.Left | Directions.Right, 0, 0)]
    [InlineData(Directions.Up | Directions.Down, 0, 0)]
    [InlineData(Directions.Up | Directions.Down | Directions.Left | Directions.Right, 0, 0)]
    public void SpeedTable_MatchesTheRom(Directions held, int dx, int dy)
    {
        Assert.Equal(((short)dx, (short)dy), ShipMovement.Speed(held));
    }

    [Fact]
    public void MoveOutsideTheBounds_IsSkippedNotClamped()
    {
        var atTopLimit = new ShipPosition(ShipMovement.CenterX, 0x6000 + 100);
        // Up would give 0x6000 + 100 - 294 = below MinY: the move is rejected, Y unchanged
        Assert.Equal(0x6000 + 100, ShipMovement.Step(atTopLimit, Directions.Up).Y);
    }

    [Fact]
    public void RightHeldForever_SettlesNearTheDocumentedEquilibrium()
    {
        var ship = new ShipPosition(ShipMovement.CenterX, 0x9EDD);
        for (int i = 0; i < 600; i++) ship = ShipMovement.Step(ship, Directions.Right);
        Assert.InRange(ship.X, 0x5F00, 0x6040);   // rom-notes: $3B00 + 294 * 32 = $6020
    }
}
