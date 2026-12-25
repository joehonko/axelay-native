using Axelay.Core.Objects;
using Axelay.Core.Stage;

namespace Axelay.Core.Tests;

/// <summary>A pack without enemies.json runs its stages without enemies (StageSession.Enemies), stages 3 and 5 too.</summary>
public class NoEnemyTablesTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(4)]
    public void ATopViewStageRunsWithoutTheEnemyTables(int stageIndex)
    {
        int[] zero = new int[256];
        var setup = new ScrollSetup(0x400, 0x80, 0x40, 0x100, [], 11, 2);
        var run = new StageRun(setup, [], new MotionTables(zero, zero, zero, zero), new SpriteDefinitions(new Dictionary<int, IReadOnlyList<SpritePiece>>()))
            { StageIndex = stageIndex };
        for (int i = 0; i < 300; i++) run.Step(Axelay.Core.Player.Pad.None);
        Assert.Null(run.Types3);
        Assert.Null(run.Types5);
        Assert.Equal(StageMode.Play, run.Mode);
    }
}
