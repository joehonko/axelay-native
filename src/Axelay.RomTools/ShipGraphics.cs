namespace Axelay.RomTools;

/// <summary>
/// The ship's streamed sprite tiles (docs/ship-findings.md section 7): the per-frame interrupt ($02:8001) copies 2 x 256 bytes of
/// frame number $60 from $7F into sprite tiles 0-7 and 16-23 (VRAM words $6000 and $6100) on even steps; frame 1 (set at each
/// spawn) fills tiles 8-15 and 24-31, which then stay. Sources:
/// stage 1's sprite loader ($00:DD33) decompresses $0A:ECBB to $7F:0000 and copies the first $C00 bytes of $0C:EC88 to
/// $7F:6000 (explosion frames).
/// </summary>
public static class ShipGraphics
{
    /// <summary>$01:DCBF: per frame number, the byte offset in $7F of tiles 0-7 (tiles 16-23 follow at +$200).</summary>
    public const int FrameOffsetTable = 0x01DCBF;
    public const int FrameCount = 22;

    /// <summary>Frame 1 (just after a spawn) copies only 2 x 256 bytes from $01:DCC1's offset to tiles 8-15 and 24-31.</summary>
    public const int HalfFrame = 1;

    public const int MainBlock = 0x0AECBB, ExplosionBlock = 0x0CEC88, ExplosionBytes = 0x0C00;
    public const int MainAddress = 0x0000, ExplosionAddress = 0x6000;

    public static int[] FrameOffsets(SnesRom rom) =>
        Enumerable.Range(0, FrameCount).Select(i => rom.Word(FrameOffsetTable >> 16, (FrameOffsetTable & 0xFFFF) + 2 * i)).ToArray();

    /// <summary>$7F:0000-$7FFF as far as the ship needs it: $0000-$1FFF and $6000-$6BFF as stage 1's sprite loader leaves them,
    /// the rest zero ($7F:2000-$5FFF hold other streams; no frame reads beyond $6BFF).</summary>
    public static byte[] Stage1Source(SnesRom rom)
    {
        var source = new byte[0x8000];
        Lz.Decompress(rom, MainBlock >> 16, MainBlock & 0xFFFF).Data.CopyTo(source, MainAddress);
        Lz.Decompress(rom, ExplosionBlock >> 16, ExplosionBlock & 0xFFFF).Data.AsSpan(0, ExplosionBytes).CopyTo(source.AsSpan(ExplosionAddress));
        return source;
    }

    /// <summary>The same for stage 2 (the side-view ship; $00:DD13): $0A:E29D at $7F:0000 and the first $C00 bytes of $0A:F65A at
    /// $7F:6000 (its explosion frames). The frame table $01:DCBF is shared.</summary>
    public static byte[] Stage2Source(SnesRom rom)
    {
        var source = new byte[0x8000];
        Lz.Decompress(rom, Stage2Setup.ShipTilesBlock >> 16, Stage2Setup.ShipTilesBlock & 0xFFFF).Data.CopyTo(source, MainAddress);
        Lz.Decompress(rom, Stage2Setup.SparksBlock >> 16, Stage2Setup.SparksBlock & 0xFFFF).Data.AsSpan(0, ExplosionBytes).CopyTo(source.AsSpan(ExplosionAddress));
        return source;
    }

    /// <summary>Sprite tiles 0-31 (32 bytes each) after frame <paramref name="frame"/> was streamed over <paramref name="previous"/>.</summary>
    public static byte[] Tiles(byte[] source, int[] offsets, int frame, byte[]? previous = null)
    {
        var tiles = previous != null ? (byte[])previous.Clone() : new byte[32 * 32];
        int o = offsets[frame];
        if (frame == 0) return tiles;   // $60 = 0: nothing is streamed
        if (frame == HalfFrame)
        {
            source.AsSpan(o, 0x100).CopyTo(tiles.AsSpan(0x100));
            source.AsSpan(o + 0x200, 0x100).CopyTo(tiles.AsSpan(0x300));
            return tiles;
        }
        source.AsSpan(o, 0x100).CopyTo(tiles);
        source.AsSpan(o + 0x200, 0x100).CopyTo(tiles.AsSpan(0x200));
        return tiles;
    }
}
