// mode7-vram.cs: compares a mode-7 picture source with a VRAM dump (M5 step 8, docs/stage2-findings.md section 15).
// Usage: dotnet build tools/analysis/mode7-vram.cs -o <dir>; dotnet <dir>/mode7-vram.dll <rom> <vram.bin> <bank:addr hex>
// Decompresses the block with the ring decompressor ($00:866C, RingLz), compares it with the VRAM dump's high bytes (mode-7
// tile pixels) from word 0, and prints the tilemap (low bytes, 128 x 128) rows 0-31 that are not all 0. Research aid.
#:project ../../src/Axelay.RomTools/Axelay.RomTools.csproj
using Axelay.RomTools;
var rom = SnesRom.Load(args[0]);
var vram = File.ReadAllBytes(args[1]);
var parts = args[2].Split(':');
var r = RingLz.Decompress(rom, Convert.ToInt32(parts[0], 16), Convert.ToInt32(parts[1], 16));
var o = r.Data;
Console.WriteLine($"{args[2]}: {o.Length} bytes (0x{o.Length:X}) from {r.CompressedLength} compressed bytes");
int n = Math.Min(o.Length, 0x8000), same = 0, first = -1;
for (int i = 0; i < n; i++) { if (vram[2 * i + 1] == o[i]) same++; else if (first < 0) first = i; }
Console.WriteLine($"tiles: {same}/{n} equal to VRAM high bytes from word 0; first difference at {first}");
for (int row = 0; row < 32; row++)
{
    var line = Enumerable.Range(0, 128).Select(c => vram[2 * (row * 128 + c)]).ToArray();
    if (line.Any(b => b != 0)) Console.WriteLine($"row {row,3}: {string.Concat(line.Skip(32).Take(24).Select(b => b.ToString("X2")))}");
}
var px = new SortedSet<int>(o.Select(b => (int)b));
Console.WriteLine($"pixel values ({px.Count}): {string.Join(",", px.Select(p => p.ToString("X2")))}");
