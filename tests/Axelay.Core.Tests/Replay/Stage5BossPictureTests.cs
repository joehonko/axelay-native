using Axelay.Core.Objects;

namespace Axelay.Core.Tests.Replay;

/// <summary>
/// Stage 5's boss body picture (M5 step 12ac2, docs/stage5-findings.md section 16): the pack's pose tables (<c>boss5PoseA0-13</c>, the blocks
/// $05:C0AC writes from the table $01:F81D, and <c>boss5PoseB0-6</c> of $05:C218 from $01:F88D, built by the converter from work RAM) against the
/// capture's video-memory dumps: at every dump during the fight, BG1's tilemap (words $0000-$07FF, 32 x 64) holds some pose A row and some pose B
/// row whole. Skips without the capture.
/// </summary>
public class Stage5BossPictureTests
{
    private static string Captures() => Path.Combine(ShipCapture.RepoRoot(), "captures", "stage5-20261108");

    [SkippableTheory]
    [InlineData(93600)]
    [InlineData(94200)]
    [InlineData(94800)]
    [InlineData(95400)]
    [InlineData(96000)]
    public void TheCapturesTilemapHoldsAWholePoseOfEachSet(int frame)
    {
        string dump = Path.Combine(Captures(), $"vram-{frame}.bin");
        Skip.IfNot(File.Exists(dump), "no captures/stage5-20261108/vram-<frame>.bin");
        var vram = File.ReadAllBytes(dump);
        var data = Stage1Pack.Enemies();
        int Word(int word) => vram[2 * word] | vram[2 * word + 1] << 8;
        bool Holds(IReadOnlyList<int> pairs)
        {
            for (int i = 0; i < pairs.Count; i += 2) if (Word(pairs[i]) != pairs[i + 1]) return false;
            return true;
        }
        var a = Enumerable.Range(0, 14).Where(row => Holds(data.Table($"boss5PoseA{row}"))).ToList();
        var b = Enumerable.Range(0, 7).Where(row => Holds(data.Table($"boss5PoseB{row}"))).ToList();
        Assert.True(a.Count > 0, $"frame {frame}: no pose A row is whole in the tilemap");
        Assert.True(b.Count > 0, $"frame {frame}: no pose B row is whole in the tilemap");
    }

    [SkippableFact]
    public void ThePoseTablesHaveTheRowsOfTheOriginalsTables()
    {
        var data = Stage1Pack.Enemies();
        for (int row = 0; row < 14; row++) Assert.Equal(2 * (4 * 8 + 4 * 8 + 2 * 8 + 2 * 7), data.Table($"boss5PoseA{row}").Count);   // 12 rows of 8 words, the last two of 7
        for (int row = 0; row < 7; row++) Assert.Equal(2 * (2 + 2 + 8 + 4 * 8 + 4 * 8), data.Table($"boss5PoseB{row}").Count);
        Assert.Equal(32, data.Table("boss5PoseIndex").Count);
    }
}
