// stage3-map.cs: M5 step 12b research. Runs stage 3's loader ($00:F4F6) on the ROM and checks its work-RAM blocks against the
// video-memory dumps of captures/stage3-20261101 (vram-<frame>.bin): which block is a map, which the metatiles.
// Map model (ROM read of the stage 3 scroll routine $00:EA7C, the fetch $00:FACA and the copy $00:F0E4): both layers use the
// top-view fetch $00:F864 (16 metatiles per 32-px row) with map words at $7E:8000 + offset (stage 1: $7E:7000), 256-byte
// pages of 8 rows (left half at + $80, right half at + 0, as StageMaps.Stage1), bases $0828 = $22F0 (BG1), $082A = $36F0
// (BG2) from $01:8E4B entry 2; metatile at word * 32 + $B000 + $082E, $082E = $0700 for both layers ($00:EA7C and $01:8E63
// entry 2). For every aligned 4-tile row of a 64x64 tilemap it finds the map rows whose 16 cells expand to the same 64 x 4
// entries.
// Usage: dotnet build tools/analysis/stage3-map.cs -o <dir>
//        dotnet <dir>/stage3-map.dll <rom> <capture dir> [frames...]
// Research aid; outputs are derived from the ROM and are not committed.
#:project ../../src/Axelay.RomTools/Axelay.RomTools.csproj
using Axelay.RomTools;

var rom = SnesRom.Load(args[0]);
string dir = args[1];
var steps = LoadRoutines.Parse(rom, 0x00F4F6, 0x00F5AA);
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
const int Metatiles = 0xB700;

// map row r (0 = $7E:8000's first page row): 16 cells expanded to 4 x 64 entries
ushort[] Row(int r)
{
    var e = new ushort[4 * 64];
    int page = 0x8000 + (r / 8) * 256 + (r % 8) * 16;
    for (int c = 0; c < 16; c++)
    {
        ushort cell = Word(w, c < 8 ? page + 0x80 + c * 2 : page + (c - 8) * 2);
        int mt = (cell & 0x7FF) * 32 + Metatiles;
        bool mirror = (cell & 0x8000) != 0, flip = (cell & 0x4000) != 0;
        ushort toggle = (ushort)((flip ? 0x8000 : 0) | (mirror ? 0x4000 : 0));
        for (int y = 0; y < 4; y++)
            for (int k = 0; k < 4; k++)
                e[y * 64 + c * 4 + k] = (ushort)(Word(w, mt + ((flip ? 3 - y : y) * 4 + (mirror ? 3 - k : k)) * 2) ^ toggle);
    }
    return e;
}

int rows = (0xB700 - 0x8000) / 32;
var all = Enumerable.Range(0, rows).Select(Row).ToArray();
var frames = args.Length > 2 ? args[2..].Select(int.Parse) : Directory.GetFiles(dir, "vram-*.bin").Select(f => int.Parse(Path.GetFileNameWithoutExtension(f)[5..])).Order();
foreach (var (name, vramWord) in new[] { ("BG1", 0x0000), ("BG2", 0x1000) })
{
    Console.WriteLine($"{name}: tilemap word ${vramWord:X4} (64x64), map rows 0-{rows - 1} from $7E:8000, metatiles ${Metatiles:X4}");
    foreach (int f in frames)
    {
        var v = File.ReadAllBytes(Path.Combine(dir, $"vram-{f}.bin"));
        ushort T(int x, int y) // 64x64: screens 0-3 of 32x32
        {
            int screen = (x / 32) + (y / 32) * 2, a = vramWord + screen * 0x400 + (y % 32) * 32 + (x % 32);
            return Word(v, a * 2);
        }
        var parts = new List<string>();
        int matched = 0;
        for (int tr = 0; tr < 16; tr++)
        {
            var t = new ushort[4 * 64];
            for (int y = 0; y < 4; y++)
                for (int x = 0; x < 64; x++) t[y * 64 + x] = T(x, tr * 4 + y);
            var hits = Enumerable.Range(0, rows).Where(r => all[r].AsSpan().SequenceEqual(t)).ToList();
            if (hits.Count > 0) matched++;
            parts.Add(hits.Count == 0 ? "-" : hits.Count > 3 ? $"{hits[0]}+{hits.Count - 1}" : string.Join("/", hits));
        }
        Console.WriteLine($"  {f}: {matched}/16  {string.Join(" ", parts)}");
    }
}
