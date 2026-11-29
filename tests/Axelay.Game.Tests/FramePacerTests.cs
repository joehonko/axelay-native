namespace Axelay.Game.Tests;

/// <summary>M16 step 4: the fraction of a step the picture shows (<see cref="FramePacer.TickFraction"/>, <see cref="FramePacer.Spread"/>).</summary>
public class FramePacerTests
{
    // runs updates every 1/hz seconds from t; returns (steps, fraction) of each
    private static List<(int Steps, double Fraction)> Run(FramePacer pacer, double hz, int updates, bool vsync, ref double t)
    {
        var list = new List<(int, double)>();
        for (int i = 0; i < updates; i++)
        {
            int steps = pacer.Advance(t, vsync);
            list.Add((steps, pacer.TickFraction));
            t += 1 / hz;
        }
        return list;
    }

    [Fact]
    public void LockedAt60IsAlwaysOne()
    {
        var pacer = new FramePacer();
        double t = 0;
        Run(pacer, 60, 200, vsync: true, ref t);
        Assert.Equal(1, pacer.RefreshesPerStep);
        var after = Run(pacer, 60, 100, vsync: true, ref t);
        Assert.All(after, u => Assert.Equal(1, u.Steps));
        Assert.All(after, u => Assert.Equal(1.0, u.Fraction));
    }

    [Fact]
    public void LockedAt120IsHalfThenOne()
    {
        var pacer = new FramePacer();
        double t = 0;
        Run(pacer, 120, 300, vsync: true, ref t);
        Assert.Equal(2, pacer.RefreshesPerStep);
        var after = Run(pacer, 120, 100, vsync: true, ref t);
        Assert.Equal(50, after.Sum(u => u.Steps));
        foreach (var (steps, fraction) in after) Assert.Equal(steps == 1 ? 0.5 : 1.0, fraction);
        for (int i = 1; i < after.Count; i++) Assert.NotEqual(after[i - 1].Steps, after[i].Steps);   // a step every other refresh
    }

    [Theory]
    [InlineData(144, true)]    // 144 Hz is not locked: free, from real time
    [InlineData(240, true)]
    [InlineData(500, false)]   // vsync off
    public void FreeIsSpreadEvenly(double hz, bool vsync)
    {
        var pacer = new FramePacer();
        double t = 0;
        Run(pacer, hz, 300, vsync, ref t);
        Assert.False(pacer.Locked);
        var after = Run(pacer, hz, 400, vsync, ref t);
        double advance = FramePacer.SnesRate / hz;   // of a step per refresh
        for (int i = 1; i < after.Count; i++)
        {
            Assert.InRange(after[i].Fraction, 0, 1);
            double expected = after[i - 1].Fraction + advance - after[i].Steps;
            Assert.Equal(expected, after[i].Fraction, 9);
        }
    }

    [Fact]
    public void OneAfterResetUntilAStepRuns()
    {
        var pacer = new FramePacer();
        double t = 0;
        Run(pacer, 144, 300, vsync: true, ref t);
        pacer.Reset();
        Assert.Equal(1.0, pacer.TickFraction);
        var after = Run(pacer, 144, 6, vsync: true, ref t);
        int first = after.FindIndex(u => u.Steps > 0);
        Assert.True(first > 0);
        for (int i = 0; i < first; i++) Assert.Equal(1.0, after[i].Fraction);
        Assert.True(after[first].Fraction < 1);
    }

    [Fact]
    public void LockedAt120AfterResetStartsAtOne()
    {
        var pacer = new FramePacer();
        double t = 0;
        Run(pacer, 120, 300, vsync: true, ref t);
        pacer.Reset();
        var after = Run(pacer, 120, 4, vsync: true, ref t);
        Assert.Equal([(0, 1.0), (0, 1.0), (1, 0.5), (0, 1.0)], after);
    }

    [Fact]
    public void LongStepsAreSpreadOverTheirTicks()
    {
        // a step of 3 ticks at 60 Hz locked (tick fraction 1): a third, two thirds, all
        Assert.Equal(1 / 3.0, FramePacer.Spread(1, 0, 3), 12);
        Assert.Equal(2 / 3.0, FramePacer.Spread(1, 1, 3), 12);
        Assert.Equal(1.0, FramePacer.Spread(1, 2, 3), 12);
        // at 120 Hz locked a 2-tick step: 0.25, 0.5, 0.75, 1
        Assert.Equal([0.25, 0.5, 0.75, 1.0], new[] { FramePacer.Spread(0.5, 0, 2), FramePacer.Spread(1, 0, 2), FramePacer.Spread(0.5, 1, 2), FramePacer.Spread(1, 1, 2) });
        // a normal step is the tick's own fraction
        Assert.Equal(0.3, FramePacer.Spread(0.3, 0, 1));
    }
}
