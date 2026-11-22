using Axelay.Assets.Pack;

namespace Axelay.Convert.Tests;

/// <summary>
/// M7 step 1: the sound sets read back from the committed base pack (no ROM) against the sound-chip images of captures/sound-20261011
/// (log-sound.lua): every byte a captured load writes equals the image taken after it. Skips without the capture.
/// </summary>
public class SoundPackTests
{
    [SkippableTheory]
    [InlineData("$01:8000", 3)]   // the boot set
    [InlineData("$01:8171", 4)]   // the title
    [InlineData("$01:80FC", 5)]
    [InlineData("$01:80E1", 6)]
    [InlineData("$01:801B", 7)]   // stage 1
    public void SetFromThePackEqualsTheCapturedImage(string set, int image)
    {
        var captured = File.ReadAllBytes(TestFiles.Capture($"sound-20261011/sound-20261011-015431-{image}-spcram.bin"));
        var root = TestFiles.BasePack();
        var bank = Pack.Load(root).Sound();
        Assert.NotNull(bank);
        var memory = new byte[0x10000];
        var written = new bool[0x10000];
        bank.WriteSet(set, memory, written);
        int count = 0;
        for (int a = 0; a < 0x10000; a++)
            if (written[a])
            {
                count++;
                Assert.True(memory[a] == captured[a], $"{set}: ${a:X4} differs");
            }
        Assert.True(count >= 0x1900, $"{set} writes {count} bytes");
    }

    /// <summary>The boot set and the four later loads one after the other: the image after each equals the capture in every byte written so far,
    /// except $0200-$03FF from the third load on: the start of the driver, where 128-166 bytes in $0204-$03C2 change while it runs (Hypothesis:
    /// the driver keeps work variables there; no load writes them; docs/sound-findings.md section 1).</summary>
    [SkippableFact]
    public void LoadsInTurnKeepWhatEarlierSetsWrote()
    {
        var root = TestFiles.BasePack();
        var bank = Pack.Load(root).Sound()!;
        var memory = new byte[0x10000];
        var written = new bool[0x10000];
        foreach (var (set, image) in new[] { ("$01:8000", 3), ("$01:8171", 4), ("$01:80FC", 5), ("$01:80E1", 6), ("$01:801B", 7) })
        {
            var captured = File.ReadAllBytes(TestFiles.Capture($"sound-20261011/sound-20261011-015431-{image}-spcram.bin"));
            bank.WriteSet(set, memory, written);
            int differ = Enumerable.Range(0, 0x10000).Count(a => written[a] && memory[a] != captured[a] && (a < 0x0200 || a >= 0x0400));
            Assert.True(differ == 0, $"after {set}: {differ} written bytes differ from image {image}");
        }
    }
}
