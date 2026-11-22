namespace Axelay.RomTools.Tests;

public class Stage1SetupTests
{
    [SkippableFact]
    public void LoaderStepsAreTheOnesReadInTheDisassembly()
    {
        var steps = LoadRoutines.Parse(TestFiles.Rom(), Stage1Setup.LoaderStart, Stage1Setup.LoaderEnd);
        Assert.Equal(9, steps.OfType<LoadRoutines.Decompress>().Count());
        var upload = Assert.Single(steps.OfType<LoadRoutines.Upload>());
        Assert.Equal(new LoadRoutines.Upload(0x00F448, 0x7F, 0x8000, 0x6000, 0x2000), upload);
    }

    /// <summary>BG tiles (VRAM bytes $4000-$9FFF), HUD font ($A000-$AFFF) and the second sprite page ($E000-$FFFF) as the
    /// loading code fills them equal the stage 1 snapshot's video memory.</summary>
    [SkippableFact]
    public void VideoMemoryEqualsTheSnapshot()
    {
        var memory = Stage1Setup.LoadMemory(TestFiles.Rom());
        var vram = File.ReadAllBytes(TestFiles.Capture(TestFiles.SnapshotPrefix + "-vram.bin"));
        int written = 0;
        for (int i = 0; i < 0x10000; i++)
        {
            if (!memory.VramWritten[i]) continue;
            written++;
            Assert.True(memory.Vram[i] == vram[i], $"VRAM byte ${i:X4}: loaded {memory.Vram[i]:X2}, snapshot {vram[i]:X2}");
        }
        Assert.Equal(0x6000 + 0x1000 + 0x2000, written);
        Assert.True(memory.VramWritten[0x4000] && memory.VramWritten[0x9FFF] && memory.VramWritten[0xA000] && memory.VramWritten[0xFFFF]);
    }

    /// <summary>The stage data area in work RAM equals a copy taken during play (headless capture, M1 research).</summary>
    [SkippableFact]
    public void StageDataEqualsTheCapturedWorkRam()
    {
        var memory = Stage1Setup.LoadMemory(TestFiles.Rom());
        var captured = File.ReadAllBytes(TestFiles.Capture("mappos-20261011/region-20261011-154041-2.bin"));
        Assert.Equal(captured, memory.Wram7E.AsSpan(0x7000, 0xEBC0 - 0x7000).ToArray());
    }

    /// <summary>The palette from the lists equals the snapshot's CGRAM except the colours the game changes while playing.</summary>
    [SkippableFact]
    public void PaletteEqualsTheSnapshotExceptRunTimeColours()
    {
        var palette = Stage1Setup.Palette(TestFiles.Rom());
        var cgram = File.ReadAllBytes(TestFiles.Capture(TestFiles.SnapshotPrefix + "-cgram.bin"));
        var differing = Enumerable.Range(0, 256).Where(c => Palettes.Colour(palette, c) != Palettes.Colour(cgram, c)).ToArray();
        Assert.Equal(Stage1Setup.RunTimeColours, differing);
    }
}
