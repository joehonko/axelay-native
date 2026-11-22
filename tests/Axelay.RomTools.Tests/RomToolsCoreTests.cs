namespace Axelay.RomTools.Tests;

public class SnesRomTests
{
    [Theory]
    [InlineData(0x00, 0x8000, 0x000000)]
    [InlineData(0x00, 0xFFFF, 0x007FFF)]
    [InlineData(0x0B, 0xC41C, 0x05C41C)]
    [InlineData(0x80, 0x8000, 0x000000)]   // FastROM mirror folds onto bank $00
    [InlineData(0x1C, 0xA8B8, 0x0E28B8)]
    public void LoRomOffsets(int bank, int address, int offset)
    {
        Assert.Equal(offset, SnesRom.Offset(bank, address));
        Assert.Equal((bank & 0x7F) << 16 | address, SnesRom.CpuAddress(offset));
    }

    [Fact]
    public void LowHalfOfABankIsNotRom() => Assert.Throws<ArgumentOutOfRangeException>(() => SnesRom.Offset(0x00, 0x7FFF));

    [SkippableFact]
    public void TheRomIsTheReferenceVersion() => Assert.True(TestFiles.Rom().IsReference);
}

public class LzTests
{
    [Fact]
    public void DecodesLiteralsShortAndLongMatches()
    {
        // flags 1,1,0 0 (short, n=01 -> 3 bytes, distance 256 - 0xFE = 2), then 0 1 (long, end marker)
        // flag byte: 1 1 0 0 0 1 0 1 = 0xC5 -> literal 'A', literal 'B', short match n=0b01, then long match
        byte[] stream = [0xC5, (byte)'A', (byte)'B', 0xFE, 0x00, 0x00, 0x00];
        var result = Lz.Decompress(stream, 0);
        Assert.Equal("ABABA"u8.ToArray(), result.Data);
        Assert.Equal(stream.Length, result.CompressedLength);
    }

    [SkippableFact]
    public void EveryPatternCallDecodesToAnEndMarker()
    {
        var rom = TestFiles.Rom();
        var calls = DecompressorCalls.FindPatternCalls(rom);
        var sources = calls.Where(c => c.Source >= 0x8000).Select(c => (c.SourceBank, c.Source)).Distinct().ToList();
        foreach (var (bank, source) in sources)
            Assert.True(Lz.Decompress(rom, bank, source).Data.Length > 0, $"${bank:X2}:{source:X4}");
        Assert.Equal(155, DecompressorCalls.FindAllSites(rom).Count);
        Assert.Equal(133, sources.Count);
    }

    /// <summary>Blocks that fill whole areas of stage 1's video memory decode to exactly those bytes (Spike B, lz-blocks).</summary>
    [SkippableTheory]
    [InlineData(0x0B, 0xC41C, 0x4000)]   // BG tiles
    [InlineData(0x0B, 0xD264, 0x6000)]   // BG tiles
    [InlineData(0x0B, 0xE0B2, 0x8000)]   // BG tiles
    [InlineData(0x06, 0x8000, 0xA000)]   // HUD font
    [InlineData(0x0C, 0x8000, 0xE000)]   // sprite tiles
    public void BlocksEqualTheStage1VideoMemory(int bank, int address, int vramByte)
    {
        var rom = TestFiles.Rom();
        var vram = File.ReadAllBytes(TestFiles.Capture(TestFiles.SnapshotPrefix + "-vram.bin"));
        var data = Lz.Decompress(rom, bank, address).Data;
        Assert.Equal(vram.AsSpan(vramByte, data.Length).ToArray(), data);
    }
}

public class TileAndColourTests
{
    [Fact]
    public void Decodes4bppPlanes()
    {
        var tile = new byte[32];
        tile[0] = 0x80;   // plane 0, row 0: leftmost pixel
        tile[17] = 0x01;  // plane 3, row 0: rightmost pixel
        tile[14] = 0xFF;  // plane 0, row 7: all pixels
        var p = Tiles.Decode4bpp(tile, 0);
        Assert.Equal(1, p[0]);
        Assert.Equal(8, p[7]);
        Assert.All(p.AsSpan(56, 8).ToArray(), v => Assert.Equal(1, v));
    }

    [Fact]
    public void Decodes2bppPlanes()
    {
        byte[] tile = [0x80, 0x80, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0x01];
        var p = Tiles.Decode2bpp(tile, 0);
        Assert.Equal(3, p[0]);
        Assert.Equal(2, p[63]);
    }

    [Fact]
    public void ExpandsColours()
    {
        Assert.Equal("#FF0000", Bgr555.ToHex(0x001F));
        Assert.Equal("#00FF00", Bgr555.ToHex(0x03E0));
        Assert.Equal("#0000FF", Bgr555.ToHex(0x7C00));
        Assert.Equal("#848484", Bgr555.ToHex(16 | 16 << 5 | 16 << 10));
    }
}
