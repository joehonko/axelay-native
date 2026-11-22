// lz-tilemaps.cs: M1 stage-layout research. Looks for the source of the BG1/BG2 tilemaps of a Mesen2 video-memory dump:
// (1) statistics of each tilemap (distinct entries, distinct aligned 2x2 / 4x4 tile blocks: a small count suggests the map is
//     built from metatiles), (2) which decompressed blocks (decompressor call sites, as in lz-blocks.cs) contain 16-byte pieces
//     of the tilemaps, (3) whether such pieces are stored raw anywhere in the ROM.
// Usage: dotnet build tools/analysis/lz-tilemaps.cs -o <dir>; dotnet <dir>/lz-tilemaps.dll <rom> <vram.bin> [bg1Word bg1W bg1H bg2Word bg2W bg2H]
//   defaults: stage 1 (BG1 word $0000 64x64, BG2 word $1000 32x64; rom-notes "Hardware and rendering").
// Research aid; the output is derived from the ROM and is not committed.
var rom = File.ReadAllBytes(args[0]);
var vram = File.ReadAllBytes(args[1]);
int[] p = args.Length >= 8 ? args[2..8].Select(s => Convert.ToInt32(s, 16)).ToArray() : [0x0000, 64, 64, 0x1000, 32, 64];
var layers = new[] { ("BG1", p[0], p[1], p[2]), ("BG2", p[3], p[4], p[5]) };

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

// Tilemap entry (x, y) of a layer: 32x32 screens, laid out left-right then top-bottom (SNES layout).
int Entry(int baseWord, int w, int x, int y)
{
    int screen = (x / 32) + (y / 32) * (w / 32);
    int word = baseWord + screen * 1024 + (y % 32) * 32 + (x % 32);
    return vram[word * 2] | vram[word * 2 + 1] << 8;
}

ulong Hash(ReadOnlySpan<byte> s) { ulong h = 1469598103934665603UL; foreach (var x in s) { h ^= x; h *= 1099511628211UL; } return h; }

// 16-byte pieces (8 consecutive entries of one row) of both tilemaps, skipping flat ones
var pieces = new Dictionary<ulong, string>();
foreach (var (name, b, w, h) in layers)
{
    var all = new List<int>();
    for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) all.Add(Entry(b, w, x, y));
    Console.WriteLine($"{name}: {w}x{h}, {all.Distinct().Count()} distinct entries; most common: " +
        string.Join(" ", all.GroupBy(v => v).OrderByDescending(g => g.Count()).Take(6).Select(g => $"{g.Key:X4}x{g.Count()}")));
    foreach (int bs in new[] { 2, 4 })
    {
        var blocks = new HashSet<string>();
        for (int by = 0; by < h; by += bs) for (int bx = 0; bx < w; bx += bs)
            blocks.Add(string.Join(",", Enumerable.Range(0, bs * bs).Select(i => Entry(b, w, bx + i % bs, by + i / bs))));
        Console.WriteLine($"  aligned {bs}x{bs} blocks: {blocks.Count} distinct of {(w / bs) * (h / bs)}");
    }
    for (int y = 0; y < h; y++) for (int x = 0; x + 8 <= w; x += 8)
    {
        var bytes = new byte[16];
        for (int i = 0; i < 8; i++) { int e = Entry(b, w, x + i, y); bytes[i * 2] = (byte)e; bytes[i * 2 + 1] = (byte)(e >> 8); }
        if (bytes.Distinct().Count() < 4) continue;
        pieces.TryAdd(Hash(bytes), $"{name} row {y} col {x}");
    }
}
Console.WriteLine($"{pieces.Count} non-flat 16-byte row pieces");

int Search(byte[] data, out string where)
{
    int hits = 0; where = "";
    for (int i = 0; i + 16 <= data.Length; i++)
        if (pieces.TryGetValue(Hash(data.AsSpan(i, 16)), out var s)) { if (hits++ == 0) where = $"first at 0x{i:X5} = {s}"; }
    return hits;
}

var seen = new HashSet<int>();
for (int i = 11; i + 4 <= rom.Length; i++)
{
    if (!(rom[i] == 0x22 && rom[i + 1] == 0x22 && rom[i + 2] == 0x89 && rom[i + 3] == 0x00)) continue;
    if (!(rom[i - 11] == 0xA2 && rom[i - 8] == 0xA9 && rom[i - 6] == 0xEB && rom[i - 5] == 0xA0 && rom[i - 2] == 0xA9)) continue;
    int x = rom[i - 10] | rom[i - 9] << 8, sb = rom[i - 7];
    if (x < 0x8000) continue;
    int off = (sb & 0x7F) * 0x8000 + (x - 0x8000);
    if (!seen.Add(off)) continue;
    var d = Decode(off);
    if (d == null) continue;
    int n = Search(d, out var w);
    if (n > 0) Console.WriteLine($"block ${sb:X2}:{x:X4} ({d.Length} bytes): {n} tilemap pieces, {w}");
}
int raw = Search(rom, out var rw);
Console.WriteLine($"raw ROM: {raw} tilemap pieces {rw}");

// dump BG2 as a grid of entries for reading
if (args.Length > 8)
    using (var f = new StreamWriter(args[8]))
        foreach (var (name, b, w, h) in layers)
        {
            f.WriteLine(name);
            for (int y = 0; y < h; y++) f.WriteLine($"{y,2}: " + string.Join(" ", Enumerable.Range(0, w).Select(x => Entry(b, w, x, y).ToString("X4"))));
        }
