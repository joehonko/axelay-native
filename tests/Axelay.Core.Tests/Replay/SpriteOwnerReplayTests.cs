using Axelay.Core.Objects;
using Axelay.Core.Stage;

namespace Axelay.Core.Tests.Replay;

/// <summary>
/// The sprite owners (M16 step 2, decision 0008): over the stage replays, every step's <see cref="StageRun.ShownSprites"/> must
/// have one owner per entry (<see cref="StageRun.ShownSpriteOwners"/>), each set by a pool loop (none left unnamed) and no two
/// alike, and the entries themselves must be what they were before the owners existed: a fingerprint of every step's entries
/// (X, Y, attribute word, size, in order) equals the one measured on commit 9bbca41, the code just before the owners. A change
/// that alters the sprites on purpose (an accuracy fix) measures the fingerprint again and updates <see cref="Expected"/>.
/// Skips without the captures.
/// </summary>
public class SpriteOwnerReplayTests(Xunit.Abstractions.ITestOutputHelper output)
{
    // measured on 9bbca41 (before the owners), the same steps observed
    private static readonly Dictionary<string, ulong> Expected = new()
    {
        ["stage"] = 0x4F2008336E9B81A6, ["death"] = 0xAABB26980FFA479B, ["continue"] = 0x35EBF163E0C5B331,
        ["easy1"] = 0x1CB900BC41BB3D24, ["hard1"] = 0xD18EC84A4358391B, ["beyond1"] = 0x460AF226352609B3,
        ["stage2"] = 0xC7CAA07EB3D41F21, ["stage3"] = 0xB263921A4F87810B, ["stage4"] = 0xD4E3949053B9BB54,
        ["stage5"] = 0x6C9C336E0030CF69, ["stage6"] = 0x4FB2578DC2D2D86B,
    };

    private sealed class Observer
    {
        private ulong _hash = 14695981039346656037UL;
        public int Steps, Entries, CountMismatches, Unnamed, Duplicates;
        public string? FirstProblem;

        private void Mix(int value)
        {
            for (int b = 0; b < 4; b++, value >>= 8) { _hash ^= (byte)value; _hash *= 1099511628211UL; }
        }

        public ulong Fingerprint => _hash;

        public void Observe(StageRun run, int step)
        {
            var sprites = run.ShownSprites;
            Steps++;
            Entries += sprites.Count;
            Mix(sprites.Count);
            foreach (var e in sprites) { Mix(e.X); Mix(e.Y); Mix(e.Word); Mix(e.Large ? 1 : 0); }
#if !BASELINE
            var owners = run.ShownSpriteOwners;
            if (owners.Count != sprites.Count)
            {
                CountMismatches++;
                FirstProblem ??= $"step {step}: {sprites.Count} entries, {owners.Count} owners";
                return;
            }
            var seen = new HashSet<SpriteOwner>();
            foreach (var o in owners)
            {
                if (o.Pool == SpritePool.None) { Unnamed++; FirstProblem ??= $"step {step}: an entry without an owner"; }
                else if (!seen.Add(o)) { Duplicates++; FirstProblem ??= $"step {step}: owner {o} twice"; }
            }
#endif
        }
    }

    public static TheoryData<string> Replays => ["stage", "death", "continue", "easy1", "hard1", "beyond1", "stage2", "stage3", "stage4", "stage5", "stage6"];

    [SkippableTheory]
    [MemberData(nameof(Replays))]
    public void OwnersMatchTheShownSpritesAndTheEntriesAreUnchanged(string which)
    {
        var o = new Observer();
        StageRun run;
        if (which.StartsWith("stage") && which.Length == 6)
        {
            Skip.If(which switch
            {
                "stage2" => ShipCapture.Stage2(), "stage3" => ShipCapture.Stage3(), "stage4" => ShipCapture.Stage4(),
                "stage5" => ShipCapture.Stage5(), _ => ShipCapture.Stage6(),
            } == null, $"no {which} capture");
            Action<ShipReplay, int> observe = (replay, step) => { if (step > 1) o.Observe(replay.Run, step - 1); };
            var replay = which switch
            {
                "stage2" => Stage2StageRunReplayTests.Replay(observe).Replay,
                "stage3" => Stage3StageRunReplayTests.Replay(observe).Replay,
                "stage4" => Stage4StageRunReplayTests.Replay(observe).Replay,
                "stage5" => Stage5StageRunReplayTests.Replay(observe).Replay,
                _ => Stage6StageRunReplayTests.Replay(observe).Replay,
            };
            run = replay.Run;
        }
        else
        {
            var (capture, reason) = ReplayCaptures.Get(which);
            Skip.If(capture == null, reason);
            var replay = new ShipReplay(capture!);
            run = replay.Run;
            for (int i = 0; i < capture!.Steps.Count; i++)
            {
                replay.Step(i);
                o.Observe(run, i);
            }
        }
        output.WriteLine($"{which}: {o.Steps} steps, {o.Entries} entries, fingerprint {o.Fingerprint:X16}");
        Assert.True(o.Steps > 1000 && o.Entries > 10000, $"only {o.Steps} steps, {o.Entries} entries");
#if !BASELINE
        Assert.True(o.CountMismatches == 0 && o.Unnamed == 0 && o.Duplicates == 0,
            $"{o.CountMismatches} count mismatches, {o.Unnamed} unnamed, {o.Duplicates} duplicates; first: {o.FirstProblem}");
        Assert.True(Expected.TryGetValue(which, out ulong expected), $"no fingerprint measured for {which} (got {o.Fingerprint:X16})");
        Assert.Equal(expected.ToString("X16"), o.Fingerprint.ToString("X16"));
#endif
    }
}
