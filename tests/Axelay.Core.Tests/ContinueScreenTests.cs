using Axelay.Core.Flow;
using Axelay.Core.Player;
using Axelay.Core.Stage;
using Axelay.Core.Tests.Replay;

namespace Axelay.Core.Tests;

/// <summary>The continue screen (M6 step 4, <see cref="ContinueScreen"/>) against the gameover run (captures/flow-20261116/gameover).</summary>
public class ContinueScreenTests
{
    /// <summary>The flow from the run's first step in mode 7 sub-state 4 (its s row) through the countdown: the sparks equal the dump's
    /// sprite buffer at 17,700 as built by the step of the frame before (the interrupt sends the buffer a frame later).</summary>
    [SkippableFact]
    public void SparksEqualTheDump()
    {
        var dir = Path.Combine(ShipCapture.RepoRoot(), "captures", "flow-20261116", "gameover");
        Skip.IfNot(File.Exists(Path.Combine(dir, "dump-17700-oam.bin")) || File.Exists(Path.Combine(dir, "..", "dumps", "gameover", "dump-17700-oam.bin")),
            "the gameover run is not here");
        var oam = File.ReadAllBytes(Path.Combine(dir, "..", "dumps", "gameover", "dump-17700-oam.bin"));
        var rows = File.ReadLines(Path.Combine(dir, "flow.csv")).Where(l => l.StartsWith("s,")).Select(l => l.Split(',')).ToList();
        int Hex(string[] r, int i) => Convert.ToInt32(r[i], 16);
        var first = rows.First(r => Hex(r, 3) == 7 && Hex(r, 4) == 4);
        var flow = new GameFlow(_ => throw new InvalidOperationException(), FlowReplayTests.WeaponTables(), FlowReplayTests.ContinueTables(),
            at: new FlowState(FlowMode.Continue, 4, (ushort)Hex(first, 2), (ushort)Hex(first, 5), (ushort)Hex(first, 6), (ushort)Hex(first, 11),
                (ushort)Hex(first, 12), (ushort)Hex(first, 13)), progress: new GameProgress(Hex(first, 9)));
        foreach (var r in rows.Where(r => int.Parse(r[1]) >= int.Parse(first[1]) && int.Parse(r[1]) < 17700)) flow.Step(Pad.None);
        var sprites = flow.ContinueScreen.Sprites;
        Assert.NotEmpty(sprites);
        for (int k = 0; k < 128; k++)
        {
            int high = oam[512 + k / 4] >> (2 * (k % 4)) & 3;
            if (k < sprites.Count)
                Assert.Equal((oam[4 * k] | (high & 1) << 8, oam[4 * k + 1], oam[4 * k + 2] | oam[4 * k + 3] << 8, (high & 2) != 0),
                    (sprites[k].X, sprites[k].Y, (int)sprites[k].Word, sprites[k].Large));
            else Assert.True(oam[4 * k + 1] is 0xF0 or 0xE0, $"sprite {k} is shown in the dump");
        }
    }

    /// <summary>The frames the original takes from the game over to the countdown: 327 in the gameover run (17,250 to 17,577) and the
    /// death capture: the white fades two frames a step, the set-up 26 (<see cref="GameFlow.StepFrames"/>).</summary>
    [SkippableFact]
    public void TheWayToTheCountdownTakesTheOriginalsFrames()
    {
        Skip.IfNot(File.Exists(Path.Combine(ShipCapture.RepoRoot(), "assets", "base", "screens", "continue", "countdown.json")));
        var flow = new GameFlow(_ => throw new InvalidOperationException(), FlowReplayTests.WeaponTables(), FlowReplayTests.ContinueTables(),
            at: new FlowState(FlowMode.Continue, 0, 0, 0, 0), progress: new GameProgress(3));
        int frames = 0;
        while (flow.Sub != 8) { flow.Step(Pad.None); frames += flow.StepFrames; }
        Assert.Equal(17577 - 17250, frames);
    }

    /// <summary>Game over without continues (M9 step 2): the gameover run with the continues poked to 0 at the screen's start
    /// (<c>log-flow.lua</c> <c>AXELAY_NOCONT=1</c>, <c>captures/flow-20261121/nocont</c>): the same 327 frames to sub-state 8, then
    /// mode 0 at 17,776 (526 frames from 17,250).</summary>
    [SkippableFact]
    public void GameOverWithoutContinuesTakesTheOriginalsFrames()
    {
        Skip.IfNot(File.Exists(Path.Combine(ShipCapture.RepoRoot(), "assets", "base", "screens", "continue", "countdown.json")));
        var flow = new GameFlow(_ => throw new InvalidOperationException(), FlowReplayTests.WeaponTables(), FlowReplayTests.ContinueTables(),
            at: new FlowState(FlowMode.Continue, 0, 0, 0, 0), progress: new GameProgress(1));   // 7/2 takes the last one
        int frames = 0;
        while (flow.Mode == FlowMode.Continue && frames < 5000) { flow.Step(Pad.None); frames += flow.StepFrames; }
        Assert.Equal(FlowMode.Logo, flow.Mode);
        Assert.Equal(17776 - 17250 + 1, frames);   // the last step's 9 frames counted whole: the mode word changes 8 frames in (the countdown run: 649 = 641 + 8)
    }

    /// <summary>A second continue screen starts without the first one's ring colours and sparks (the user saw them for one frame at
    /// 7/4 after a second continue).</summary>
    [SkippableFact]
    public void ASecondContinueScreenStartsClean()
    {
        Skip.IfNot(File.Exists(Path.Combine(ShipCapture.RepoRoot(), "assets", "base", "screens", "continue", "countdown.json")));
        var screen = new ContinueScreen(FlowReplayTests.ContinueTables());
        screen.SetUp(2, 0, 0);
        for (int i = 0; i < 200; i++) { screen.StepSparks(true, i % 0x4D); screen.Spark((ushort)(i % 6)); }
        Assert.True(screen.View(15).RingRow >= 0);
        screen.Hide();
        var view = screen.View(15);
        Assert.Equal(-1, view.RingRow);
        Assert.Empty(view.Sprites);
    }
}
