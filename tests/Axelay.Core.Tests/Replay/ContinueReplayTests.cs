using Axelay.Core.Stage;

namespace Axelay.Core.Tests.Replay;

/// <summary>
/// The game across the death capture's two game overs (M4 step 11, docs/enemy-findings.md section 14): each game over ends the
/// run in mode 7 and takes one continue as the original's continue screen does ($1E60 written by $00:A470, the w rows), and the
/// run after the continue (<see cref="ReplayCaptures.DeathAfterContinue"/>: score 0, extend $3000, lives 3, hi score kept, from
/// <see cref="GameProgress"/>) is the one the other replays compare step by step. Skips without the capture.
/// </summary>
public class ContinueReplayTests
{
    [SkippableFact]
    public void GameOversTakeTheContinuesTheOriginalTakes()
    {
        var continued = ReplayCaptures.DeathAfterContinue();
        Skip.If(continued == null, "no captures/death-*/stage-0.csv");
        var all = ShipCapture.Death()!;
        var written = all.Writes.Where(w => w.Address == 0x1E60).Select(w => w.Value).ToList();
        Assert.True(written.Count >= 2, $"only {written.Count} writes of $1E60");

        var progress = ReplayCaptures.Progress!;
        Assert.Equal(written[0], progress.Continues);   // the first game over
        Assert.True(progress.CanContinue);
        Assert.Equal((0u, 0x3000u, (ushort)3), (progress.Score, progress.NextExtend, progress.Lives));

        var replay = new ShipReplay(continued!);
        for (int i = 0; i < continued!.Steps.Count; i++) replay.Step(i);
        Assert.Equal(StageMode.GameOver, replay.Run.Mode);
        progress.GameOver(replay.Run);
        Assert.Equal(written[1], progress.Continues);   // the second
        Assert.Equal(ShipReplay.CapturedHiScore(continued.Steps[^1]), progress.HiScore);
    }
}
