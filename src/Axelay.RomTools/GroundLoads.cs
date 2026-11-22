namespace Axelay.RomTools;

/// <summary>One entry of the stage script's block-load table: a compressed block and the work-RAM address it is decompressed to.</summary>
public sealed record GroundLoadEntry(int Argument, int Source, int Destination);

/// <summary>
/// Script sub-command $0A ($02:C048, docs/enemy-findings.md section 10): the argument picks a 6-byte entry of $04:AD59 (source
/// long, destination long) and the block is decompressed there ($00:8910 queues it; the idle loop $00:8CF2 runs it after the
/// frame's logic). Stage 1 uses it for its ground table $7E:FC00-$FFFF: argument 7 ($0D:948C to tiles 512-767, what the stage
/// setup put there already) and argument 8 ($0D:946A to tiles 256-511, after the mid-boss).
/// </summary>
public static class GroundLoads
{
    public const int Table = 0x04AD59, EntryBytes = 6;

    /// <summary>The sub-command's number in the script's command table ($01:E95F).</summary>
    public const int Command = 0x0A;

    /// <summary>The ground table's address in work RAM and its size (one byte per BG1 tile number).</summary>
    public const int GroundTable = 0x7EFC00, GroundTiles = 1024;

    public static GroundLoadEntry Read(SnesRom rom, int argument)
    {
        int at = (Table & 0xFFFF) + EntryBytes * argument, bank = Table >> 16;
        int Long(int a) => rom.Byte(bank, a) | rom.Byte(bank, a + 1) << 8 | rom.Byte(bank, a + 2) << 16;
        return new GroundLoadEntry(argument, Long(at), Long(at + 3));
    }

    /// <summary>The first tile number the load writes, or null when its destination is not the ground table.</summary>
    public static int? FirstTile(GroundLoadEntry entry) =>
        entry.Destination >= GroundTable && entry.Destination < GroundTable + GroundTiles ? entry.Destination - GroundTable : null;

    /// <summary>The decompressed block, cut at the end of the ground table.</summary>
    public static byte[] Data(SnesRom rom, GroundLoadEntry entry, int firstTile)
    {
        var data = Lz.Decompress(rom, entry.Source >> 16, entry.Source & 0xFFFF).Data;
        return data.Length > GroundTiles - firstTile ? data[..(GroundTiles - firstTile)] : data;
    }
}
