using Axelay.Core.Objects;
using Axelay.Core.Stage;

namespace Axelay.Core.Tests.Replay;

/// <summary>
/// The enemies against the stage capture (tools/mesen/log-stage.lua, M4): after every logic step, every record of pools A
/// ($12B8) and B ($15B8) whose type is ported (all 24 bytes; not on the step it was taken over from the capture), the
/// score, hi score and extend threshold (except on steps where a not-ported enemy ran), and the rank with its timer.
/// Stand-ins (<see cref="ShipReplay"/>): records of not-ported types and records created by not-ported code come from the
/// capture. The replay covers what the M3 replays cover (<see cref="ReplayCaptures.StageUntilPorted"/>). Skips without it.
/// </summary>
public class EnemyReplayTests(Xunit.Abstractions.ITestOutputHelper output)
{
    [SkippableTheory]
    [InlineData("stage")]
    [InlineData("easy1")]
    [InlineData("hard1")]
    [InlineData("beyond1")]
    [InlineData("death")]
    [InlineData("continue")]
    public void EnemiesFollowTheCapture(string which)
    {
        var (capture, reason) = ReplayCaptures.Get(which);
        Skip.If(capture == null, reason);
        var replay = new ShipReplay(capture!);
        var run = replay.Run;

        var failures = new List<string>();
        var compared = new SortedDictionary<int, int>();
        int scoreCompared = 0, rankCompared = 0, particlesCompared = 0, multiplierDifferences = 0, globalsCompared = 0;
        var bombsFromRaces = new List<int>();
        for (int i = 0; i < capture!.Steps.Count; i++)
        {
            var s = capture.Steps[i];
            var adoptedBefore = replay.Adopted.ToHashSet();
            replay.Step(i);
            if (run.Mode != StageMode.Play || run.Paused) continue;

            int racesBefore = multiplierDifferences;
            // pool B first: a bomb (pool A $10) a raced segment drops this step is known by then
            foreach (var (pool, isA) in new[] { (run.Enemies.PoolB, false), (run.Enemies.PoolA, true) })
                for (int slot = 0; slot < pool.Count; slot++)
                {
                    if (replay.Adopted.Contains((isA, slot))) continue;
                    var r = pool.Slots[slot];
                    bool live = s.Objects.TryGetValue(ShipReplay.RowIndex(pool, slot), out var original);
                    int type = live ? original![0] | original[1] << 8 : r.Kind;
                    int state = live ? original![0x0F] : r.A >> 8;
                    if (!run.Enemies.IsPorted(pool, type, state)) continue;
                    compared[type] = compared.GetValueOrDefault(type) + 1;
                    var mine = r.ToBytes();
                    if (!live && !r.IsFree && failures.Count < 15)
                        failures.Add($"step {i} (frame {s.Frame}) {(isA ? "A" : "B")}{slot}: free in the original, port {Convert.ToHexString(mine)}");
                    else if (live && !mine.AsSpan().SequenceEqual(original) && SegmentMultiplierDifference(mine, original!))
                    {
                        // type $87 segments: on some steps the line-36 interrupt writes BG1's scroll ($210D) between the two halves of
                        // $211B in $03:B1ED; they share a write latch, so the multiplicand's low byte becomes the scroll's high byte (0-2).
                        // Decided by CPU timing, not reproduced (roadmap "Gameplay changes"); the position is recomputed from the head each
                        // step, so the original's is taken over
                        multiplierDifferences++;
                        r.FromBytes(original!);
                    }
                    else if (live && isA && multiplierDifferences > racesBefore && !mine.AsSpan().SequenceEqual(original) && BombFromRacedSegment(mine, original!))
                    {
                        // a bomb ($03:D3DB) a segment dropped in a step whose position the race below moved: it starts from that position
                        bombsFromRaces.Add(s.Frame);
                        r.FromBytes(original!);
                    }
                    else if (live && !mine.AsSpan().SequenceEqual(original) && failures.Count < 15)
                        failures.Add($"step {i} (frame {s.Frame}) {(isA ? "A" : "B")}{slot}{(adoptedBefore.Contains((isA, slot)) ? " (adopted the step before)" : "")}:\n" +
                                     $"  original {Convert.ToHexString(original!)}\n  port     {Convert.ToHexString(mine)}");
                }

            if (s.Effects.Length >= 250)
            {
                var mine = run.Effects.ToBytes();
                particlesCompared++;
                if (!mine.AsSpan().SequenceEqual(s.Effects.AsSpan(0, 250)) && failures.Count < 15)
                    failures.Add($"step {i} (frame {s.Frame}): particles\n  original {Convert.ToHexString(s.Effects, 0, 250)}\n  port     {Convert.ToHexString(mine)}");
            }

            if (s.HasStageRow && s.Word(0x62) != run.EnemyTileFrame && failures.Count < 15)
                failures.Add($"step {i} (frame {s.Frame}): enemy tile cycle original {s.Word(0x62)}, port {run.EnemyTileFrame}");

            // what enemy code writes outside the records (the mid-boss takes over the scroll): section mode, BG1/BG2 positions,
            // $0602, the palette request, $76
            if (s.HasStageRow)
            {
                globalsCompared++;
                var expectGlobals = (s.Word(0x0600), s.Word(0x1E20), s.Word(0x1E22), s.Word(0x1E26), s.Word(0x0602), s.Word(0xD2), s.Word(0x76));
                var gotGlobals = ((ushort)run.SectionMode, run.HScroll.Pixels, run.Scroll.Bg1.Position, run.Scroll.Bg2.Position, run.HScroll.Quarter,
                    (ushort)run.Script.PaletteRequest, run.Offsets.LastPosition);
                if (expectGlobals != gotGlobals && failures.Count < 15)
                    failures.Add($"step {i} (frame {s.Frame}): $0600 $1E20 $1E22 $1E26 $0602 $D2 $76 original {expectGlobals}, port {gotGlobals}");
            }

            var expectRank =(s.Word(0x0374), s.Word(0x0376));
            var gotRank = ((ushort)run.Rank.Value, (ushort)run.Rank.Timer);
            rankCompared++;
            if (expectRank != gotRank && failures.Count < 15) failures.Add($"step {i} (frame {s.Frame}): rank/timer original {expectRank}, port {gotRank}");

            var expectScore = (ShipReplay.CapturedScore(s), ShipReplay.CapturedHiScore(s), ShipReplay.CapturedExtend(s));
            var gotScore = (run.Score.Value, run.Score.HiScore, run.Score.NextExtend);
            scoreCompared++;
            if (expectScore != gotScore && failures.Count < 15)
                failures.Add($"step {i} (frame {s.Frame}): score/hi/extend original {expectScore.Item1:X6} {expectScore.Item2:X6} {expectScore.Item3:X6}, " +
                             $"port {gotScore.Item1:X6} {gotScore.Item2:X6} {gotScore.Item3:X6}");
        }
        string summary = $"compared by type: {string.Join(", ", compared.Select(c => $"{c.Key:X2}: {c.Value}"))}; stand-ins {replay.StandIns} ({string.Join(" ", replay.StandInTypes.Select(t => $"{t.Key}: {t.Value}"))}), " +
                         $"adoptions {replay.Adoptions}, $87 multiplier differences {multiplierDifferences} (bombs dropped in them: {string.Join(" ", bombsFromRaces)}), particles taken {replay.ParticleAdoptions}, score taken {replay.ScoreAdoptions} times; missing definitions: " +
                         string.Join(" ", run.Sprites.Definitions.Missing.Select(d => $"${d:X4}"));
        output.WriteLine(summary);
        output.WriteLine("adoptions: " + string.Join("; ", replay.AdoptionLog));
        // the random state before the ship: what the port's ported code drew must match (steps after not-ported code are excused)
        output.WriteLine($"random state before the ship: {replay.ShipRandomMismatches.Count} mismatches, {replay.ShipRandomExcused} excused");
        failures.AddRange(replay.ShipRandomMismatches.Take(15).Select(m => "random state before the ship, " + m));
        failures.AddRange(replay.SpawnMisses.Select(m => "spawn: " + m));
        failures.AddRange(replay.UnexplainedAdoptions.Take(15).Select(m => "adopted: " + m));
        Assert.True(failures.Count == 0, $"{failures.Count}+ mismatches over {capture.Steps.Count} steps ({summary}):\n" + string.Join("\n", failures));
        Assert.True(compared.Values.Sum() > 1000, summary);
        int least = which == "death" ? 2000 : which == "continue" ? 1500 : 5000;
        Assert.True(rankCompared > least && scoreCompared > least && globalsCompared > least, summary);
        Assert.True(multiplierDifferences <= compared.GetValueOrDefault(0x87) / 10, $"{multiplierDifferences} type $87 segment differences: {summary}");
    }

    // a bomb (pool A type $10) whose bytes differ only in X and Y, each by less than $80
    private static bool BombFromRacedSegment(byte[] mine, byte[] original) =>
        original[0] == 0x10 && original[1] == 0 && NearPosition(mine, original);

    private static bool NearPosition(byte[] mine, byte[] original)
    {
        for (int k = 0; k < 24; k++) if (k is < 6 or > 9 && mine[k] != original[k]) return false;
        int W(byte[] b, int o) => b[o] | b[o + 1] << 8;
        return Math.Abs((short)(W(mine, 6) - W(original, 6))) < 0x80 && Math.Abs((short)(W(mine, 8) - W(original, 8))) < 0x80;
    }

    // a type $87 segment (+0E bit 7) whose bytes differ only in X and Y, each by less than $80 (the multiplier race below)
    private static bool SegmentMultiplierDifference(byte[] mine, byte[] original)
    {
        if (original[0] != 0x87 || (original[0x0E] & 0x80) == 0) return false;
        for (int k = 0; k < 24; k++) if (k is < 6 or > 9 && mine[k] != original[k]) return false;
        int W(byte[] b, int o) => b[o] | b[o + 1] << 8;
        return Math.Abs((short)(W(mine, 6) - W(original, 6))) < 0x80 && Math.Abs((short)(W(mine, 8) - W(original, 8))) < 0x80;
    }
}
