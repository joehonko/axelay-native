using Axelay.Assets.Pack;
using Axelay.Core.Flow;
using Axelay.Core.Player;
using Axelay.Core.Stage;

namespace Axelay.Game.Tests;

/// <summary>M15 step 2: in New mode's boss rush a weapon lost on an earlier stage stays lost into the next stage (decision 0006),
/// but a respawn gives it back, so its shot pictures must be loaded at the stage start as the weapon select loads all three
/// (the tile offset 32 x (slot + 1) in Core and the slot's 32 tiles in the host's sprite page).</summary>
public class RushWeaponPicturesTests
{
    private static string? PackFolder()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
        {
            var p = Path.Combine(d.FullName, "assets", "base");
            if (File.Exists(Path.Combine(p, "manifest.json"))) return p;
        }
        return null;
    }

    [SkippableTheory]
    [InlineData(1, 0)]
    [InlineData(2, 0)]
    [InlineData(2, 2)]
    [InlineData(3, 1)]
    [InlineData(4, 0)]
    [InlineData(5, 0)]
    [InlineData(6, 0)]
    public void ALostWeaponsPicturesAreLoadedAndStayRightAfterADeath(int stage, int lostSlot)
    {
        var folder = PackFolder();
        Skip.If(folder == null, "base pack not found: assets/base");
        var s = new StageSession(Pack.Load(folder!), "stage1", powerOn: true);
        s.Flow.SelectedMode = GameMode.New;
        s.Flow.StartAtPlay(stage - 1);
        ushort[] loadout = [2, 3, 7, 0, 0];
        int weapon = loadout[lostSlot];
        loadout[lostSlot] |= WeaponSlots.LostBit;
        s.Flow.StartAtPlay(stage - 1, StageCarry.From(s.Run) with { Loadout = loadout });
        for (int i = 0; i < 10 && s.Flow.Rush.FightsReached == 0; i++) s.Step();
        Assert.True(s.Flow.InBossRush);
        Assert.True(s.Run.Weapons.Slots.IsLost(lostSlot));   // still lost into the stage (decision 0006)
        Check("at the stage start");

        s.Run.Ship.Hit = 2;   // the ship dies
        int step = 0;
        for (; step < 1000 && s.Run.Weapons.Slots.IsLost(lostSlot); step++) s.Step();
        Assert.False(s.Run.Weapons.Slots.IsLost(lostSlot), "no respawn after the death");
        Assert.Equal(weapon, s.Run.Weapons.Slots[lostSlot]);
        Check("after the respawn");

        void Check(string when)
        {
            Assert.True(32 * (lostSlot + 1) == s.Run.Objects.WeaponTileOffsets[weapon], $"tile offset {when}: {s.Run.Objects.WeaponTileOffsets[weapon]}");
            Assert.True(weapon == SpriteLayer.LoadoutOf(s.Run.Weapons.Slots)[lostSlot], $"sprite page loadout {when}");
        }
    }
}
