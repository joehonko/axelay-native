// stage5-map.cs: M5 step 12w research. Runs stage 5's loader ($00:F640, entry 4 of the table at $00:F3A0) on the ROM and checks its
// work-RAM blocks against the video-memory dumps of captures/stage5-20261108 (vram-<frame>.bin): which block is a map, which the
// metatiles. Stage 5's BG1 and BG2 tilemaps are 32 tiles wide and 64 high (words $0000 and $0800, picture rows: doubleHeight, not
// doubleWidth); the model tried is stage 1's BG2: 8 metatiles per row, 16-byte rows linear in memory, metatile 4x4 entries at
// number * 32 + the table. For every aligned 4-tile row of each tilemap it finds the map rows (of the block given) whose 8 cells
// expand to the same 32 x 4 entries.
// Usage: dotnet build tools/analysis/stage5-map.cs -o <dir>
//        dotnet <dir>/stage5-map.dll <rom> <capture dir> [frames...]
// Research aid; outputs are derived from the ROM and are not committed.
#:project ../../src/Axelay.RomTools/Axelay.RomTools.csproj
using Axelay.RomTools;

var rom = SnesRom.Load(args[0]);
string dir = args[1];
var steps = LoadRoutines.Parse(rom, 0x00F640, 0x00F6C7);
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
const int Metatiles = 0xB000;

ushort[] Row(int addr)
{
    var e = new ushort[4 * 32];
    for (int c = 0; c < 8; c++)
    {
        ushort cell = Word(w, addr + c * 2);
        int mt = (cell & 0x7FF) * 32 + Metatiles;
        bool mirror = (cell & 0x8000) != 0, flip = (cell & 0x4000) != 0;
        ushort toggle = (ushort)((flip ? 0x8000 : 0) | (mirror ? 0x4000 : 0));
        for (int y = 0; y < 4; y++)
            for (int k = 0; k < 4; k++)
                e[y * 32 + c * 4 + k] = (ushort)(Word(w, mt + ((flip ? 3 - y : y) * 4 + (mirror ? 3 - k : k)) * 2) ^ toggle);
    }
    return e;
}

int rows = (0xB000 - 0x8000) / 16;
var all = Enumerable.Range(0, rows).Select(r => Row(0x8000 + r * 16)).ToArray();
var frames = args.Length > 2 ? args[2..].Select(int.Parse) : Directory.GetFiles(dir, "vram-*.bin").Select(f => int.Parse(Path.GetFileNameWithoutExtension(f)[5..])).Order();
foreach (var (name, vramWord) in new[] { ("BG1", 0x0000), ("BG2", 0x0800) })
{
    Console.WriteLine($"{name}: tilemap word ${vramWord:X4} (32x64), map rows 0-{rows - 1} (16 bytes) from $7E:8000, metatiles ${Metatiles:X4}");
    foreach (int f in frames)
    {
        var v = File.ReadAllBytes(Path.Combine(dir, $"vram-{f}.bin"));
        ushort T(int x, int y) => Word(v, (vramWord + (y / 32) * 0x400 + (y % 32) * 32 + x) * 2);
        var parts = new List<string>();
        int matched = 0;
        for (int tr = 0; tr < 16; tr++)
        {
            var t = new ushort[4 * 32];
            for (int y = 0; y < 4; y++)
                for (int x = 0; x < 32; x++) t[y * 32 + x] = T(x, tr * 4 + y);
            var hits = Enumerable.Range(0, rows).Where(r => all[r].AsSpan().SequenceEqual(t)).ToList();
            if (hits.Count > 0) matched++;
            parts.Add(hits.Count == 0 ? "-" : hits.Count > 3 ? $"{hits[0]}+{hits.Count - 1}" : string.Join("/", hits));
        }
        Console.WriteLine($"  {f}: {matched}/16  {string.Join(" ", parts)}");
    }
}

// BG tiles: the loader's upload ($7F:8000, $8000 bytes to VRAM word $1000 = byte $2000) against the dumps, per 16 tiles.
Console.WriteLine("BG tiles (VRAM word $1000 on, 1024 tiles of 32 bytes) of the model against each dump: tiles equal / loaded (0-811):");
foreach (int f in frames)
{
    var v = File.ReadAllBytes(Path.Combine(dir, $"vram-{f}.bin"));
    var bad = new List<int>();
    for (int t = 0; t < 1024; t++)
        if (!v.AsSpan(0x2000 + t * 32, 32).SequenceEqual(memory.Vram.AsSpan(0x2000 + t * 32, 32))) bad.Add(t);
    int firstBad = bad.FirstOrDefault(-1);
    // ranges of differing tiles
    var ranges = new List<string>();
    for (int i = 0; i < bad.Count;) { int j = i; while (j + 1 < bad.Count && bad[j + 1] == bad[j] + 1) j++; ranges.Add(bad[i] == bad[j] ? $"{bad[i]}" : $"{bad[i]}-{bad[j]}"); i = j + 1; }
    Console.WriteLine($"  {f}: {1024 - bad.Count} equal; differ: {string.Join(",", ranges)}");
}

// Sprite tiles (VRAM words $6000-$7FFF = bytes $C000-$FFFF; tile n at $C000 + 32 n) of the setup model against the dumps, per range.
var model = Stage5Setup.LoadMemory(rom);
Console.WriteLine("sprite tiles 0-511, model (setup + loader) against each dump; differing tile ranges:");
foreach (int f in frames)
{
    var v = File.ReadAllBytes(Path.Combine(dir, $"vram-{f}.bin"));
    var bad = new List<int>();
    for (int t = 0; t < 512; t++)
        if (!v.AsSpan(0xC000 + t * 32, 32).SequenceEqual(model.Vram.AsSpan(0xC000 + t * 32, 32))) bad.Add(t);
    var ranges = new List<string>();
    for (int i = 0; i < bad.Count;) { int j = i; while (j + 1 < bad.Count && bad[j + 1] == bad[j] + 1) j++; ranges.Add(bad[i] == bad[j] ? $"{bad[i]}" : $"{bad[i]}-{bad[j]}"); i = j + 1; }
    Console.WriteLine($"  {f}: {512 - bad.Count} equal; differ: {string.Join(",", ranges)}");
}

// Sprite tiles 136-143 and 152-159: the leftovers of stage 4's setup ($12:EF32: tiles 136-143 from +0, 152-191 from +$200)?
{
    var s4 = Lz.Decompress(rom, Stage4Setup.SpriteTilesBlock >> 16, Stage4Setup.SpriteTilesBlock & 0xFFFF).Data;
    foreach (int f in frames.Take(2))
    {
        var v = File.ReadAllBytes(Path.Combine(dir, $"vram-{f}.bin"));
        bool a = v.AsSpan(0xC000 + 136 * 32, 8 * 32).SequenceEqual(s4.AsSpan(0, 8 * 32));
        bool b = v.AsSpan(0xC000 + 152 * 32, 8 * 32).SequenceEqual(s4.AsSpan(0x200, 8 * 32));
        Console.WriteLine($"  {f}: tiles 136-143 = stage 4's block + 0: {a}; tiles 152-159 = stage 4's block + $200: {b}");
    }
}

// Palette: request 0 + stage list (index 4) against the c rows of stage 4's segment 32 accumulated to frame 82,700.
{
    var pal = new byte[512];
    Palettes.Apply(pal, Palettes.ReadList(rom, Palettes.RequestList(rom, 0)));
    Palettes.Apply(pal, Palettes.ReadList(rom, Palettes.StageList(rom, 4)));
    Console.WriteLine($"stage list index 4 = $01:{Palettes.StageList(rom, 4):X4}");
    var cap = new int[256];
    foreach (var line in File.ReadLines(Path.Combine(args[1], "stage-32.csv")))
    {
        if (!line.StartsWith("c,")) continue;
        var parts = line.Split(',');
        if (int.Parse(parts[1]) > int.Parse(Environment.GetEnvironmentVariable("PALFRAME") ?? "82700")) break;
        foreach (var item in parts[2].Split(' ', StringSplitOptions.RemoveEmptyEntries)) { var kv = item.Split(':'); cap[int.Parse(kv[0])] = Convert.ToInt32(kv[1], 16); }
    }
    var diff = Enumerable.Range(0, 256).Where(c => Palettes.Colour(pal, c) != cap[c]).ToList();
    Console.WriteLine($"differing colours at 82,700: {string.Join(" ", diff)}");
    foreach (int c in diff.Take(40)) Console.Write($"{c}:{Palettes.Colour(pal, c):X4}/{cap[c]:X4} ");
    Console.WriteLine();
}
