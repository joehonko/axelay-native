using Axelay.Core.Flow;
using Axelay.Core.Tests.Replay;

namespace Axelay.Core.Tests;

/// <summary>The practice aid --level (M6 step 9, <see cref="GameFlow.SetPracticeLevel"/>): LEVEL and the continues as the set-up screen
/// sets them, and a new game at that level; beyond hard (3) keeps LEVEL at HARD and plays at 3, as a hard loop's hand-over leaves it.</summary>
public class PracticeLevelTests
{
    [SkippableTheory]
    [InlineData(0, 0, 7)]
    [InlineData(1, 1, 5)]
    [InlineData(2, 2, 3)]
    [InlineData(3, 2, 3)]
    public void ANewGamePlaysAtThePracticeLevel(int level, int setting, int continues)
    {
        Skip.IfNot(File.Exists(Path.Combine(ShipCapture.RepoRoot(), "assets", "base", "screens", "continue", "countdown.json")));
        var flow = new GameFlow(_ => throw new InvalidOperationException(), FlowReplayTests.WeaponTables(), FlowReplayTests.ContinueTables());
        flow.SetPracticeLevel(level);
        flow.NewGame();
        Assert.Equal(level, flow.Difficulty);
        Assert.Equal(setting, flow.Options.Level);
        Assert.Equal(continues, flow.Progress.Continues);
    }
}
