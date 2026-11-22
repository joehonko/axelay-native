using Axelay.Core.Flow;
using Axelay.Core.Objects;
using Axelay.Core.Player;
using Axelay.Core.Tests.Replay;

namespace Axelay.Core.Tests;

/// <summary>The weapon select's selection (M6 step 4, <see cref="WeaponSelectScreen"/>; docs/flow-findings.md section 7).</summary>
public class WeaponSelectScreenTests
{
    private static readonly ButtonMap Map = new();

    private static WeaponSelectScreen Screen(int stage)
    {
        var s = new WeaponSelectScreen(FlowReplayTests.WeaponTables());
        s.SetUp(stage);
        return s;
    }

    /// <summary>The dump at 1,500 (captures/flow-20261116/dumps/start: slot I, no press yet): the sprite buffer (rings, then the cursor's frame)
    /// and the slot labels' colours (slot I pulsing in entries 119-120 with the clock of the step before the dump's $D6 = $044A).</summary>
    [SkippableFact]
    public void SpritesAndColoursEqualTheDump()
    {
        var dir = Path.Combine(ShipCapture.RepoRoot(), "captures", "flow-20261116", "dumps", "start");
        Skip.IfNot(File.Exists(Path.Combine(dir, "dump-1500-oam.bin")), "the flow dumps are not here");
        var oam = File.ReadAllBytes(Path.Combine(dir, "dump-1500-oam.bin"));
        var cgram = File.ReadAllBytes(Path.Combine(dir, "dump-1500-cgram.bin"));
        var screen = Screen(0);
        screen.Step(Pad.None, 0x0448, Map);
        Assert.Equal(0xBF20, screen.GlowKey);   // set on the first step from no presses (as the dump's $0E12)
        screen.Step(Pad.None, 0x0449, Map);   // the dump's palette is the buffer of the step before its $D6 ($044A): the interrupt uploads it a frame later
        var view = screen.View(11);
        Assert.Equal(16, view.Sprites.Count);
        for (int k = 0; k < 128; k++)
        {
            int high = oam[512 + k / 4] >> (2 * (k % 4)) & 3;
            if (k < view.Sprites.Count)
            {
                var s = view.Sprites[k];
                Assert.Equal((oam[4 * k] | (high & 1) << 8, oam[4 * k + 1], oam[4 * k + 2] | oam[4 * k + 3] << 8, (high & 2) != 0),
                    (s.X, s.Y, (int)s.Word, s.Large));
            }
            else Assert.Equal(0xF0, oam[4 * k + 1]);   // hidden
        }
        for (int c = 117; c <= 122; c++) Assert.Equal(cgram[2 * c] | cgram[2 * c + 1] << 8, view.Colours[c]);
    }

    [SkippableFact]
    public void CursorWrapsConfirmWritesAndBackClears()
    {
        Skip.IfNot(File.Exists(Path.Combine(ShipCapture.RepoRoot(), "assets", "base", "screens", "weapon", "selection.json")));
        var s = Screen(5);   // stage 6: [2, 11, 5], [3, 10], [7, 6, 9]
        s.Step(Pad.None, 1, Map);
        Assert.True(s.View(0).Lit[0]);
        s.Step(Pad.Left, 2, Map);                     // wraps to the last option; the old picture goes dark at once
        Assert.Equal(2, s.Cursor);
        Assert.False(s.View(0).Lit[0]);
        Assert.False(s.View(0).Lit[2]);               // the new one lights on the next step
        Assert.Equal(2, s.View(0).Names[0]);          // the name drawn before the move
        s.Step(Pad.None, 3, Map);
        Assert.True(s.View(0).Lit[2]);
        Assert.Equal(5, s.View(0).Names[0]);
        Assert.Equal(1, s.View(0).Label);             // WIND LASER: GROUND
        s.Step(Pad.Right, 4, Map);                    // wraps to the first
        Assert.Equal(0, s.Cursor);
        s.Step(Pad.Right, 5, Map);
        s.Step(Pad.B, 6, Map);                        // fire confirms NEEDLE CRACKER
        Assert.Equal([11, 0, 0], s.Chosen);
        Assert.Equal(1, s.Slot);
        Assert.True(s.View(0).Confirmed[0]);
        s.Step(Pad.Right, 7, Map);                    // slot II to ROUND VULCAN's neighbour
        s.Step(Pad.Y, 8, Map);                        // back: slot II's name cleared, slot I reopened and cleared
        Assert.Equal(0, s.Slot);
        Assert.Equal(1, s.Cursor);                    // slot I's cursor as left
        Assert.Equal([0, 0, 0], s.Chosen);
        Assert.Equal(0, s.View(0).Names[1]);
        s.Step(Pad.Y, 9, Map);                        // back in slot I: nothing
        Assert.Equal(0, s.Slot);
        foreach (var p in new[] { Pad.Start, Pad.A, Pad.B })
        {
            s.Step(Pad.None, 10, Map);
            Assert.False(s.Step(p, 11, Map));
        }
        Assert.Equal([11, 10, 7], s.Chosen);
        Assert.True(s.Step(Pad.None, 12, Map));       // the step after the third confirm ends it
        Assert.Equal([11, 10, 7, 0, 0], s.Loadout([2, 3, 7, 0, 0]));
        Assert.Equal(12 + 3 * 4, s.View(0).Sprites.Count); // rings and the three chosen frames, no cursor
    }
}
