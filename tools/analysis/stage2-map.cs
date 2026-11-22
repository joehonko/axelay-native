// stage2-map.cs: M5 step 2 research. Runs stage 2's loader ($00:F451) on the ROM and checks its work-RAM blocks against the
// video-memory dumps of captures/stage2-20261025 (vram-<frame>.bin): which block is a map, which the metatiles.
// Map model (ROM read of $00:C3E5 / $00:F0E4 with the stage 2 scroll routine $00:E9B2): map word at $7E:8000 + base + X,
// X = (c >> 6) * 128 + (c & 7) * 16 + ((c >> 3) & 7) * 2 for fetch counter c (bits 0-2 metatile row, 3-5 column in a page of
// 8x8 metatiles, 6+ page); metatile at word * 32 + $B000 + $082E; bit 15 mirror, bit 14 flip.
// For every aligned 4x4 block column of a tilemap it finds the map columns whose 8 cells expand to the same 32 entries.
// Usage: dotnet build tools/analysis/stage2-map.cs -o <dir>
//        dotnet <dir>/stage2-map.dll <rom> <capture dir> [frames...]
// Research aid; outputs are derived from the ROM and are not committed.
#:project ../../src/Axelay.RomTools/Axelay.RomTools.csproj
using Axelay.RomTools;

var rom = SnesRom.Load(args[0]);
string dir = args[1];
var steps = LoadRoutines.Parse(rom, 0x00F451, 0x00F4F6);
foreach (var s in steps)
    if (s is LoadRoutines.Decompress d)
    {
        var r = Lz.Decompress(rom, d.SourceBank, d.Source);
        Console.WriteLine($"${d.SourceBank:X2}:{d.Source:X4} -> ${d.DestinationBank:X2}:{d.Destination:X4} .. ${d.Destination + r.Data.Length - 1:X4} (${r.Data.Length:X} bytes)");
    }
    else if (s is LoadRoutines.Upload u) Console.WriteLine($"upload ${u.SourceBank:X2}:{u.Source:X4} ${u.ByteCount:X} bytes to VRAM word ${u.VramWord:X4}");
var memory = new LoadedMemory();
LoadRoutines.Run(rom, steps, memory);
var w = memory.Wram7E;
ushort Word(byte[] b, int a) => (ushort)(b[a & 0xFFFF] | b[(a + 1) & 0xFFFF] << 8);

ushort[] Column(int mapBase, int tableStart, int column)
{
    // 8 metatiles of one map column expanded to 16 x 4 entries (tile rows 0-31 x columns 0-3)
    var e = new ushort[32 * 4];
    for (int row = 0; row < 8; row++)
    {
        int c = (column / 8) * 64 + (column % 8) * 8 + row;
        int x = (c >> 6) * 128 + (c & 7) * 16 + ((c >> 3) & 7) * 2;
        ushort cell = Word(w, mapBase + x);
        int mt = (cell & 0x7FF) * 32 + tableStart;
        bool mirror = (cell & 0x8000) != 0, flip = (cell & 0x4000) != 0;
        ushort toggle = (ushort)((flip ? 0x8000 : 0) | (mirror ? 0x4000 : 0));
        for (int r = 0; r < 4; r++)
            for (int k = 0; k < 4; k++)
                e[(row * 4 + r) * 4 + k] = (ushort)(Word(w, mt + ((flip ? 3 - r : r) * 4 + (mirror ? 3 - k : k)) * 2) ^ toggle);
    }
    return e;
}

var frames = args.Length > 2 ? args[2..].Select(int.Parse) : Directory.GetFiles(dir, "vram-*.bin").Select(f => int.Parse(Path.GetFileNameWithoutExtension(f)[5..])).Order();
foreach (var (name, vramWord, mapBase, tableStart, columns) in new[] { ("BG1@3800", 0x3800, 0x8000, 0xB000, 256), ("BG2", 0x4000, 0x8F80, 0xC6E0, 256), ("BG1@4800", 0x4800, 0x8000, 0xB000, 256) })
{
    var cols = Enumerable.Range(0, columns).Select(c => Column(mapBase, tableStart, c)).ToArray();
    Console.WriteLine($"{name}: tilemap word ${vramWord:X4}, map ${mapBase:X4}, metatiles ${tableStart:X4}");
    foreach (int f in frames)
    {
        var v = File.ReadAllBytes(Path.Combine(dir, $"vram-{f}.bin"));
        var parts = new List<string>();
        for (int tc = 0; tc < 16; tc++)
        {
            var t = new ushort[128];
            for (int y = 0; y < 32; y++)
                for (int k = 0; k < 4; k++)
                {
                    int x = tc * 4 + k, screen = x / 32;
                    t[y * 4 + k] = Word(v, (vramWord + screen * 0x400 + y * 32 + x % 32) * 2);
                }
            var hits = Enumerable.Range(0, columns).Where(c => cols[c].AsSpan().SequenceEqual(t)).ToList();
            int best = -1, bestCount = -1;
            for (int c = 0; c < columns; c++) { int n = 0; for (int i = 0; i < 128; i++) if (cols[c][i] == t[i]) n++; if (n > bestCount) { bestCount = n; best = c; } }
            if (Environment.GetEnvironmentVariable("DIFF") == "1" && hits.Count == 0 && bestCount > 64)
                Console.WriteLine($"    col {tc} vs {best}: " + string.Join(" ", Enumerable.Range(0, 128).Where(i => cols[best][i] != t[i]).Select(i => $"y{i / 4}x{i % 4}:{cols[best][i]:X4}>{t[i]:X4}")));
            parts.Add(hits.Count > 0 ? string.Join("/", hits.Take(3)) : $"~{best}:{bestCount}");
        }
        Console.WriteLine($"  {f}: {string.Join(" ", parts)}");
    }
}
