namespace Axelay.RomTools;

/// <summary>One entry of the stage script's tile-load table: a compressed block, the work-RAM buffer it is decompressed
/// into, and the part of the buffer copied to video memory.</summary>
public sealed record TileLoadEntry(int Argument, int Source, int Buffer, int VramWord, int Bytes);

/// <summary>
/// Script sub-command 8 ($02:BFD7, docs/enemy-findings.md section 9 "The boss on screen"): the argument picks a 10-byte entry
/// of $04:A863 (source long, buffer long, VRAM word address, byte count); the block is decompressed into the buffer ($00:8910
/// queues it) and the first byte-count bytes of the buffer are copied to VRAM from the word address on (a few frames later,
/// in $400-byte pieces). Stage 1 loads BG tiles 256-507 this way before the mid-boss, and sprite tiles 256-511 several times.
/// </summary>
public static class TileLoads
{
    public const int Table = 0x04A863, EntryBytes = 10;

    /// <summary>The sub-command's number in the script's command table ($01:E95F).</summary>
    public const int Command = 8;

    public static TileLoadEntry Read(SnesRom rom, int argument)
    {
        int at = (Table & 0xFFFF) + EntryBytes * argument, bank = Table >> 16;
        int Long(int a) => rom.Byte(bank, a) | rom.Byte(bank, a + 1) << 8 | rom.Byte(bank, a + 2) << 16;
        return new TileLoadEntry(argument, Long(at), Long(at + 3), rom.Word(bank, at + 6), rom.Word(bank, at + 8));
    }

    /// <summary>The bytes of the load that come from its block: the decompressed block, cut to the byte count. When the block
    /// is shorter than the count, the copy goes on with whatever the buffer held before (not modelled: those bytes are left out).</summary>
    public static byte[] Data(SnesRom rom, TileLoadEntry entry)
    {
        var data = Lz.Decompress(rom, entry.Source >> 16, entry.Source & 0xFFFF).Data;
        return data.Length > entry.Bytes ? data[..entry.Bytes] : data;
    }
}
