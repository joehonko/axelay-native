using Axelay.Core.Flow;
using Axelay.Core.Tests.Replay;

namespace Axelay.Core.Tests;

/// <summary>The game mode (M9 step 1, decision 0006): Classic by default; the mode a game plays is latched when it starts; the choice
/// changes nothing else a new game sets up.</summary>
public class GameModeTests
{
    private static GameFlow Flow()
    {
        Skip.IfNot(File.Exists(Path.Combine(ShipCapture.RepoRoot(), "assets", "base", "screens", "continue", "countdown.json")));
        return new GameFlow(_ => throw new InvalidOperationException(), FlowReplayTests.WeaponTables(), FlowReplayTests.ContinueTables());
    }

    [SkippableFact]
    public void ClassicIsTheDefault()
    {
        var flow = Flow();
        Assert.Equal(GameMode.Classic, flow.SelectedMode);
        flow.NewGame();
        Assert.Equal(GameMode.Classic, flow.PlayMode);
    }

    [SkippableFact]
    public void TheModeIsLatchedWhenAGameStarts()
    {
        var flow = Flow();
        flow.SelectedMode = GameMode.New;
        Assert.Equal(GameMode.Classic, flow.PlayMode);   // not before a game starts
        flow.NewGame();
        Assert.Equal(GameMode.New, flow.PlayMode);
        flow.SelectedMode = GameMode.Classic;
        Assert.Equal(GameMode.New, flow.PlayMode);       // a running game keeps its mode
    }

    [SkippableFact]
    public void TheModeChangesNothingElseAboutANewGame()
    {
        var a = Flow();
        var b = Flow();
        b.SelectedMode = GameMode.New;
        a.NewGame();
        b.NewGame();
        Assert.Equal(a.Progress.Continues, b.Progress.Continues);
        Assert.Equal(a.Difficulty, b.Difficulty);
        Assert.Equal(a.Mode, b.Mode);
    }
}
