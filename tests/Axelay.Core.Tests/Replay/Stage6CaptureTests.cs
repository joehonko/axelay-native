namespace Axelay.Core.Tests.Replay;

/// <summary>
/// The stage 6 capture as the M5 replays read it (<see cref="ShipCapture.Stage6"/>, docs/stage6-findings.md section 0): segment 38 of the
/// stage 5 folder plus segments 39-56 of the stage 6 folder, one run of steps without a gap in the step counter from stage 6's first step in
/// mode 5 (frame 98,029) to the stage clear (mode $0B, frame 138,324). Skips without the captures.
/// </summary>
public class Stage6CaptureTests
{
    [SkippableFact]
    public void TheStage6CaptureRunsFromTheSetupToTheStageClear()
    {
        var capture = ShipCapture.Stage6();
        Skip.If(capture == null, "no captures/stage5-*/stage-38.csv and captures/stage6-*/stage-39.csv");
        var steps = capture.Steps;
        Assert.Equal(5, steps[0].Word(0x32));
        Assert.Equal(98029, steps[0].Frame);
        Assert.Equal(0x0B, steps[^1].Word(0x32));
        Assert.Equal(138324, steps[^1].Frame);
        Assert.All(steps, s => Assert.True(s.HasStageRow));
        for (int i = 1; i < steps.Count; i++)
            Assert.True(steps[i].Word(0x36) == (ushort)(steps[i - 1].Word(0x36) + 1), $"step counter gap at frame {steps[i].Frame}");
        Assert.True(capture.SideView);
    }
}
