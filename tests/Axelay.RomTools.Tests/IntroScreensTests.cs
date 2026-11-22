namespace Axelay.RomTools.Tests;

/// <summary>The intro's scenes (M6 step 7, RomTools IntroScreens) against the dumps of captures/intro-20261117/poweron (log-flow.lua
/// AXELAY_DUMP_AT; docs/flow-findings.md section 9).</summary>
public class IntroScreensTests
{
    [SkippableFact]
    public void SetUpsLoadTheBlocksReadInTheDisassembly()
    {
        var rom = TestFiles.Rom();
        var blocks = IntroScreens.Scenes.Select(s => LoadRoutines.Parse(rom, s.Start, s.End).OfType<LoadRoutines.Decompress>()
            .Select(d => d.SourceBank << 16 | d.Source).ToArray()).ToArray();
        Assert.Equal([0x1CDA16, 0x08C808, 0x13C76D], blocks[0]);
        Assert.Equal([0x0889D9, 0x09F0C6, 0x09EAA4], blocks[1]);
        Assert.Equal([0x099B2D, 0x09B32C, 0x09DA6E, 0x0A8640], blocks[2]);
        Assert.Equal([0x07AAE1, 0x13DD8C, 0x09E27D, 0x09E4F3, 0x1CDE2B, 0x1CDF0E], blocks[3]);
        Assert.Equal([0x09C6BD, 0x09D75F, 0x0A8A33, 0x0A8A5B], blocks[4]);
        Assert.Equal([0x0AAB9D, 0x09F80D, 0x1CE037, 0x07E330, 0x088000, 0x0A8BC2, 0x09EEC3], blocks[5]);
        Assert.Empty(blocks[6]);
    }

    /// <summary>Every video-memory byte the replayed set-ups know (all but the stale $7F:BD00-$BFFF tails) equals the dumps of each scene,
    /// the mode 7 map built by $05:904C and its pixels included; the bytes left unknown are 762 per tail.</summary>
    [SkippableFact]
    public void VideoMemoryEqualsTheDumps()
    {
        var rom = TestFiles.Rom();
        string first = TestFiles.Capture($"intro-20261117/poweron/dump-{IntroScreens.Scenes[0].DumpFrames[0]}-vram.bin");
        Skip.IfNot(File.Exists(first), "no captures/intro-20261117/poweron dumps (M6 step 7, captures/intro-20261117/run.sh)");
        var memory = IntroScreens.StartMemory(rom);
        foreach (var scene in IntroScreens.Scenes)
        {
            IntroScreens.SetUp(rom, scene, memory);
            foreach (int frame in scene.DumpFrames)
            {
                var vram = File.ReadAllBytes(TestFiles.Capture($"intro-20261117/poweron/dump-{frame}-vram.bin"));
                var bad = Enumerable.Range(0, 0x10000).Where(i => memory.VramWritten[i] && memory.Vram[i] != vram[i]).ToList();
                Assert.True(bad.Count == 0, $"{scene.Name} at {frame}: {bad.Count} bytes differ, first at VRAM byte ${(bad.Count > 0 ? bad[0] : 0):X4}");
                Assert.True(memory.VramWritten.Count(k => !k) <= 3 * 762, $"{scene.Name}: {memory.VramWritten.Count(k => !k)} unknown bytes");
            }
        }
    }
}
