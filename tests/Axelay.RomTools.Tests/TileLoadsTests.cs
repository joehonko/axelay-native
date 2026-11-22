namespace Axelay.RomTools.Tests;

/// <summary>
/// Script sub-command 8's tile loads (<see cref="TileLoads"/>): the entry stage 1 reads at position 1,680 (argument $20) puts
/// $0B:8000 into BG tiles 256-507 before the mid-boss; the VRAM dumps of the stage capture before and after the upload
/// (frames 1,763-1,770) show it.
/// </summary>
public class TileLoadsTests
{
    [SkippableFact]
    public void Stage1BossTilesMatchTheVramDump()
    {
        var rom = TestFiles.Rom();
        var folder = TestFiles.Capture("stage-20261017");
        var entry = TileLoads.Read(rom, 0x20);
        Assert.Equal(new TileLoadEntry(0x20, 0x0B8000, 0x7F8000, 0x3000, 0x1F80), entry);
        var data = TileLoads.Data(rom, entry);
        Assert.Equal(0x1F80, data.Length);

        var before = File.ReadAllBytes(Path.Combine(folder, "vram-1200.bin"));
        var after = File.ReadAllBytes(Path.Combine(folder, "vram-1800.bin"));
        Assert.False(before.AsSpan(2 * entry.VramWord, data.Length).SequenceEqual(data));
        Assert.True(after.AsSpan(2 * entry.VramWord, data.Length).SequenceEqual(data));
        // the four tiles after it (BG tiles 508-511) keep what they held
        Assert.True(after.AsSpan(2 * entry.VramWord + data.Length, 0x80).SequenceEqual(before.AsSpan(2 * entry.VramWord + data.Length, 0x80)));
    }
}
