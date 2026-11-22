using Axelay.Core.Player;
using Axelay.Core.Stage;
using Axelay.Core.Tests.Replay;

namespace Axelay.Core.Tests;

/// <summary>The stage played with scripted input (no capture needed, only the base pack): every stage 1 weapon fires, the
/// second fire too, weapons switch; nothing may throw, and the ship and its shots must be drawn.</summary>
public class ScriptedPlayTests
{
    [SkippableFact]
    public void Stage1PlaysWithEveryWeapon()
    {
        var (setup, records, _, tables, bg1, firstRowRead, ground, sprites) = Stage1Pack.Load();
        var run = new StageRun(setup, records, tables, sprites);
        run.SetGround((c, r) => (ushort)bg1.EntryAt(c, r), firstRowRead, bg1.HeightInTiles, ground, Stage1Pack.GroundLoads());
        int mostSprites = 0, shotsSeen = 0;
        for (int step = 0; step < 4000; step++)
        {
            var pad = Pad.None;
            int phase = step % 600;
            if (phase < 300) pad |= Pad.B;                              // fire (auto-fire when held)
            if (phase is >= 300 and < 500 && step % 8 < 4) pad |= Pad.A; // second fire, tapped
            if (phase == 550) pad |= Pad.R;                             // next weapon
            pad |= (step / 120 % 4) switch { 0 => Pad.Left, 1 => Pad.Up, 2 => Pad.Right, _ => Pad.Down };
            run.Step(pad);
            mostSprites = Math.Max(mostSprites, run.ShownSprites.Count);
            shotsSeen += run.Objects.Slots.Count(o => o.Kind is PlayerObjectsKinds.Shot or PlayerObjectsKinds.LaserShot or
                PlayerObjectsKinds.SpreadShot or PlayerObjectsKinds.SideShot or PlayerObjectsKinds.Bomb);
        }
        Assert.Equal(StageMode.Play, run.Mode);
        Assert.True(mostSprites >= 8, $"at most {mostSprites} sprites");
        Assert.True(shotsSeen > 1000, $"only {shotsSeen} shot-steps");
    }
}

file static class PlayerObjectsKinds
{
    public const ushort Shot = Objects.PlayerObjects.Shot, SideShot = Objects.PlayerObjects.SideShot,
        LaserShot = Objects.PlayerObjects.LaserShot, SpreadShot = Objects.PlayerObjects.SpreadShot, Bomb = Objects.PlayerObjects.Bomb;
}
