namespace Axelay.Core.Tests.Replay;

/// <summary>
/// The stage 2 capture as the M5 replays read it (<see cref="ShipCapture.Stage2"/>, docs/stage2-findings.md section 0): its steps run
/// from the setup (mode 5) without a gap in the step counter to the stage clear (mode $0B), and the script position $080C stops
/// at 8,064 for the boss arena. Skips without the capture.
/// </summary>
public class Stage2CaptureTests
{
    [SkippableFact]
    public void TheStage2CaptureRunsFromTheSetupToTheStageClear()
    {
        var capture = ShipCapture.Stage2();
        Skip.If(capture == null, "no captures/stage2-*/stage-6.csv");
        var steps = capture.Steps;
        Assert.Equal(5, steps[0].Word(0x32));
        Assert.Equal(0x0B, steps[^1].Word(0x32));
        Assert.Equal(41906, steps[^1].Frame);
        Assert.All(steps, s => Assert.True(s.HasStageRow));
        for (int i = 1; i < steps.Count; i++)
            Assert.True(steps[i].Word(0x36) == (ushort)(steps[i - 1].Word(0x36) + 1), $"step counter gap at frame {steps[i].Frame}");
        Assert.Equal(0x1F80, steps[^1].Word(0x080C));   // (the setup steps still hold stage 1's negated position)
    }
}
