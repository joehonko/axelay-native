// stage6-map.cs: M5 step 12ag research. Runs stage 6's common loads, setup ($00:E0BC) and loader ($00:F6C7) on the ROM, prints
// every block and upload, and compares the results with the video-memory dumps of captures/stage6-20261113 (vram-<frame>.bin).
// Usage: dotnet build tools/analysis/stage6-map.cs -o <dir>;  dotnet <dir>/stage6-map.dll <rom> <capture dir> [frames...]
// Research aid; outputs are derived from the ROM and are not committed.
#:project ../../src/Axelay.RomTools/Axelay.RomTools.csproj
using Axelay.RomTools;

var rom = SnesRom.Load(args[0]);
string dir = args[1];
var memory = new LoadedMemory();
foreach (var (a, b) in new[] { (0x00B730, 0x00B75B), (0x00DD13, 0x00DD33), (0x00DD51, 0x00DD8E), (0x00E0C1, 0x00E169), (0x00F6DF, 0x00F73D), (0x00F755, 0x00F76C) })
{
    var steps = LoadRoutines.Parse(rom, a, b);
    foreach (var s in steps)
        if (s is LoadRoutines.Decompress d)
        {
            var r = Lz.Decompress(rom, d.SourceBank, d.Source);
            Console.WriteLine($"${d.SourceBank:X2}:{d.Source:X4} -> ${d.DestinationBank:X2}:{d.Destination:X4} .. ${d.Destination + r.Data.Length - 1:X4} (${r.Data.Length:X} bytes)");
        }
        else if (s is LoadRoutines.Upload u) Console.WriteLine($"upload ${u.SourceBank:X2}:{u.Source:X4} ${u.ByteCount:X} bytes to VRAM word ${u.VramWord:X4}");
    LoadRoutines.Run(rom, steps, memory);
}
var frames = (args.Length > 2 ? args[2..].Select(int.Parse) : Directory.GetFiles(dir, "vram-*.bin").Select(f => int.Parse(Path.GetFileNameWithoutExtension(f)[5..])).Order().Take(6)).ToList();
foreach (int f in frames)
{
    var v = File.ReadAllBytes(Path.Combine(dir, $"vram-{f}.bin"));
    foreach (int tileWord in new[] { 0x1000, 0x2000 })
    {
        int same = 0;
        for (int n = 0; n < 1024; n++)
            if (0x2 * tileWord + 32 * n + 32 <= v.Length && v.AsSpan(2 * tileWord + 32 * n, 32).SequenceEqual(memory.Wram7F.AsSpan(0x8000 + 32 * n, 32))) same++;
        Console.WriteLine($"{f}: BG tiles at word ${tileWord:X4}: {same} of 1024 tiles equal the loader's $7F:8000");
    }
    int ss = 0; for (int n = 0; n < 512; n++) if (!memory.VramWritten.AsSpan(0xC000 + 32 * n, 32).Contains(false) && v.AsSpan(0xC000 + 32 * n, 32).SequenceEqual(memory.Vram.AsSpan(0xC000 + 32 * n, 32))) ss++;
    Console.WriteLine($"     sprite tiles (setup uploads) equal: {ss}");
}

// ---- maps: stage 4's column model (docs/stage4-findings.md section 8); BG1/BG2 candidates ----
var w = memory.Wram7E; Array.Clear(w, 0x9880, 0x160); // the loader's second fill (MVN at $00:F74F)
ushort Word(byte[] b, int a) => (ushort)(b[a & 0xFFFF] | b[(a + 1) & 0xFFFF] << 8);
ushort[] Column(int mapBase, int column)
{
    var e = new ushort[64 * 4];
    for (int row = 0; row < 16; row++)
    {
        int c = column * 16 + row;
        int x = (c >> 7) * 256 + (c & 15) * 16 + ((c >> 4) & 7) * 2;
        ushort cell = Word(w, 0x8000 + mapBase + x);
        int mt = (cell & 0x7FF) * 32 + 0xB000;
        bool mirror = (cell & 0x8000) != 0, flip = (cell & 0x4000) != 0;
        ushort toggle = (ushort)((flip ? 0x8000 : 0) | (mirror ? 0x4000 : 0));
        for (int r = 0; r < 4; r++)
            for (int k = 0; k < 4; k++)
                e[(row * 4 + r) * 4 + k] = (ushort)(Word(w, mt + ((flip ? 3 - r : r) * 4 + (mirror ? 3 - k : k)) * 2) ^ toggle);
    }
    return e;
}
foreach (var (name, vramWord, width) in new[] { ("BG1", 0x0000, 64), ("BG2", 0x1000, 64) })
foreach (int mapBase in new[] { 0x0000, 0x0F80, 0x1000 })
{
    int columns = 96;
    var cols = Enumerable.Range(0, columns).Select(c => Column(mapBase, c)).ToArray();
    Console.WriteLine($"{name}: tilemap word ${vramWord:X4}, map + ${mapBase:X4}");
    foreach (int f in frames.Take(2))
    {
        var v = File.ReadAllBytes(Path.Combine(dir, $"vram-{f}.bin"));
        var parts = new List<string>();
        for (int tc = 0; tc < width / 4; tc++)
        {
            var t = new ushort[256];
            for (int y = 0; y < 64; y++)
                for (int k = 0; k < 4; k++)
                {
                    int x = tc * 4 + k, screen = (x / 32) + (y / 32) * (width / 32);
                    t[y * 4 + k] = Word(v, (vramWord + screen * 0x400 + (y % 32) * 32 + x % 32) * 2);
                }
            var hits = Enumerable.Range(0, columns).Where(c => cols[c].AsSpan().SequenceEqual(t)).ToList();
            int best = -1, bestCount = -1;
            for (int c = 0; c < columns; c++) { int n = 0; for (int i = 0; i < 256; i++) if (cols[c][i] == t[i]) n++; if (n > bestCount) { bestCount = n; best = c; } }
            parts.Add(hits.Count > 0 ? string.Join("/", hits.Take(3)) : $"~{best}:{bestCount}");
        }
        Console.WriteLine($"  {f}: {string.Join(" ", parts)}");
    }
}

// ---- BG3: the HUD font ($5000), tiles 224-255 and the map rows 4-35 the setup uploads ----
foreach (int f in frames.Take(3))
{
    var v = File.ReadAllBytes(Path.Combine(dir, $"vram-{f}.bin"));
    int tilesSame = 0, mapSame = 0;
    for (int i = 0; i < 0x2000; i++) if (memory.VramWritten[2 * 0x5000 + i] && v[2 * 0x5000 + i] == memory.Vram[2 * 0x5000 + i]) tilesSame++;
    int written = Enumerable.Range(0, 0x2000).Count(i => memory.VramWritten[2 * 0x5000 + i]);
    int mapWritten = Enumerable.Range(0, 0x800).Count(i => memory.VramWritten[2 * 0x5880 + i]);
    for (int i = 0; i < 0x800; i++) if (memory.VramWritten[2 * 0x5880 + i] && v[2 * 0x5880 + i] == memory.Vram[2 * 0x5880 + i]) mapSame++;
    Console.WriteLine($"{f}: BG3 tile area bytes written by the loads {written}, equal in the dump {tilesSame}; map rows 4-35 {mapWritten}, equal {mapSame}");
}

// ---- which BG tiles differ from the loader's ----
foreach (int f in frames.Take(1))
{
    var v = File.ReadAllBytes(Path.Combine(dir, $"vram-{f}.bin"));
    var bad = Enumerable.Range(0, 768).Where(n => !v.AsSpan(2 * 0x2000 + 32 * n, 32).SequenceEqual(memory.Wram7F.AsSpan(0x8000 + 32 * n, 32))).ToList();
    Console.WriteLine($"{f}: BG tiles 0-767 differing ({bad.Count}): {string.Join(",", bad)}");
    var vb = Enumerable.Range(0, 0x10000).Where(i => memory.VramWritten[i] && i < 0xC000 && (i < 0x4000 || i >= 0xA000) && v[i] != memory.Vram[i]).ToList();
    Console.WriteLine($"   other bytes differing outside the BG tile area: {vb.Count} {(vb.Count > 0 ? $"first ${vb[0]:X4}" : "")}");
}
