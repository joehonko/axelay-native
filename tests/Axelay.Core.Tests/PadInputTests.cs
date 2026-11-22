using Axelay.Core.Player;

namespace Axelay.Core.Tests;

/// <summary>The input word rules of $02:B8DC (docs/ship-findings.md section 3), without a capture.</summary>
public class PadInputTests
{
    [Fact]
    public void DirectionsCountWhileHeldButtonsOnlyWhenNew()
    {
        var input = new PadInput();
        input.Step(Pad.Up | Pad.R);
        Assert.Equal(Pad.Up | Pad.R, input.Word);
        input.Step(Pad.Up | Pad.R);
        Assert.Equal(Pad.Up, input.Word);
        input.Step(Pad.Up);
        input.Step(Pad.Up | Pad.R);
        Assert.Equal(Pad.Up | Pad.R, input.Word);
    }

    [Fact]
    public void HeldFireRepeatsEverySevenStepsWithSettingTwo()
    {
        var input = new PadInput(rapidFire: 2);
        input.Step(Pad.None);   // counter 0 -> underflow -> 6, as at the start of play in the capture
        var fired = new List<int>();
        for (int step = 1; step <= 30; step++)
        {
            input.Step(Pad.B);
            if (input.Has(Pad.B)) fired.Add(step);
        }
        Assert.Equal([1, 7, 14, 21, 28], fired);
    }

    [Fact]
    public void HeldNextWeaponDoesNotRepeat()
    {
        var input = new PadInput();
        int count = 0;
        for (int step = 0; step < 50; step++)
        {
            input.Step(Pad.R);
            if (input.Has(Pad.R)) count++;
        }
        Assert.Equal(1, count);
    }
}
