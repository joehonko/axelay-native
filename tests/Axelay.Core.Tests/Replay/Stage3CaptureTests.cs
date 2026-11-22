namespace Axelay.Core.Tests.Replay;

/// <summary>
/// The stage 3 capture as the M5 replays read it (<see cref="ShipCapture.Stage3"/>, docs/stage3-findings.md section 0): its steps run
/// from the setup (mode 5) without a gap in the step counter to the stage clear (mode $0B, frame 60,524), and the script position
/// stops at 10,192 ($080C holds it negated, as on stage 1). Skips without the capture.
/// </summary>
public class Stage3CaptureTests
{
    [SkippableFact]
    public void TheStage3CaptureRunsFromTheSetupToTheStageClear()
    {
        var capture = ShipCapture.Stage3();
        Skip.If(capture == null, "no captures/stage3-*/stage-16.csv");
        var steps = capture.Steps;
        Assert.Equal(5, steps[0].Word(0x32));
        Assert.Equal(42733, steps[0].Frame);
        Assert.Equal(0x0B, steps[^1].Word(0x32));
        Assert.Equal(60524, steps[^1].Frame);
        Assert.All(steps, s => Assert.True(s.HasStageRow));
        for (int i = 1; i < steps.Count; i++)
            Assert.True(steps[i].Word(0x36) == (ushort)(steps[i - 1].Word(0x36) + 1), $"step counter gap at frame {steps[i].Frame}");
        Assert.Equal(10192, -(short)steps[^1].Word(0x080C));
    }
}
