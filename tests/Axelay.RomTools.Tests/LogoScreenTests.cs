namespace Axelay.RomTools.Tests;

/// <summary>The Konami logo's set-up (M6 step 5c, RomTools LogoScreen) against the poweron dumps of captures/flow-20261117
/// (log-flow.lua AXELAY_DUMP_AT; docs/flow-findings.md section 8).</summary>
public class LogoScreenTests
{
    [SkippableFact]
    public void ScreenListIsTwoRingStreams()
    {
        var rom = TestFiles.Rom();
        Assert.Equal([new LogoScreen.ListEntry(0x0000, 0x06F954), new LogoScreen.ListEntry(0x0100, 0x06F99B)],
            LogoScreen.ReadScreenList(rom, LogoScreen.ScreenList));
        Assert.Equal([0, 16, 32], LogoScreen.RowPrograms.Select(p => LogoScreen.RowLoad(rom, p.Program).FirstColour)
            .OrderBy(c => c));
    }

    /// <summary>Every VRAM byte the set-up writes equals each dump but the beam's head entry (word $0030, the animation's), the rest of both
    /// 64 x 64 maps is empty, and the set-up palette equals the first dump's.</summary>
    [SkippableTheory]
    [InlineData(150)]
    [InlineData(330)]
    [InlineData(620)]
    public void SetUpEqualsTheDump(int frame)
    {
        var rom = TestFiles.Rom();
        var vram = File.ReadAllBytes(TestFiles.Capture($"flow-20261117/poweron/dump-{frame}-vram.bin"));
        var memory = LogoScreen.Memory(rom);
        for (int a = 0; a < 0x10000; a++)
            if (memory.VramWritten[a] && a / 2 != 0x0030) Assert.True(memory.Vram[a] == vram[a], $"VRAM word ${a / 2:X4} differs");
        foreach (int word in new[] { LogoScreen.Bg1MapWord, LogoScreen.Bg2MapWord })
            for (int i = 0x400; i < 0x1000; i++) Assert.Equal(0, vram[2 * (word + i)] | vram[2 * (word + i) + 1]);
        if (frame != 150) return;
        var cgram = File.ReadAllBytes(TestFiles.Capture($"flow-20261117/poweron/dump-{frame}-cgram.bin"));
        var palette = LogoScreen.Palette(rom);
        for (int c = 0; c < 256; c++) Assert.Equal(Palettes.Colour(cgram, c), Palettes.Colour(palette, c));
    }
}
