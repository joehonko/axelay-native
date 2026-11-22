namespace Axelay.RomTools;

/// <summary>
/// M7 step 1: the sound-set lists in bank $01 (docs/sound-findings.md section 1) and the three tables that pick them. A list is what the
/// game uploads into the sound chip's memory: through the boot ROM at power-on ($00:8137, list $8000) or through the driver's receiver
/// later ($00:80A8). Format (Verified against captures/sound-20261011 images 3-7): a header word $0002, then entries until $FFFF:
/// <list type="bullet">
/// <item>$FFFE, destination word, 24-bit source, size word: the bytes sent as they are ($00:8549);</item>
/// <item>destination word, 24-bit source: a <see cref="RingLz"/> stream, sent as it unpacks ($00:859A -> $00:866C).</item>
/// </list>
/// </summary>
public static class SoundSets
{
    /// <summary>$01:8000: the first list (the boot set); the 32 lists sit back to back up to <see cref="ListsEnd"/>.</summary>
    public const int FirstList = 0x018000;
    /// <summary>$01:8288: the next list (header $0001) is stage data, not sound.</summary>
    public const int ListsEnd = 0x018288;
    public const int ListCount = 32;
    public const int Header = 0x0002;
    /// <summary>$01:8354: per stage index (0-6) the list word, the music command byte and a fourth byte ($00:A0F0 reads the first two).</summary>
    public const int StageTable = 0x018354;
    public const int StageCount = 7;
    /// <summary>$01:E94D: script sub-command 1's list word by argument ($02:BF1E reads word $E94D + 2 x argument; arguments 1-8 used).</summary>
    public const int ScriptTable = 0x01E94D;
    public const int ScriptArguments = 8;
    /// <summary>$01:859A: 6-byte entries (id, music command, list word, $0000) until an id $FF.</summary>
    public const int SongTable = 0x01859A;

    /// <summary>One entry of a list: what it writes at <paramref name="Destination"/> (packed: the source is a RingLz stream).</summary>
    public sealed record Entry(int Destination, int Source, bool Packed, byte[] Data);

    /// <summary>A list at its bank-$01 address (24-bit) and the size of the list itself in bytes.</summary>
    public sealed record SoundSet(int Address, int Length, IReadOnlyList<Entry> Entries)
    {
        /// <summary>The 64 KB the set writes over <paramref name="memory"/>, and which bytes it wrote.</summary>
        public void WriteInto(byte[] memory, bool[]? written = null)
        {
            foreach (var entry in Entries)
                for (int i = 0; i < entry.Data.Length; i++)
                {
                    int at = (entry.Destination + i) & 0xFFFF;
                    memory[at] = entry.Data[i];
                    if (written != null) written[at] = true;
                }
        }
    }

    public sealed record StageEntry(int Index, int List, int Music, int Fourth);

    public sealed record Song(int Id, int Music, int List);

    public static SoundSet Read(SnesRom rom, int address)
    {
        int bank = address >> 16, at = address & 0xFFFF;
        int header = rom.Word(bank, at);
        if (header != Header) throw new InvalidDataException($"Sound list ${bank:X2}:{at:X4} has header ${header:X4}, not ${Header:X4}.");
        int p = at + 2;
        var entries = new List<Entry>();
        while (true)
        {
            int word = rom.Word(bank, p);
            if (word == 0xFFFF) { p += 2; break; }
            if (word == 0xFFFE)
            {
                int destination = rom.Word(bank, p + 2), source = Long(rom, bank, p + 4), size = rom.Word(bank, p + 7);
                int offset = SnesRom.Offset(source >> 16, source & 0xFFFF);
                entries.Add(new Entry(destination, source, false, rom.Bytes.Slice(offset, size).ToArray()));
                p += 9;
            }
            else
            {
                int source = Long(rom, bank, p + 2);
                entries.Add(new Entry(word, source, true, RingLz.Decompress(rom, source >> 16, source & 0xFFFF).Data));
                p += 5;
            }
        }
        return new SoundSet(address, p - at, entries);
    }

    /// <summary>The 32 lists from $01:8000, in ROM order.</summary>
    public static List<SoundSet> ReadAll(SnesRom rom)
    {
        var sets = new List<SoundSet>();
        for (int address = FirstList; address < ListsEnd;)
        {
            var set = Read(rom, address);
            sets.Add(set);
            address += set.Length;
        }
        if (sets.Count != ListCount || sets[^1].Address + sets[^1].Length != ListsEnd)
            throw new InvalidDataException($"Sound lists: {sets.Count} read, ending at ${sets[^1].Address + sets[^1].Length:X6}.");
        return sets;
    }

    public static List<StageEntry> Stages(SnesRom rom) =>
        [.. Enumerable.Range(0, StageCount).Select(i =>
        {
            int at = (StageTable & 0xFFFF) + 4 * i;
            return new StageEntry(i, 0x010000 | rom.Word(0x01, at), rom.Byte(0x01, at + 2), rom.Byte(0x01, at + 3));
        })];

    /// <summary>Script sub-command 1: argument (1-8) -> list address (24-bit).</summary>
    public static SortedDictionary<int, int> ScriptLists(SnesRom rom) =>
        new(Enumerable.Range(1, ScriptArguments).ToDictionary(a => a, a => 0x010000 | rom.Word(0x01, (ScriptTable & 0xFFFF) + 2 * a)));

    public static List<Song> Songs(SnesRom rom)
    {
        var songs = new List<Song>();
        for (int at = SongTable & 0xFFFF; rom.Byte(0x01, at) != 0xFF; at += 6)
            songs.Add(new Song(rom.Byte(0x01, at), rom.Byte(0x01, at + 1), 0x010000 | rom.Word(0x01, at + 2)));
        return songs;
    }

    private static int Long(SnesRom rom, int bank, int at) => rom.Word(bank, at) | rom.Byte(bank, at + 2) << 16;
}
