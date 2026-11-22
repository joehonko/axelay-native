using Axelay.Core.Player;

namespace Axelay.Core.Tests.Replay;

/// <summary>
/// Replay tests against a Mesen2 capture (tools/mesen/log-player.lua). Set AXELAY_CAPTURE_PLAYER to the capture CSV;
/// without it the tests are skipped (never silently passed).
/// </summary>
public class ShipReplayTests
{
    private static IReadOnlyList<CaptureFrame> LoadOrSkip()
    {
        var file = Capture.FindFile();
        Skip.If(file is null, $"capture not available (set {Capture.EnvironmentVariable})");
        return Capture.Load(file!);
    }

    [SkippableFact]
    public void FrameCounter_NeverSkipsAndAdvancesAtMostOnePerVideoFrame()
    {
        var frames = LoadOrSkip();
        int advancing = 0, standing = 0;
        for (int i = 1; i < frames.Count; i++)
        {
            if (frames[i].Segment != frames[i - 1].Segment) continue;
            int delta = (ushort)(frames[i].Counter - frames[i - 1].Counter);
            Assert.InRange(delta, 0, 1);
            if (delta == 1) advancing++; else standing++;
        }
        Assert.True(advancing > 500, $"only {advancing} advancing frames in the capture");
        // frames where the counter stands still (the game did not complete a logic step) exist: replays must follow the counter
        Assert.True(standing > 0);
    }

    [SkippableFact]
    public void ShipPosition_FollowsTheMovementRulesInNormalFlight()
    {
        var frames = LoadOrSkip();
        int steps = 0;
        for (int i = 1; i < frames.Count; i++)
        {
            var before = frames[i - 1];
            var after = frames[i];
            if (after.Segment != before.Segment) continue;
            if ((ushort)(after.Counter - before.Counter) != 1) continue;     // not a logic step
            if (before.ShipState != 0 || after.ShipState != 0) continue;     // entering or reacting to a hit: other code
            if (after.ShipY < ShipMovement.MinY || after.ShipY >= ShipMovement.MaxY) continue;

            var directions = (Directions)((after.Joy >> 8) & 0xF);
            var expected = ShipMovement.Step(new ShipPosition(before.ShipX, before.ShipY), directions);

            Assert.True(expected.X == after.ShipX && expected.Y == after.ShipY,
                $"frame {after.Frame}: buttons {directions}, X {before.ShipX:X4}->{after.ShipX:X4} (expected {expected.X:X4}), " +
                $"Y {before.ShipY:X4}->{after.ShipY:X4} (expected {expected.Y:X4})");
            steps++;
        }
        Assert.True(steps > 500, $"only {steps} logic steps were compared");
    }
}
