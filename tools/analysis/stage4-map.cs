// stage4-map.cs: M5 step 12m research. Runs stage 4's setup ($00:DF64) and loader ($00:F5AA) on the ROM and checks the work-RAM
// blocks and uploads against the video-memory dumps of captures/stage4-20261107 (vram-<frame>.bin).
// Map model (ROM read of the stage 4 scroll routine $00:EBB2: BG1 through $00:F893, BG2 through $00:FAA4 + $00:F8C6, both with
// the column fetch $00:F76D and the metatile copy $00:F0E4): fetch counter c = column * 16 + row (16 metatile rows = the 64-tile
// height of the tilemaps); map word at $7E:8000 + $082C + (c >> 7) * 256 + (c & 15) * 16 + ((c >> 4) & 7) * 2: pages of 8 columns
// x 16 rows (256 bytes); BG1 $082C = 0, BG2 $082C = $1F00 ($01:8E63 entry 3); metatiles at word * 32 + $B000 ($082E = 0 for both).
// For every aligned 4-tile block column of a tilemap it finds the map columns whose 16 cells expand to the same 64 x 4 entries.
// Usage: dotnet build tools/analysis/stage4-map.cs -o <dir>
//        dotnet <dir>/stage4-map.dll <rom> <capture dir> [frames...]
// Research aid; outputs are derived from the ROM and are not committed.
#:project ../../src/Axelay.RomTools/Axelay.RomTools.csproj
using Axelay.RomTools;

var rom = SnesRom.Load(args[0]);
string dir = args[1];
var memory = new LoadedMemory();
foreach (var (a, b) in new[] { (0x00B730, 0x00B75B), (0x00DD13, 0x00DD33), (0x00DD51, 0x00DD8E), (0x00DF69, 0x00E026), (0x00F5AA, 0x00F640) })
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
var w = memory.Wram7E;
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

var frames = (args.Length > 2 ? args[2..].Select(int.Parse) : Directory.GetFiles(dir, "vram-*.bin").Select(f => int.Parse(Path.GetFileNameWithoutExtension(f)[5..])).Order()).ToList();

// tiles: VRAM word $1000 + 16 n against the loader's $7F:8000 + 32 n; sprite tiles 128-191 and 256-511 against the setup's uploads
foreach (int f in frames)
{
    var v = File.ReadAllBytes(Path.Combine(dir, $"vram-{f}.bin"));
    string Ranges(int firstWord, int count, int bytesPerTile, Func<int, bool> same)
    {
        var bad = Enumerable.Range(0, count).Where(n => !same(n)).ToList();
        if (bad.Count == 0) return "all";
        var parts = new List<string>(); int s0 = bad[0], p = bad[0];
        foreach (int n in bad.Skip(1).Append(int.MaxValue)) { if (n != p + 1) { parts.Add(s0 == p ? $"{s0}" : $"{s0}-{p}"); s0 = n; } p = n; }
        return $"{count - bad.Count} same, differ {string.Join(",", parts.Take(8))}{(parts.Count > 8 ? ",.." : "")}";
    }
    bool SameBytes(int vramByte, byte[] src, int srcByte, int len) => v.AsSpan(vramByte, len).SequenceEqual(src.AsSpan(srcByte, len));
    bool Written(int vramByte, int len) => memory.VramWritten.AsSpan(vramByte, len).IndexOf(false) < 0;
    Console.WriteLine($"{f}: BG tiles 0-1023 {Ranges(0x1000, 1024, 32, n => SameBytes(0x2000 + 32 * n, memory.Wram7F, 0x8000 + 32 * n, 32))}");
    Console.WriteLine($"     sprite tiles 0-511 (setup uploads) {Ranges(0x6000, 512, 32, n => !Written(0xC000 + 32 * n, 32) || SameBytes(0xC000 + 32 * n, memory.Vram, 0xC000 + 32 * n, 32))}");
    Console.WriteLine($"     BG3 tiles 0-255 (font/setup) {Ranges(0x5000, 256, 16, n => !Written(0xA000 + 16 * n, 16) || SameBytes(0xA000 + 16 * n, memory.Vram, 0xA000 + 16 * n, 16))}");
}

foreach (var (name, vramWord, mapBase, width, columns) in new[] { ("BG1", 0x0000, 0x0000, 64, 244), ("BG2", 0x4800, 0x1F00, 32, 36) })
{
    var cols = Enumerable.Range(0, columns).Select(c => Column(mapBase, c)).ToArray();
    Console.WriteLine($"{name}: tilemap word ${vramWord:X4} ({width}x64), map + ${mapBase:X4}");
    foreach (int f in frames)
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

// which map columns are the same (BG2 repeats; BG1's boss arena)
foreach (var (name, mapBase, columns) in new[] { ("BG1", 0x0000, 244), ("BG2", 0x1F00, 36) })
{
    var cols = Enumerable.Range(0, columns).Select(c => Column(mapBase, c)).ToArray();
    var first = Enumerable.Range(0, columns).Select(c => Enumerable.Range(0, c + 1).First(d => cols[d].AsSpan().SequenceEqual(cols[c]))).ToArray();
    Console.WriteLine($"{name} columns, each as its first equal: {string.Join(" ", first.Select((d, c) => d == c ? $"{c}" : $"{c}={d}"))}");
}

// the script's tile loads (08), video copy (07) and ground loads (0A)
foreach (int a in new[] { 0x1C, 0x0F, 0x10, 0x17, 0x16, 0x1B, 0x1D })
{
    var e = TileLoads.Read(rom, a);
    int len = e.Source == 0 ? 0 : TileLoads.Data(rom, e).Length;
    Console.WriteLine($"tile load ${a:X2}: source ${e.Source:X6} buffer ${e.Buffer:X6} -> VRAM word ${e.VramWord:X4}, ${e.Bytes:X} bytes (data ${len:X})");
}
foreach (int a in new[] { 4, 5, 2, 1 })
{
    var e = GroundLoads.Read(rom, a);
    Console.WriteLine($"ground load ${a:X2}: source ${e.Source:X6} -> ${e.Destination:X6}, first tile {GroundLoads.FirstTile(e)}, {(GroundLoads.FirstTile(e) is int t ? GroundLoads.Data(rom, e, t).Length : 0)} bytes");
}

// the enemy tile cycle (sprite tiles 192-225 and 240-241 hold one of stage 1's 13 frames) and the explosions' tiles 226-255
{
    var cycle = EnemyGraphics.Stage1Cycle(rom);
    var expl = Lz.Decompress(rom, SpritePage.ExplosionTilesBlock >> 16, SpritePage.ExplosionTilesBlock & 0xFFFF).Data;
    var line = new List<string>();
    foreach (int f in frames)
    {
        var v = File.ReadAllBytes(Path.Combine(dir, $"vram-{f}.bin"));
        int hit = Enumerable.Range(0, EnemyGraphics.CycleFrames).FirstOrDefault(i =>
            v.AsSpan(0xC000 + 192 * 32, 0x440).SequenceEqual(cycle.AsSpan(i * 0x480, 0x440)) && v.AsSpan(0xC000 + 240 * 32, 0x40).SequenceEqual(cycle.AsSpan(i * 0x480 + 0x440, 0x40)), -1);
        bool ex = v.AsSpan(0xC000 + 226 * 32, 14 * 32).SequenceEqual(expl.AsSpan(0, 14 * 32)) && v.AsSpan(0xC000 + 242 * 32, 14 * 32).SequenceEqual(expl.AsSpan(16 * 32, 14 * 32));
        line.Add($"{f}:{hit}{(ex ? "" : "x")}");
    }
    Console.WriteLine("cycle frame per dump (x = explosion tiles differ): " + string.Join(" ", line));
}
