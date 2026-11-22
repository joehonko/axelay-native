using Axelay.Core.Stage;

namespace Axelay.Core.Tests;

public class StageScrollTests
{
    private static ScrollSetup Setup() => new(0x0800, 0x00C0, 0x0800, 0x1D0, [new SpeedRamp(0x0080, -1), new SpeedRamp(0x0040, -8)], 11, 8);

    [Fact]
    public void PositionIsTheNegatedHighPartOfTheAccumulator()
    {
        var s = new StageScroll(Setup());
        s.Step();                                   // fly-in: two passes at $0800
        Assert.Equal(0x1000u, s.Bg1.Accumulator);
        Assert.Equal((ushort)0xFFF0, s.Bg1.Position);
        Assert.Equal(16, s.Bg1.Travelled);
    }

    [Fact]
    public void TriggerLoadsTheStageSpeedsThenOneIdleStepThenPlay()
    {
        var s = new StageScroll(Setup());
        while (s.Phase == ScrollPhase.FlyIn) s.Step();
        Assert.True(s.Triggered);
        Assert.Equal((ushort)0x00C0, s.Bg1.Speed);
        var before = s.Bg1.Accumulator;
        s.Step();                                   // the idle step
        Assert.Equal(before, s.Bg1.Accumulator);
        Assert.False(s.LastStepWasPlay);
        s.Step();
        Assert.True(s.LastStepWasPlay && s.TablesBuilt);
        Assert.Equal(before + 0xC0, s.Bg1.Accumulator);
    }

    [Fact]
    public void RampStopsAtItsTarget()
    {
        var s = new StageScroll(Setup());
        s.StartRamp(s.Bg2, 1);                      // $0040 by -8
        while (s.Phase != ScrollPhase.Play || s.Bg2.Speed != 0x0040) s.Step();
        s.Step();
        Assert.Equal((ushort)0x0040, s.Bg2.Speed);
        Assert.Equal((ushort)0, s.Bg2.RampStep);
    }

    [Fact]
    public void SetSpeedsTakesOneNibblePerLayer()
    {
        var s = new StageScroll(Setup());
        s.SetSpeeds(0x21);
        Assert.Equal(((ushort)0x0100, (ushort)0x0200), (s.Bg1.Speed, s.Bg2.Speed));
        s.SetSpeeds(0);
        Assert.Equal(((ushort)0, (ushort)0), (s.Bg1.Speed, s.Bg2.Speed));
    }

    [Fact]
    public void VerticalScrollUsesTheSkyValueThenCurvePlusPosition()
    {
        var curve = Enumerable.Range(0, 224).Select(l => l < 32 ? 0 : l - 32).ToArray();
        Assert.Equal(454, StageScroll.VerticalScroll(curve, 32, 454, 0xFE2F, 10));
        Assert.Equal(0x02F, StageScroll.VerticalScroll(curve, 32, 454, 0xFE2F, 32));
        Assert.Equal(0x02F + 100, StageScroll.VerticalScroll(curve, 32, 454, 0xFE2F, 132));
    }
}
