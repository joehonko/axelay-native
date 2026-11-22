namespace Axelay.Core.Tests.Replay;

/// <summary>
/// The stage 4 capture as the M5 replays read it (<see cref="ShipCapture.Stage4"/>, docs/stage4-findings.md section 0): its steps run
/// from the setup (mode 5, frame 61,163) without a gap in the step counter to the stage clear (mode $0B, frame 81,540), and the script
/// position $080C stops at 7,536 (a side view: the position is not negated). Skips without the capture.
/// </summary>
public class Stage4CaptureTests
{
    [SkippableFact]
    public void TheStage4CaptureRunsFromTheSetupToTheStageClear()
    {
        var capture = ShipCapture.Stage4();
        Skip.If(capture == null, "no captures/stage4-*/stage-23.csv");
        var steps = capture.Steps;
        Assert.Equal(5, steps[0].Word(0x32));
        Assert.Equal(61163, steps[0].Frame);
        Assert.Equal(0x0B, steps[^1].Word(0x32));
        Assert.Equal(81540, steps[^1].Frame);
        Assert.All(steps, s => Assert.True(s.HasStageRow));
        for (int i = 1; i < steps.Count; i++)
            Assert.True(steps[i].Word(0x36) == (ushort)(steps[i - 1].Word(0x36) + 1), $"step counter gap at frame {steps[i].Frame}");
        Assert.Equal(7536, steps[^1].Word(0x080C));
    }
}
