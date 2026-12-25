using Axelay.Core.Objects;
using Axelay.Core.Player;

namespace Axelay.Core.Tests;

/// <summary>The wind laser's path choice: 12 words at $13:8080, then the paths' entries from $8098.</summary>
public class WindLaserTests
{
    private const int FirstPath = 0x8098;

    // made-up data in the real layout: every table word points at the first path, whose entries are all 0
    private static MotionTables Tables()
    {
        var wind = new byte[0x2000];
        for (int path = 0; path < 12; path++)
            (wind[0x80 + 2 * path], wind[0x81 + 2 * path]) = (FirstPath & 0xFF, FirstPath >> 8);
        int[] zero = new int[256];
        return new MotionTables(zero, zero, zero, zero) { WindLaser = wind };
    }

    [Theory]
    [InlineData(Pad.None)]
    [InlineData(Pad.Right)]
    [InlineData(Pad.Left)]
    [InlineData(Pad.Left | Pad.Right)]   // a keyboard can hold both
    public void EveryDirectionReadsInsideThePathTable(Pad held)
    {
        var tables = Tables();
        var rng = new Rng();
        var objects = new PlayerObjects(tables, rng, new SceneryOffsets()) { SideView = true };
        var ship = new Ship { SideView = true };
        objects.Ship = ship;
        var weapons = new Weapons(objects, rng, tables, [5, 0, 0, 0, 0]) { SideView = true };
        ship.Spawn(weapons.Slots);
        while (ship.State != ShipState.Flying) ship.Step(Pad.None, weapons.Slots, objects, rng);
        var input = new PadInput();
        input.Step(Pad.A | held);
        weapons.Step(ship, input, Pad.A | held);
        var beams = objects.Slots.Where(r => r.Kind == PlayerObjects.WindBeam).ToList();
        Assert.Equal(8, beams.Count);
        Assert.All(beams, b => Assert.Equal(FirstPath, b.B));
        for (ushort clock = 1; clock < 20; clock++) objects.Step(clock);   // threw: the path read left the pack's copy of bank $13
    }
}
