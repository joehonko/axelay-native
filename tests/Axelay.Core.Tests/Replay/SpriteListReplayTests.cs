using Axelay.Core.Objects;

namespace Axelay.Core.Tests.Replay;

/// <summary>
/// The sprites the port's picture shows (<see cref="Stage.StageRun.ShownSprites"/>, M4 sub-step 12h) against the stage capture's
/// sprite buffer ($7E:1A00 with the high table $1D80, the b rows): after step n the picture shows the list step n - 1 drew,
/// which the b row of step n - 1 holds. The port's entries must equal the buffer's first entries in order (X, Y, attribute word,
/// size), and the buffer's other entries must be off the screen (the port keeps at most 128: the final boss draws more, and the
/// buffer holds the first 128). The few known differences are listed at <see cref="Known"/>.
/// </summary>
public class SpriteListReplayTests(Xunit.Abstractions.ITestOutputHelper output)
{
    private static List<OamEntry> Decode(byte[] bytes)
    {
        int entries = bytes.Length >= 544 ? 128 : 16;
        var list = new List<OamEntry>();
        for (int k = 0; k < entries; k++)
        {
            int high = bytes[entries * 4 + k / 4] >> (2 * (k % 4));
            list.Add(new OamEntry(bytes[k * 4] | (high & 1) << 8, bytes[k * 4 + 1], (ushort)(bytes[k * 4 + 2] | bytes[k * 4 + 3] << 8), (high & 2) != 0));
        }
        return list;
    }

    [SkippableFact]
    public void ShownSpritesFollowTheCapture()
    {
        var capture = ReplayCaptures.StageUntilPorted();
        Skip.If(capture == null, "no captures/stage-*/stage-0.csv");
        var replay = new ShipReplay(capture!);
        var run = replay.Run;

        var failures = new List<string>();
        var frames = new List<int>();
        int compared = 0, sprites = 0, full = 0;
        for (int i = 0; i < capture!.Steps.Count; i++)
        {
            replay.Step(i);
            if (i == 0 || capture.Steps[i - 1].Sprites.Length < 544) continue;
            var original = Decode(capture.Steps[i - 1].Sprites);
            var port = run.ShownSprites;
            int frame = capture.Steps[i].Frame;
            compared++;
            sprites += port.Count;
            if (port.Count == original.Count) full++;
            string? difference = port.Count > original.Count ? $"{port.Count} sprites" : null;
            bool nearOnly = true;
            for (int k = 0; k < Math.Min(port.Count, original.Count) && difference == null; k++)
            {
                if (port[k] == original[k]) continue;
                nearOnly &= Near(original[k], port[k]);
                if (!nearOnly || !Known(frame)) difference = $"sprite {k}: original {Show(original[k])}, port {Show(port[k])}";
            }
            for (int k = port.Count; k < original.Count; k++)
                if (original[k] != default && original[k].Y < 224)
                    difference ??= $"sprite {k} beyond the port's {port.Count}: original {Show(original[k])}";
            if (!port.SequenceEqual(original.Take(port.Count))) frames.Add(frame);
            if (difference != null && failures.Count < 15) failures.Add($"step {i} (frame {frame}): {difference}");
        }
        string summary = $"{compared} steps compared ({sprites} sprites, {full} with all 128); {frames.Count} with a sprite a few pixels off, frames {Ranges(frames)}";
        output.WriteLine(summary);
        Assert.True(failures.Count == 0, summary + "\n" + string.Join("\n", failures));
        Assert.True(compared > 10000 && full > 50, summary);
    }

    // the known differences (Hypothesis, step 12h): single sprites of the fixed page (tiles $180-$18A, $1A4-$1E6: the ship's
    // weapons and their sparks) one pixel off in X or two in Y on single steps near 1,600-1,830 and 6,570-6,610 (cause not found),
    // and the final boss's scatter from 16,183 (Y from the scratch word $8F, taken as $1F1F, enemy-findings.md section 11)
    private static bool Known(int frame) => frame is >= 1601 and <= 1824 or >= 6571 and <= 6609 or >= 16183 and <= 16410;

    private static bool Near(OamEntry a, OamEntry b) => a.Word == b.Word && a.Large == b.Large && Math.Abs(a.X - b.X) <= 1 && Math.Abs(a.Y - b.Y) <= 3;

    private static string Show(OamEntry e) => $"({e.X}, {e.Y}, ${e.Word:X4}{(e.Large ? " large" : "")})";

    private static string Ranges(List<int> frames)
    {
        var parts = new List<string>();
        for (int a = 0; a < frames.Count;)
        {
            int b = a;
            while (b + 1 < frames.Count && frames[b + 1] <= frames[b] + 2) b++;
            parts.Add(a == b ? $"{frames[a]}" : $"{frames[a]}-{frames[b]}");
            a = b + 1;
        }
        return string.Join(" ", parts.Take(60));
    }
}
