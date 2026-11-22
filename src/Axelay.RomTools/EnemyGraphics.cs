namespace Axelay.RomTools;

/// <summary>
/// The enemies' animated sprite tiles (docs/enemy-findings.md section 7): on odd steps the per-frame interrupt ($02:8085, from
/// $02:8001 when not paused and the ship frame $60 is above 1) advances the cycle $62 (0-12) and copies $480 bytes from
/// $7F:(word $01:DCEB + 2 x $62): the first $440 to sprite tiles 192-225 (VRAM word $6C00), the last $40 to tiles 240-241
/// ($6F00). Stage 1 fills $7F:2000 from $0A:8FB0 and $7F:4000 from $0A:9FE8 ($00:DB87, $00:DB96).
/// </summary>
public static class EnemyGraphics
{
    public const int CycleTable = 0x01DCEB, CycleFrames = 13, FrameBytes = 0x480, TilesPerFrame = FrameBytes / 32;
    public const int FirstTile = 192, FirstTileCount = 0x440 / 32, SecondTile = 240;

    /// <summary>Stage 1's $7F work RAM from $7F:0000 to $7F:5FFF as far as the cycle reads it.</summary>
    public static byte[] Stage1Memory(SnesRom rom)
    {
        var memory = new byte[0x6000];
        foreach (var (block, at) in new[] { (0x0A8FB0, 0x2000), (0x0A9FE8, 0x4000) })
        {
            var data = Lz.Decompress(rom, block >> 16, block & 0xFFFF).Data;
            data.AsSpan(0, Math.Min(data.Length, memory.Length - at)).CopyTo(memory.AsSpan(at));
        }
        return memory;
    }

    /// <summary>The 13 frames' $7F addresses.</summary>
    public static IReadOnlyList<int> FrameAddresses(SnesRom rom) =>
        Enumerable.Range(0, CycleFrames).Select(i => rom.Word(1, (CycleTable & 0xFFFF) + 2 * i)).ToList();

    /// <summary>All 13 frames, 36 tiles each, one after another (4 bits per pixel planar tiles as in VRAM).</summary>
    public static byte[] Stage1Cycle(SnesRom rom)
    {
        var memory = Stage1Memory(rom);
        var frames = new byte[CycleFrames * FrameBytes];
        var addresses = FrameAddresses(rom);
        for (int i = 0; i < CycleFrames; i++) memory.AsSpan(addresses[i], FrameBytes).CopyTo(frames.AsSpan(i * FrameBytes));
        return frames;
    }
}
