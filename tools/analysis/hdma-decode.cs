// hdma-decode.cs: decodes an HDMA table (as dumped by snapshot-frame.lua, hdma-chN.bin) into per-scanline values.
// Usage: dotnet build tools/analysis/hdma-decode.cs -o <dir>; dotnet <dir>/hdma-decode.dll <file> <bytesPerEntry> [maxLines] [mask]
//   bytesPerEntry: 1 for a single-byte write (e.g. $2121, $2132 with transfer mode 0), 2 for two bytes (write-twice
//   registers such as BG scroll, mode 2; value = low | high << 8, optionally & mask, default 0xFFFF).
// Table format (direct addressing): repeated { count byte, data }, count 0 ends the table. Count bit 7 clear: the data
// is used for <count> lines; count bit 7 set: <count & 0x7F> lines, each with its own data entry. Lines start at 0
// (the first visible scanline is line 1 on the console; the table's first entry applies from the HDMA start line).
// Output: one row per run, and with maxLines a per-line list. Research aid; no ROM-derived data is committed.
using System.Globalization;

var data = File.ReadAllBytes(args[0]);
int size = int.Parse(args[1]);
int maxLines = args.Length > 2 ? int.Parse(args[2]) : 224;
int mask = args.Length > 3 ? Convert.ToInt32(args[3], 16) : 0xFFFF;

int Entry(int p) => size == 1 ? data[p] : ((data[p] | data[p + 1] << 8) & mask);

int pos = 0, line = 0, runs = 0;
var perLine = new List<int>();
while (pos < data.Length && line < maxLines)
{
    int c = data[pos++];
    if (c == 0) { Console.WriteLine($"end marker at byte {pos - 1}, after {line} lines"); break; }
    int count = c & 0x7F;
    bool repeat = (c & 0x80) != 0;
    runs++;
    if (!repeat)
    {
        int v = Entry(pos); pos += size;
        Console.WriteLine($"run {runs,3}: lines {line,3}-{line + count - 1,3} ({count,3} lines) value {v} (0x{v:X})");
        for (int i = 0; i < count; i++) perLine.Add(v);
    }
    else
    {
        var vals = new List<int>();
        for (int i = 0; i < count; i++) { vals.Add(Entry(pos)); pos += size; }
        Console.WriteLine($"run {runs,3}: lines {line,3}-{line + count - 1,3} ({count,3} lines, one value per line) first {vals[0]} last {vals[^1]}");
        perLine.AddRange(vals);
    }
    line += count;
}
Console.WriteLine($"total lines {perLine.Count}, table bytes used {pos}");
if (args.Length > 4 && args[4] == "lines")
    for (int i = 0; i < perLine.Count; i++) Console.WriteLine($"{i,3} {perLine[i]}");
