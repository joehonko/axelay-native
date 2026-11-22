namespace Axelay.RomTools;

/// <summary>
/// One sprite piece (4 bytes, read by the drawing routine $02:AFC8): Y offset (added to the object's screen Y, which comes
/// through the perspective table $02:E729), X offset (signed), then the two OAM bytes: tile and attributes
/// (vhoopppN: flips, priority, palette, name-table bit = tile + 256). Pieces are 16x16 (OAM size bits preset).
/// </summary>
public readonly record struct SpritePiece(sbyte Dy, sbyte Dx, byte TileLow, byte Attributes)
{
    public int Tile => TileLow | (Attributes & 1) << 8;
    public int Palette => (Attributes >> 1) & 7;
    public int Priority => (Attributes >> 4) & 3;
    public bool FlipX => (Attributes & 0x40) != 0;
    public bool FlipY => (Attributes & 0x80) != 0;

    /// <summary>Tiles 256-511: the fixed page (VRAM word $7000, block $0C:8000). Tiles 0-255 are a streaming area the game
    /// refills while playing (VRAM words $6000-$6FFF from $7F:0000-$5FFF by $02:8065/$8083/$80C6/$80DA).</summary>
    public bool OnFixedPage => (Attributes & 1) != 0;
}

/// <summary>A sprite definition (header in bank $01: word pointer to the pieces, byte count, byte flag).</summary>
public sealed record SpriteDefinition(int Address, int PiecesAddress, int Flag, SpritePiece[] Pieces)
{
    public bool UsesOnlyFixedPage => Pieces.All(p => p.OnFixedPage);
}

public static class Metasprites
{
    public const int Bank = 0x01;

    public static SpriteDefinition Read(SnesRom rom, int address)
    {
        int pieces = rom.Word(Bank, address), count = rom.Byte(Bank, address + 2), flag = rom.Byte(Bank, address + 3);
        var list = new SpritePiece[count];
        for (int i = 0; i < count; i++)
        {
            int p = pieces + i * 4;
            list[i] = new SpritePiece((sbyte)rom.Byte(Bank, p), (sbyte)rom.Byte(Bank, p + 1), rom.Byte(Bank, p + 2), rom.Byte(Bank, p + 3));
        }
        return new SpriteDefinition(address, pieces, flag, list);
    }

    /// <summary>A single 4-byte piece read where the drawing routine reads it directly (no definition header; $02:B569).</summary>
    public static SpriteDefinition ReadBarePiece(SnesRom rom, int address) =>
        new(address, address, -1, [new SpritePiece((sbyte)rom.Byte(Bank, address), (sbyte)rom.Byte(Bank, address + 1),
            rom.Byte(Bank, address + 2), rom.Byte(Bank, address + 3))]);
}
