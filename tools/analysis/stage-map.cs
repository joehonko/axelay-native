// stage-map.cs: M1 stage-layout research. Rebuilds stage 1's map layers from the ROM and checks them against a headless
// capture (tools/mesen/log-map-position.lua): work-RAM copies of the stage data and copies of the BG1/BG2 tilemaps.
// Format (docs/stage-data-findings.md): map word = metatile number (bits 0-10) | bit 14 vertical flip | bit 15 horizontal
// mirror; metatile = 4x4 tilemap entries (32 bytes) at (number * 32 + K) in bank $7E; maps are rows of 8 words.
// Steps: (1) decompress the blocks named by the stage 1 loader ($00:F3AC) into an image of $7E:7000-$EBBF and compare it
// with every RAM copy; (2) per layer, find the metatile table start K (two candidates) and match every aligned 4-row block row of every
// tilemap copy to a map row; (3) optionally render both map layers to PNG with tiles and palettes from a VRAM snapshot.
// Usage: dotnet build tools/analysis/stage-map.cs -o <dir>
//        dotnet <dir>/stage-map.dll <rom> <capture dir> [<snapshot prefix> <out dir>]
//   capture dir holds mappos-*.csv, region-*-<n>.bin, vram-*-<n>.bin; snapshot prefix as for render-bg.cs.
// Research aid; outputs are derived from the ROM and are not committed.
using System.IO.Compression;

var rom = File.ReadAllBytes(args[0]);
string dir = args[1];
int Off(int bank, int addr) => (bank & 0x7F) * 0x8000 + (addr - 0x8000);

byte[] Decode(int ip)
{
    var o = new List<byte>(); int flag = 0, left = 1;
    int Bit() { if (--left == 0) { flag = rom[ip++]; left = 8; } int b = (flag >> 7) & 1; flag = (flag << 1) & 0xFF; return b; }
    while (true)
    {
        if (Bit() == 1) { o.Add(rom[ip++]); continue; }
        int dist, len;
        if (Bit() == 0) { int c1 = Bit(), c2 = Bit(); len = (c1 << 1 | c2) + 2; dist = 256 - rom[ip++]; }
        else
        {
            int b0 = rom[ip], b1 = rom[ip + 1]; ip += 2; dist = 0x10000 - ((((b0 << 8) | b1) >> 3) | 0xE000);
            int k = b1 & 7;
            if (k != 0) len = k + 2; else { int b3 = rom[ip++]; if (b3 == 0) return o.ToArray(); len = b3 + 1; }
        }
        for (int i = 0; i < len; i++) o.Add(o[^dist]);
    }
}

// ---- (1) ROM image of $7E:7000-$EBBF from the loader's calls (LDX #src; LDA #bank; XBA; LDY #dst; LDA #$7E; JSL $00:8922) ----
const int RegionStart = 0x7000, RegionEnd = 0xEBC0;
var image = new byte[RegionEnd - RegionStart];
for (int p = Off(0x00, 0xF3AC); rom[p] != 0x6B; p++)          // until RTL
{
    if (!(rom[p] == 0xA2 && rom[p + 3] == 0xA9 && rom[p + 5] == 0xEB && rom[p + 6] == 0xA0 && rom[p + 9] == 0xA9 && rom[p + 11] == 0x22)) continue;
    int src = rom[p + 1] | rom[p + 2] << 8, bank = rom[p + 4], dst = rom[p + 7] | rom[p + 8] << 8, dbank = rom[p + 10];
    if (dbank != 0x7E) continue;
    var d = Decode(Off(bank, src));
    for (int i = 0; i < d.Length && dst + i < RegionEnd; i++) image[dst + i - RegionStart] = d[i];
    Console.WriteLine($"loader: ${bank:X2}:{src:X4} -> $7E:{dst:X4} ({d.Length} bytes)");
}

string csv = Directory.GetFiles(dir, "mappos-*.csv").Single();
string stamp = Path.GetFileNameWithoutExtension(csv)["mappos-".Length..];
var dumpFrames = File.ReadLines(csv).Where(l => l.StartsWith("d,")).Select(l => l.Split(',')).ToDictionary(p => int.Parse(p[2]), p => int.Parse(p[1]));
int W(byte[] b, int a) => b[a] | b[a + 1] << 8;

Console.WriteLine("\nRAM copies vs ROM image (differences as word XOR patterns, by address range):");
byte[]? firstRam = null;   // the RAM copy used for voting and rendering: copy 2 (copy 1 can hold the previous screen's data)
foreach (var n in dumpFrames.Keys.OrderBy(k => k))
{
    var ram = File.ReadAllBytes(Path.Combine(dir, $"region-{stamp}-{n}.bin"));
    if (n == 2) firstRam = ram;
    var diffs = new SortedDictionary<int, (int min, int max, int count)>();
    for (int a = 0; a < ram.Length; a += 2)
    {
        int x = W(ram, a) ^ W(image, a);
        if (x == 0) continue;
        diffs[x] = diffs.TryGetValue(x, out var v) ? (v.min, a + RegionStart, v.count + 1) : (a + RegionStart, a + RegionStart, 1);
    }
    Console.WriteLine($"  copy {n} (frame {dumpFrames[n]}): " + (diffs.Count == 0 ? "identical" :
        string.Join("; ", diffs.OrderByDescending(d => d.Value.count).Take(4).Select(d => $"XOR {d.Key:X4} x{d.Value.count} in ${d.Value.min:X4}-${d.Value.max:X4}")) + (diffs.Count > 4 ? $"; {diffs.Count} patterns" : "")));
}

// ---- (2) tilemap copies vs map rows ----
var layers = new[] { (name: "BG1", word: 0x0000, w: 64, h: 64, mapFrom: 0x7800, mapTo: 0x9600), (name: "BG2", word: 0x1000, w: 32, h: 64, mapFrom: 0x9600, mapTo: 0xAF80) };
int[] Metatile(byte[] reg, int addr, int flip)   // 16 entries as the fetcher writes them, flip = word >> 14
{
    var t = new int[16];
    for (int i = 0; i < 16; i++)
    {
        int r = i / 4, c = i % 4;
        if ((flip & 1) != 0) r = 3 - r;             // vertical flip: rows reversed
        if ((flip & 2) != 0) c = 3 - c;             // horizontal mirror: columns reversed
        int a = ((addr + (r * 4 + c) * 2) & 0xFFFF) - RegionStart;
        int e = a >= 0 && a + 1 < reg.Length ? W(reg, a) : -1;
        t[i] = e < 0 ? -1 : e ^ (flip == 1 ? 0x8000 : flip == 2 ? 0x4000 : flip == 3 ? 0xC000 : 0);
    }
    return t;
}
int[] Block(byte[] vram, int word, int w, int bx, int by)
{
    var t = new int[16];
    for (int i = 0; i < 16; i++)
    {
        int x = bx + i % 4, y = by + i / 4, screen = x / 32 + (y / 32) * (w / 32);
        int a = (word + screen * 1024 + (y % 32) * 32 + x % 32) * 2;
        t[i] = vram[a] | vram[a + 1] << 8;
    }
    return t;
}

foreach (var (name, word, w, h, mapFrom, mapTo) in layers)
{
    // K (metatile table start) and row alignment: tried on one tilemap copy (STAGEMAP_COPY, default 10, mid-run)
    var firstVram = File.ReadAllBytes(Path.Combine(dir, $"vram-{stamp}-{Environment.GetEnvironmentVariable("STAGEMAP_COPY") ?? "10"}.bin"));
    // choose K and the vertical alignment of metatile rows in the tilemap (0-3) by trying the candidates on that copy
    int RowMatches(byte[] vram, byte[] ram, int k, int by, int half)
    {
        var want = Enumerable.Range(0, 8).Select(c => Block(vram, word, w, half * 32 + c * 4, by)).ToArray();
        for (int m = mapFrom; m + 16 <= mapTo; m += 16)
        {
            bool ok = true;
            for (int c = 0; c < 8 && ok; c++) { int v = W(ram, m - RegionStart + c * 2); ok = Metatile(ram, (v & 0x7FF) * 32 + k, v >> 14).SequenceEqual(want[c]); }
            if (ok) return m;
        }
        return -1;
    }
    int K = 0, align = 0, best = -1;
    var forced = Environment.GetEnvironmentVariable("STAGEMAP_K");   // optional: comma-separated hex K values to try instead of the votes
    // candidates: the two table starts the fetch code can produce with the logged $082E values ($FF80 + $B000, $2F80 + $B000)
    var cands = forced != null ? forced.Split(",").Select(s => Convert.ToInt32(s, 16)) : new[] { 0xAF80, 0xDF80 };
    foreach (var cand in cands)
        for (int al = 0; al < 4; al++)
        {
            int score = 0;
            for (int by = al; by + 4 <= h; by += 4) if (RowMatches(firstVram, firstRam!, cand, by, 0) >= 0) score++;
            Console.WriteLine($"  try K=${cand:X4} align {al}: {score} rows");
            if (score > best) { best = score; K = cand; align = al; }
        }
    Console.WriteLine($"\n{name}: metatile base K = ${K:X4}, metatile rows start at tilemap row {align} (mod 4); {best} left-half rows of the test copy match");

    // match every aligned block row (8 metatiles = 32 columns) of every copy against every map row
    int total = 0, matched = 0, matchedRom = 0;
    var perCopy = new List<string>();
    foreach (var n in dumpFrames.Keys.OrderBy(k => k))
    {
        var vram = File.ReadAllBytes(Path.Combine(dir, $"vram-{stamp}-{n}.bin"));
        var ram = File.ReadAllBytes(Path.Combine(dir, $"region-{stamp}-{n}.bin"));
        var rows = new List<string>();
        for (int by = align; by + 4 <= h; by += 4)
            for (int half = 0; half < w / 32; half++)
            {
                var want = Enumerable.Range(0, 8).Select(c => Block(vram, word, w, half * 32 + c * 4, by)).ToArray();
                if (want.All(b => b.Distinct().Count() == 1 && b[0] == want[0][0])) { rows.Add("="); continue; }   // one flat colour: ambiguous
                total++;
                int hit = -1; bool romOk = false;
                for (int m = mapFrom; m + 16 <= mapTo && hit < 0; m += 16)
                {
                    bool ok = true;
                    for (int c = 0; c < 8 && ok; c++)
                    {
                        int v = W(ram, m - RegionStart + c * 2);
                        ok = Metatile(ram, (v & 0x7FF) * 32 + K, v >> 14).SequenceEqual(want[c]);
                    }
                    if (ok)
                    {
                        hit = m;
                        romOk = Enumerable.Range(0, 8).All(c => { int v = W(image, m - RegionStart + c * 2); return Metatile(image, (v & 0x7FF) * 32 + K, v >> 14).SequenceEqual(want[c]); });
                    }
                }
                if (hit >= 0) { matched++; if (romOk) matchedRom++; }
                rows.Add(hit < 0 ? "----" : $"{hit - RegionStart:X4}");
            }
        perCopy.Add($"  copy {n,2} (frame {dumpFrames[n],5}): {string.Join(" ", rows)}");
    }
    Console.WriteLine($"{name}: {matched}/{total} non-flat block rows match a map row (RAM metatiles); {matchedRom} of those also with the ROM image's metatiles");
    Console.WriteLine($"  map offsets (X from $7E:7000) per tilemap block row{(w == 64 ? ", left half then right half" : "")}:");
    foreach (var l in perCopy) Console.WriteLine(l);

    // ---- (3) render the whole map layer, top of memory first ----
    if (args.Length >= 4)
    {
        var snapVram = File.ReadAllBytes(args[2] + "-vram.bin");
        var cgram = File.ReadAllBytes(args[2] + "-cgram.bin");
        // logical map rows in memory order; BG1 is 64 tiles wide, stored in 256-byte pages: 8 rows of the right half
        // (columns 32-63) then the same 8 rows of the left half (columns 0-31); BG2 is plain 16-byte rows
        int halves = w / 32, rowsN = (mapTo - mapFrom) / (16 * halves), imgW = 256 * halves, imgH = rowsN * 32;
        int RowAddr(int r, int half) => halves == 1 ? mapFrom + r * 16 : mapFrom + (r / 8) * 256 + (half == 0 ? 0x80 : 0) + (r % 8) * 16;
        var rgb = new byte[imgW * imgH * 3];
        for (int r = 0; r < rowsN; r++)
            for (int half = 0; half < halves; half++)
            for (int c = 0; c < 8; c++)
            {
                int v = W(firstRam!, RowAddr(r, half) + c * 2 - RegionStart);
                var mt = Metatile(firstRam!, (v & 0x7FF) * 32 + K, v >> 14);
                for (int i = 0; i < 16; i++)
                {
                    int e = mt[i]; if (e < 0) continue;
                    int tile = e & 0x3FF, pal = (e >> 10) & 7; bool hf = (e & 0x4000) != 0, vf = (e & 0x8000) != 0;
                    for (int py = 0; py < 8; py++) for (int px = 0; px < 8; px++)
                    {
                        int sx = hf ? 7 - px : px, sy = vf ? 7 - py : py;
                        int row = (0x2000 * 2 + tile * 32 + sy * 2) & 0xFFFF, bit = 7 - sx;
                        int ci = ((snapVram[row] >> bit) & 1) | ((snapVram[row + 1] >> bit) & 1) << 1 | ((snapVram[(row + 16) & 0xFFFF] >> bit) & 1) << 2 | ((snapVram[(row + 17) & 0xFFFF] >> bit) & 1) << 3;
                        int col = ci == 0 ? (cgram[0] | cgram[1] << 8) : (cgram[(pal * 16 + ci) * 2] | cgram[(pal * 16 + ci) * 2 + 1] << 8);
                        int x = half * 256 + c * 32 + (i % 4) * 8 + px, y = r * 32 + (i / 4) * 8 + py, o = (y * imgW + x) * 3;
                        rgb[o] = (byte)((col & 31) << 3); rgb[o + 1] = (byte)(((col >> 5) & 31) << 3); rgb[o + 2] = (byte)(((col >> 10) & 31) << 3);
                    }
                }
            }
        string outPath = Path.Combine(args[3], $"stage1-{name}.png");
        WritePng(outPath, rgb, imgW, imgH);
        // quarter-size preview (box average) for a quick look
        int pw = imgW / 4, ph = imgH / 4; var prev = new byte[pw * ph * 3];
        for (int y = 0; y < ph; y++) for (int x = 0; x < pw; x++) for (int ch = 0; ch < 3; ch++)
        {
            int s = 0; for (int dy = 0; dy < 4; dy++) for (int dx = 0; dx < 4; dx++) s += rgb[((y * 4 + dy) * imgW + x * 4 + dx) * 3 + ch];
            prev[(y * pw + x) * 3 + ch] = (byte)(s / 16);
        }
        WritePng(Path.Combine(args[3], $"stage1-{name}-quarter.png"), prev, pw, ph);
        Console.WriteLine($"wrote {outPath} ({imgW}x{imgH}, map ${mapFrom:X4}-${mapTo - 1:X4} in memory order, top = lowest address) and a quarter-size preview");
    }
}

static void WritePng(string path, byte[] rgb, int w, int h)
{
    var raw = new byte[(w * 3 + 1) * h];
    for (int y = 0; y < h; y++) Array.Copy(rgb, y * w * 3, raw, y * (w * 3 + 1) + 1, w * 3);
    using var ms = new MemoryStream();
    using (var z = new ZLibStream(ms, CompressionLevel.Optimal, true)) z.Write(raw, 0, raw.Length);
    using var f = File.Create(path);
    f.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
    void Chunk(string t, byte[] d)
    {
        var len = BitConverter.GetBytes(d.Length); Array.Reverse(len); f.Write(len);
        var td = new byte[4 + d.Length]; System.Text.Encoding.ASCII.GetBytes(t).CopyTo(td, 0); d.CopyTo(td, 4);
        f.Write(td);
        uint crc = 0xFFFFFFFF;
        foreach (var b in td) { crc ^= b; for (int k = 0; k < 8; k++) crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320 : crc >> 1; }
        var cb = BitConverter.GetBytes(~crc); Array.Reverse(cb); f.Write(cb);
    }
    var ihdr = new byte[13];
    var ww = BitConverter.GetBytes(w); Array.Reverse(ww); ww.CopyTo(ihdr, 0);
    var hh = BitConverter.GetBytes(h); Array.Reverse(hh); hh.CopyTo(ihdr, 4);
    ihdr[8] = 8; ihdr[9] = 2;
    Chunk("IHDR", ihdr); Chunk("IDAT", ms.ToArray()); Chunk("IEND", Array.Empty<byte>());
}
