using Axelay.Core.Flow;
using Axelay.Core.Player;
using Axelay.Core.Sound;
using Axelay.Core.Tests.Replay;

namespace Axelay.Core.Tests;

/// <summary>
/// M7 step 3: the push rule of $00:9C0E (Core's <see cref="SoundQueue"/>; docs/sound-findings.md section 3) and mutation checks of the
/// sound replays: a changed request in the port is reported, in a stage replay and in a flow replay.
/// </summary>
public class SoundQueueTests
{
    private static SoundEvent P(int c) => new(SoundEventKind.Push, c);

    [Fact]
    public void ARepeatOfTheLastPushInTheSameStepIsDropped()
    {
        var q = new SoundQueue();
        q.BeginStep();
        q.Push(0x04); q.Push(0x04); q.Push(0x02); q.Push(0x04); q.Push(0x02); q.Push(0x02);
        Assert.Equal([P(4), P(2), P(4), P(2)], q.Events);
        Assert.Equal(6, q.Requested.Count);
        q.BeginStep();   // the NMI clears $4C: the same command goes out again in the next step
        q.Push(0x02);
        Assert.Equal([P(2)], q.Events);
    }

    [Fact]
    public void ZeroIsDroppedAndResetsAndLoadsKeepTheLastPush()
    {
        var q = new SoundQueue();
        q.BeginStep();
        q.Push(0);        // $4C is 0 after the clear: a 0 is never queued
        Assert.Empty(q.Events);
        q.Push(0x6D);
        q.Reset();        // $00:9BD2 leaves $4C
        q.Push(0x6D);
        q.Load(0x80E1);   // $00:80A8 leaves it too
        q.Push(0x6D);
        q.Push(0x55);
        Assert.Equal([P(0x6D), new SoundEvent(SoundEventKind.Reset, 0), new SoundEvent(SoundEventKind.Load, 0x80E1), P(0x55)], q.Events);
        Assert.Equal(0, q.StepsSinceReset);
    }

    /// <summary>Mutation: stage 1's replay with one extra command pushed by the port on one play step (before the collisions) reports
    /// exactly that step; the unmutated replay reports none (StageRunReplayTests).</summary>
    [SkippableFact]
    public void AnExtraPushInTheStageReplayIsReported()
    {
        var (loaded, reason) = ReplayCaptures.Get("stage");
        Skip.If(loaded == null, reason);
        var replay = new ShipReplay(loaded!);
        Skip.If(replay.Sounds == null, "no captures/pushes-*/stage-* sound capture");
        var run = replay.Run;
        var adopt = run.BeforeCollisions;
        int mutatedAt = -1, frame = 0;
        run.BeforeCollisions = () =>
        {
            adopt?.Invoke();
            if (mutatedAt < 0 && frame >= 6000) { run.Sound.Push(0x99); mutatedAt = frame; }
        };
        for (int i = 0; i < loaded!.Steps.Count; i++) { frame = loaded.Steps[i].Frame; replay.Step(i); }
        Assert.True(mutatedAt >= 0, "no play step at frame 6,000 or later");
        var m = Assert.Single(replay.Sounds!.Mismatches);
        Assert.Contains("push 99", m);
    }

    /// <summary>Mutation: the set-up screen replay with SOUND's other value: leaving pushes $72 where the original (SOUND on its second
    /// value) pushed $73, which the sound comparison reports.</summary>
    [SkippableFact]
    public void TheOtherSoundModeInTheSetupReplayIsReported()
    {
        var failures = FlowReplayTests.SetupWithSoundFlipped();
        Skip.If(failures == null, "no flow capture or sound capture of setup");
        Assert.True(failures!.Any(f => f.Contains("sound original [push 73, reset]") && f.Contains("port [push 72, reset]")), string.Join(" / ", failures!));
    }
}
