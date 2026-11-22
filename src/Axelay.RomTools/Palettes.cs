namespace Axelay.RomTools;

/// <summary>
/// Palette data (docs/rom-notes.md "Stage 1 palette"). The game keeps the whole palette in work RAM at $7E:2200-$23FF and
/// copies it to CGRAM every frame. Palette changes are lists of items:
/// <list type="bullet">
/// <item>item (bank $04): word = byte count - 1, then the bytes (copied with MVN by $00:8A9B);</item>
/// <item>list (bank $01): a 3-byte header, then (item address, destination in $7E:2200-$23FF) word pairs, ended by item 0.</item>
/// </list>
/// Lists come from two word tables in bank $01: one per stage ($01:8E3F, loaded with the stage) and one per request number
/// ($01:E9CE; a request is a number stored in $7E:00D2, e.g. by script command $1A).
/// </summary>
public static class Palettes
{
    public const int Base = 0x2200;
    public const int StageListTable = 0x018E3F;
    public const int RequestListTable = 0x01E9CE;

    public sealed record Item(int Address, int Destination, byte[] Bytes);

    public static Item ReadItem(SnesRom rom, int address, int destination)
    {
        int count = rom.Word(0x04, address) + 1;
        var bytes = new byte[count];
        for (int i = 0; i < count; i++) bytes[i] = rom.Byte(0x04, address + 2 + i);
        return new Item(address, destination, bytes);
    }

    public static IReadOnlyList<Item> ReadList(SnesRom rom, int listAddress)
    {
        var items = new List<Item>();
        for (int p = listAddress + 3; ; p += 4)
        {
            int item = rom.Word(0x01, p);
            if (item == 0) return items;
            items.Add(ReadItem(rom, item, rom.Word(0x01, p + 2)));
        }
    }

    public static int StageList(SnesRom rom, int stageIndex) => rom.Word(0x01, (StageListTable & 0xFFFF) + stageIndex * 2);

    public static int RequestList(SnesRom rom, int request) => rom.Word(0x01, (RequestListTable & 0xFFFF) + request * 2);

    /// <summary>Items as one flat list for the pack: per item its byte offset in the buffer (from $7E:2200), its byte count,
    /// then its bytes (an odd count ends with the low byte of one more entry).</summary>
    public static List<int> Encode(IEnumerable<Item> items)
    {
        var values = new List<int>();
        foreach (var item in items)
        {
            values.Add(item.Destination - Base);
            values.Add(item.Bytes.Length);
            values.AddRange(item.Bytes.Select(b => (int)b));
        }
        return values;
    }

    /// <summary>Applies items to a 512-byte palette image (the $7E:2200 buffer).</summary>
    public static void Apply(byte[] palette, IEnumerable<Item> items)
    {
        foreach (var item in items)
            for (int i = 0; i < item.Bytes.Length; i++)
            {
                int at = item.Destination - Base + i;
                if (at >= 0 && at < palette.Length) palette[at] = item.Bytes[i];
            }
    }

    public static int Colour(byte[] palette, int index) => palette[index * 2] | palette[index * 2 + 1] << 8;
}
