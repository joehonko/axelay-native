using Axelay.Core.Stage;

namespace Axelay.Core.Tests.Replay;

/// <summary>
/// M6 step 9: stages 2-6 at easy, hard and beyond hard against the level captures (<see cref="ShipCapture.Level"/>, captures/level-*/;
/// docs/flow-findings.md section 11), each through the same replay as its normal capture (the ship, the player objects, every enemy
/// record, the scroll, the script, score and effects; the picture checks tied to the normal capture's frames are left out), from the
/// stage's setup to its clear. Stage 1 runs in the stage 1 replays (EnemyReplayTests and the others: "easy1", "hard1", "beyond1").
/// Skips without a capture that reaches the stage's clear.
/// </summary>
public class LevelReplayTests(Xunit.Abstractions.ITestOutputHelper output)
{
    public static TheoryData<string, int> Cases()
    {
        var data = new TheoryData<string, int>();
        foreach (var level in ShipCapture.Levels.Keys) for (int stage = 2; stage <= 6; stage++) data.Add(level, stage);
        return data;
    }

    [SkippableTheory]
    [MemberData(nameof(Cases))]
    public void TheStageFollowsTheLevelCapture(string level, int stage)
    {
        var capture = ShipCapture.Level(level, stage);
        Skip.If(capture == null, $"no captures/level-*/{level} through stage {stage}'s clear");
        Assert.Equal(ShipCapture.Levels[level], ShipReplay.CapturedLevel(capture!));
        var (failures, steps, play, mode) = stage switch
        {
            2 => Stage2StageRunReplayTests.Replay(level: capture, levelFolder: ShipCapture.LevelFolder(level)) is var r2 ? (r2.Failures, r2.Steps, r2.Play, r2.Replay.Run.Mode) : default,
            3 => Stage3StageRunReplayTests.Replay(level: capture) is var r3 ? (r3.Failures, r3.Steps, r3.Play, r3.Replay.Run.Mode) : default,
            4 => Stage4StageRunReplayTests.Replay(level: capture) is var r4 ? (r4.Failures, r4.Steps, r4.Play, r4.Replay.Run.Mode) : default,
            5 => Stage5StageRunReplayTests.Replay(level: capture) is var r5 ? (r5.Failures, r5.Steps, r5.Play, r5.Replay.Run.Mode) : default,
            _ => Stage6StageRunReplayTests.Replay(level: capture) is var r6 ? (r6.Failures, r6.Steps, r6.Play, r6.Replay.Run.Mode) : default,
        };
        output.WriteLine($"{level} stage {stage}: {steps} steps, {play} play steps, frames {capture!.Steps[0].Frame}-{capture.Steps[^1].Frame}");
        Assert.True(failures.Count == 0, $"{failures.Count}+ mismatches over {steps} steps:\n" + string.Join("\n", failures.Take(20)));
        Assert.Equal(StageMode.StageClear, mode);
        Assert.True(play > 5000, $"only {play} play steps");
    }
}
