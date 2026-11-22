// lz-blocks.cs: decompresses every block named by the decompressor's call sites (see lz-callers.cs) and reports which blocks
// appear in a Mesen2 video-memory dump: for each block, how many of its 32-byte pieces are found in VRAM and the VRAM address
// range they cover. Tells which blocks are tile graphics (and where they sit in VRAM) for the picture the dump was taken from.
// Usage: dotnet build tools/analysis/lz-blocks.cs -o <dir>; dotnet <dir>/lz-blocks.dll <rom> <vram.bin> [wram.bin]
// Research aid; the output is derived from the ROM and is not committed.
var rom = File.ReadAllBytes(args[0]);
var vram = File.ReadAllBytes(args[1]);

byte[]? Decode(int ip)
{
    var o = new List<byte>(); int flag = 0, left = 1;
    int Bit() { if (--left == 0) { if (ip >= rom.Length) return -1; flag = rom[ip++]; left = 8; } int b = (flag >> 7) & 1; flag = (flag << 1) & 0xFF; return b; }
    while (o.Count < 0x20000)
    {
        int b = Bit(); if (b < 0) return null;
        if (b == 1) { if (ip >= rom.Length) return null; o.Add(rom[ip++]); continue; }
        int b2 = Bit(); if (b2 < 0) return null;
        int dist, len;
        if (b2 == 0) { int c1 = Bit(), c2 = Bit(); if (ip >= rom.Length) return null; len = (c1 << 1 | c2) + 2; dist = 256 - rom[ip++]; }
        else
        {
            if (ip + 1 >= rom.Length) return null;
            int b0 = rom[ip], b1 = rom[ip + 1]; ip += 2; int field = ((b0 << 8 | b1) >> 3) | 0xE000; dist = 0x10000 - field;
            int k = b1 & 7;
            if (k != 0) len = k + 2; else { if (ip >= rom.Length) return null; int b3 = rom[ip++]; if (b3 == 0) return o.ToArray(); len = b3 + 1; }
        }
        if (dist > o.Count) return null;
        for (int i = 0; i < len; i++) o.Add(o[^dist]);
    }
    return null;
}

ulong Hash(ReadOnlySpan<byte> s) { ulong h = 1469598103934665603UL; foreach (var x in s) { h ^= x; h *= 1099511628211UL; } return h; }
var idx = new Dictionary<ulong, int>();
for (int i = 0; i + 32 <= vram.Length; i += 2) { var h = Hash(vram.AsSpan(i, 32)); if (!idx.ContainsKey(h)) idx[h] = i; }

var seen = new HashSet<int>();
var list = new List<(int off, int bank, int addr)>();
for (int i = 11; i + 4 <= rom.Length; i++)
{
    if (!(rom[i] == 0x22 && rom[i + 1] == 0x22 && rom[i + 2] == 0x89 && rom[i + 3] == 0x00)) continue;
    if (!(rom[i - 11] == 0xA2 && rom[i - 8] == 0xA9 && rom[i - 6] == 0xEB && rom[i - 5] == 0xA0 && rom[i - 2] == 0xA9)) continue;
    int x = rom[i - 10] | rom[i - 9] << 8, sb = rom[i - 7];
    int off = (sb & 0x7F) * 0x8000 + (x - 0x8000);
    if (seen.Add(off)) list.Add((off, sb, x));
}
Console.WriteLine($"{list.Count} distinct blocks");
foreach (var (off, bank, addr) in list.OrderBy(l => l.off))
{
    var d = Decode(off);
    if (d == null) { Console.WriteLine($"${bank:X2}:{addr:X4}: decode failed"); continue; }
    int found = 0, total = 0, min = int.MaxValue, max = -1;
    for (int p = 0; p + 32 <= d.Length; p += 32)
    {
        var w = d.AsSpan(p, 32);
        if (w.ToArray().Distinct().Count() < 3) continue;       // skip empty/flat pieces: they match everywhere
        total++;
        if (idx.TryGetValue(Hash(w), out int v)) { found++; min = Math.Min(min, v); max = Math.Max(max, v); }
    }
    if (found > 0)
        Console.WriteLine($"${bank:X2}:{addr:X4} (file 0x{off:X6}) {d.Length,5} bytes: {found}/{total} pieces in VRAM, VRAM byte range 0x{min:X4}-0x{max + 32:X4} (word 0x{min / 2:X4}-0x{(max + 32) / 2:X4})");
}
