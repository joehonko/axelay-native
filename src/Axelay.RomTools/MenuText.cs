namespace Axelay.RomTools;

/// <summary>
/// The menu text records (docs/flow-findings.md section 5), drawn by <c>$00:8031</c>/<c>$00:8040</c> into the tilemaps through the
/// video-memory queue (<c>$00:AC7B</c> sets the address, <c>$00:ACB6</c> writes one entry, <c>$00:ACC1</c> ends a run). A record in the data
/// bank: a word VRAM address, then bytes: a tile number (written as tile | base, base $2000 from <c>$8040</c> or the caller's A from
/// <c>$8031</c>), <c>$FD</c> b (the base's high byte becomes b for the rest), <c>$FE</c> word (a new run at that address), <c>$FF</c> (end).
/// </summary>
public static class MenuText
{
    public const int End = 0xFF, NewRun = 0xFE, SetHigh = 0xFD;

    /// <summary>One run: its first VRAM word, then per character the tile number (below 256: OR the caller's base) or, after a
    /// <c>$FD</c>, the whole entry with the high byte it set (256 and up).</summary>
    public sealed record Run(int Word, int[] Entries);

    public static IReadOnlyList<Run> Read(SnesRom rom, int address)
    {
        int bank = address >> 16, p = address & 0xFFFF;
        var runs = new List<Run>();
        int? high = null;
        while (true)
        {
            int word = rom.Word(bank, p); p += 2;
            var entries = new List<int>();
            while (true)
            {
                int b = rom.Byte(bank, p++);
                if (b == SetHigh) { high = rom.Byte(bank, p++); continue; }
                if (b is End or NewRun) break;
                entries.Add(high is int h ? b | h << 8 | 0x10000 : b);
                if (entries.Count > 256) throw new InvalidDataException($"text ${address:X6}: no end");
            }
            runs.Add(new Run(word, [.. entries]));
            if (rom.Byte(bank, p - 1) == End) return runs;
        }
    }

    /// <summary>The entry a character writes with the caller's base (e.g. $2000).</summary>
    public static int Entry(int character, int baseEntry) => character >= 0x10000 ? character & 0xFFFF : character | baseEntry;

    /// <summary>Writes the record into video memory as the game does (entries one after another from each run's word).</summary>
    public static void Draw(IReadOnlyList<Run> runs, int baseEntry, byte[] vram, bool[]? written = null)
    {
        foreach (var run in runs)
            for (int i = 0; i < run.Entries.Length; i++)
            {
                int a = 2 * ((run.Word + i) & 0x7FFF), e = Entry(run.Entries[i], baseEntry);
                vram[a] = (byte)e; vram[a + 1] = (byte)(e >> 8);
                if (written != null) written[a] = written[a + 1] = true;
            }
    }

    /// <summary>A word table of record addresses in <paramref name="bank"/>.</summary>
    public static int[] Table(SnesRom rom, int address, int count) =>
        [.. Enumerable.Range(0, count).Select(i => (address & 0xFF0000) | rom.Word(address >> 16, (address & 0xFFFF) + 2 * i))];
}
