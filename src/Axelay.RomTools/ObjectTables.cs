namespace Axelay.RomTools;

/// <summary>The motion tables objects use (docs/ship-findings.md section 6): three 256-entry signed word tables read by
/// angle (0-255 = a full turn), and the perspective byte table the sprite routines and some shots map Y through.</summary>
public sealed record ObjectMotionTables(int[] SineE129, int[] SineE329, int[] SineE529, int[] Perspective);

/// <summary>
/// Object data the game reads from the ROM: the motion tables in bank $01 ($02:BA55 reads $01:E129, $02:BA87 $01:E329,
/// $02:BA77 $01:E529, all through data bank $01; the perspective table $01:E729 follows them) and the stage's ground table
/// (one byte per BG1 tile number, $7E:FC00-$FFFF: 0 = nothing, 1 = stops shots, 2 = stops shots and is erased).
/// </summary>
public static class ObjectTables
{
    public const int SineTableE129 = 0x01E129, SineTableE329 = 0x01E329, SineTableE529 = 0x01E529, PerspectiveTable = 0x01E729;
    public const int Entries = 256;

    /// <summary>Ground table size: BG1 tile numbers 0-1023.</summary>
    public const int GroundTiles = 1024;

    /// <summary>Stage 1's setup ($00:DD90) first fills the four 256-byte quarters of $7E:FC00 from $06:96E8 ($00:DEB0), then
    /// decompresses $0D:948C into the third quarter ($7E:FE00, tiles 512-767; $00:DD96).</summary>
    public const int Stage1FillBlock = 0x0696E8, Stage1Quarter3Block = 0x0D948C;

    public static ObjectMotionTables Read(SnesRom rom)
    {
        int[] Words(int start) => Enumerable.Range(0, Entries).Select(i => (int)(short)rom.Word(start >> 16, (start & 0xFFFF) + 2 * i)).ToArray();
        return new ObjectMotionTables(Words(SineTableE129), Words(SineTableE329), Words(SineTableE529),
            Enumerable.Range(0, Entries).Select(i => (int)rom.Byte(PerspectiveTable >> 16, (PerspectiveTable & 0xFFFF) + i)).ToArray());
    }

    public static byte[] Stage1Ground(SnesRom rom)
    {
        var table = new byte[GroundTiles];
        var fill = Lz.Decompress(rom, Stage1FillBlock >> 16, Stage1FillBlock & 0xFFFF).Data;
        for (int q = 0; q < 4; q++) fill.AsSpan(0, Entries).CopyTo(table.AsSpan(q * Entries));
        Lz.Decompress(rom, Stage1Quarter3Block >> 16, Stage1Quarter3Block & 0xFFFF).Data.AsSpan(0, Entries).CopyTo(table.AsSpan(2 * Entries));
        return table;
    }
}
