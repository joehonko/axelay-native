namespace Axelay.Core.Tests.Replay;

/// <summary>
/// The stage 5 capture as the M5 replays read it (<see cref="ShipCapture.Stage5"/>, docs/stage5-findings.md section 0): segment 32 of
/// the stage 4 folder plus segments 33-38 of the stage 5 folder, one run of steps without a gap in the step counter from stage 5's
/// first step in mode 5 to the stage clear (mode $0B, frame 97,312), the script position $080C ending at -10,240. Skips without the captures.
/// </summary>
public class Stage5CaptureTests
{
    [SkippableFact]
    public void TheStage5CaptureRunsFromTheSetupToTheStageClear()
    {
        var capture = ShipCapture.Stage5();
        Skip.If(capture == null, "no captures/stage4-*/stage-32.csv and captures/stage5-*/stage-33.csv");
        var steps = capture.Steps;
        Assert.Equal(5, steps[0].Word(0x32));
        Assert.Equal(0x0B, steps[^1].Word(0x32));
        Assert.Equal(97312, steps[^1].Frame);
        Assert.All(steps, s => Assert.True(s.HasStageRow));
        for (int i = 1; i < steps.Count; i++)
            Assert.True(steps[i].Word(0x36) == (ushort)(steps[i - 1].Word(0x36) + 1), $"step counter gap at frame {steps[i].Frame}");
        Assert.Equal(-10240, (short)steps[^1].Word(0x080C));   // a top view: the position counts down from 0 (stage 3: the same way)
    }
}
