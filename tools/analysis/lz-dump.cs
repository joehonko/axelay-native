// lz-dump.cs: decompresses one block with Axelay's decompressor format (docs/spike-b-findings.md) and writes it to a file.
// Usage: dotnet build tools/analysis/lz-dump.cs -o <dir>; dotnet <dir>/lz-dump.dll <rom> <bank:addr hex> <out.bin>
// Prints the decompressed size and the number of compressed bytes read. Research aid; the output is ROM-derived, not committed.
var rom = File.ReadAllBytes(args[0]);
var parts = args[1].Split(':');
int bank = Convert.ToInt32(parts[0], 16), addr = Convert.ToInt32(parts[1], 16);
int start = (bank & 0x7F) * 0x8000 + (addr - 0x8000), ip = start;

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
        if (k != 0) len = k + 2; else { int b3 = rom[ip++]; if (b3 == 0) break; len = b3 + 1; }
    }
    for (int i = 0; i < len; i++) o.Add(o[^dist]);
}
File.WriteAllBytes(args[2], o.ToArray());
Console.WriteLine($"${bank:X2}:{addr:X4}: {o.Count} bytes (0x{o.Count:X}) from {ip - start} compressed bytes");
