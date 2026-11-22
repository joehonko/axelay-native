#:project ../../src/Axelay.RomTools/Axelay.RomTools.csproj
// sound-lists.cs: reads Axelay's sound-set lists (bank $01, read by $00:80A8 / $00:8406 / $00:8549 / $00:859A) and rebuilds
// the sound-chip memory they write, then compares it with a captured image (log-sound.lua's -<n>-spcram.bin).
// Usage: dotnet build tools/analysis/sound-lists.cs -o <dir>; dotnet <dir>/sound-lists.dll <rom> callers
//        dotnet <dir>/sound-lists.dll <rom> list <hex list address> [captured spcram.bin] [base spcram.bin]
// List format (static reading, research aid): a header word ($0002 in all lists seen), then entries until $FFFF:
//   $FFFE, dest word, 24-bit source, size word (9 bytes): raw bytes sent as they are ($00:8549);
//   dest word, 24-bit source (5 bytes): the source is a RingLz stream ($00:859A -> $00:866C).
using Axelay.RomTools;

var rom = SnesRom.Load(args[0]);
var b = rom.Bytes;
int Off(int bank, int addr) => SnesRom.Offset(bank, addr);

if (args[1] == "callers")
{
    // JSL $00:80A8 / $00:8115 / $00:809A preceded (within 12 bytes) by LDX #imm16
    foreach (var (name, target) in new[] { ("80A8", 0x80A8), ("8115", 0x8115), ("809A", 0x809A), ("8137", 0x8137) })
        for (int i = 0; i + 4 <= b.Length; i++)
            if (b[i] == 0x22 && (b[i + 1] | b[i + 2] << 8) == target && b[i + 3] == 0)
            {
                string ldx = "";
                for (int k = i - 3; k >= Math.Max(0, i - 14); k--)
                    if (b[k] == 0xA2) { ldx = $"LDX #${b[k + 1] | b[k + 2] << 8:X4}"; break; }
                int bank = i / 0x8000, addr = 0x8000 + i % 0x8000;
                Console.WriteLine($"JSL {name} at ${bank:X2}:{addr:X4}  {ldx}");
            }
    return;
}

int list = Convert.ToInt32(args[2], 16);
int p = Off(1, list);
int kind = b[p] | b[p + 1] << 8;
p += 2;
Console.WriteLine($"list $01:{list:X4} header {kind:X4}");
var image = args.Length > 4 ? File.ReadAllBytes(args[4]) : new byte[0x10000];
var written = new bool[0x10000];
while (true)
{
    int w = b[p] | b[p + 1] << 8;
    if (w == 0xFFFF) break;
    if (w == 0xFFFE)
    {
        int dest = b[p + 2] | b[p + 3] << 8;
        int src = b[p + 4] | b[p + 5] << 8 | b[p + 6] << 16;
        int size = b[p + 7] | b[p + 8] << 8;
        Console.WriteLine($"  raw  dest {dest:X4} src {src:X6} size {size:X4}");
        int s = Off(src >> 16, src & 0xFFFF);
        for (int i = 0; i < size; i++) { image[(dest + i) & 0xFFFF] = b[s + i]; written[(dest + i) & 0xFFFF] = true; }
        p += 9;
    }
    else
    {
        int src = b[p + 2] | b[p + 3] << 8 | b[p + 4] << 16;
        var r = RingLz.Decompress(rom, src >> 16, src & 0xFFFF);
        Console.WriteLine($"  lz   dest {w:X4} src {src:X6} packed {r.CompressedLength:X4} -> {r.Data.Length:X4}");
        for (int i = 0; i < r.Data.Length; i++) { image[(w + i) & 0xFFFF] = r.Data[i]; written[(w + i) & 0xFFFF] = true; }
        p += 5;
    }
}
if (args.Length > 3)
{
    var cap = File.ReadAllBytes(args[3]);
    int n = 0, diff = 0, first = -1;
    for (int a = 0; a < 0x10000; a++)
        if (written[a]) { n++; if (cap[a] != image[a]) { diff++; if (first < 0) first = a; } }
    Console.WriteLine($"written {n:X} bytes, differ {diff:X}" + (first >= 0 ? $" (first at {first:X4})" : ""));
    if (args.Length > 4)
    {
        int all = 0, f2 = -1;
        for (int a = 0; a < 0x10000; a++) if (cap[a] != image[a]) { all++; if (f2 < 0) f2 = a; }
        Console.WriteLine($"whole image on base: differ {all:X}" + (f2 >= 0 ? $" (first at {f2:X4})" : ""));
    }
}
