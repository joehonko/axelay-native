namespace Axelay.RomTools.Tests;

/// <summary>The ending's scenes (M6 step 8, RomTools EndingScreens) against the dumps of captures/ending-20261117/normal (log-flow.lua
/// AXELAY_DUMP_AT; docs/flow-findings.md section 10).</summary>
public class EndingScreensTests
{
    [SkippableFact]
    public void SetUpsLoadTheBlocksReadInTheDisassembly()
    {
        var rom = TestFiles.Rom();
        var blocks = EndingScreens.Scenes.Select(s => LoadRoutines.Parse(rom, s.Start, s.End).OfType<LoadRoutines.Decompress>()
            .Select(d => d.SourceBank << 16 | d.Source).ToArray()).ToArray();
        Assert.Equal([0x07A37D, 0x0A8AA3, 0x09D795], blocks[0]);
        Assert.Equal([0x0AAB9D, 0x1CDA16, 0x09FA6B], blocks[1]);
        Assert.Equal([0x0EA206], blocks[2]);
        Assert.Equal([0x0A8AD4, 0x0A8000, 0x08C808, 0x08E2B2, 0x098000, 0x079F40, 0x09E6D7], blocks[3]);
    }

    /// <summary>Every video-memory byte the replayed set-ups write equals the dumps of each scene, except what the logic writes later: the
    /// pilot's text (BG1 map words) and the ship's animated map rows (the mode 7 map bytes of the four patches).</summary>
    [SkippableFact]
    public void VideoMemoryEqualsTheDumps()
    {
        var rom = TestFiles.Rom();
        string first = TestFiles.Capture($"ending-20261117/normal/dump-{EndingScreens.Scenes[0].DumpFrames[0]}-vram.bin");
        Skip.IfNot(File.Exists(first), "no captures/ending-20261117/normal dumps (M6 step 8, captures/ending-20261117/run.sh)");
        var memory = new LoadedMemory();
        var logic = new HashSet<int>();
        foreach (var scene in EndingScreens.Scenes)
        {
            EndingScreens.SetUp(rom, scene, memory);
            if (scene.Name == "ship")
                foreach (var patch in EndingScreens.ShipPatches(memory)) foreach (var p in patch) logic.Add(2 * p[0]);
            if (scene.Name == "pilot")
                for (int a = 0x8C00; rom.Word(0x13, a) != 0; a += 4)
                    foreach (int d in new[] { 0, 1, 0x20, 0x21 }) { logic.Add(2 * (rom.Word(0x13, a) + d)); logic.Add(2 * (rom.Word(0x13, a) + d) + 1); }
            foreach (int frame in scene.DumpFrames)
            {
                var vram = File.ReadAllBytes(TestFiles.Capture($"ending-20261117/normal/dump-{frame}-vram.bin"));
                var bad = Enumerable.Range(0, 0x10000).Where(i => memory.VramWritten[i] && !logic.Contains(i) && memory.Vram[i] != vram[i]).ToList();
                Assert.True(bad.Count == 0, $"{scene.Name} at {frame}: {bad.Count} bytes differ, first at VRAM byte ${(bad.Count > 0 ? bad[0] : 0):X4}");
            }
        }
    }
}
