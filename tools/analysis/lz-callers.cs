// lz-callers.cs: finds the calls to Axelay's decompressor (JSL $00:8922, docs/rom-notes.md) in the ROM and reads their arguments:
// X = source address, A = (source bank << 8 | destination bank), Y = destination address (see the entry code at $00:8922).
// For each call it looks for the immediate loads (LDX/LDA/LDY #) in the 40 bytes before the call, then runs the decoder from
// the source to see whether the stream is valid (reaches its end marker) and how many bytes it produces.
// Usage: dotnet build tools/analysis/lz-callers.cs -o <dir>; dotnet <dir>/lz-callers.dll <rom>
// Research aid; the list of blocks is derived from the ROM and is not committed.
var rom = File.ReadAllBytes(args[0]);

(int len, bool ended) Decode(int ip)
{
    int op = 0, flag = 0, left = 1;
    int Bit() { if (--left == 0) { if (ip >= rom.Length) return -1; flag = rom[ip++]; left = 8; } int b = (flag >> 7) & 1; flag = (flag << 1) & 0xFF; return b; }
    while (op < 0x20000)
    {
        int b = Bit(); if (b < 0) return (op, false);
        if (b == 1) { if (ip >= rom.Length) return (op, false); ip++; op++; continue; }
        int b2 = Bit(); if (b2 < 0) return (op, false);
        int dist, len;
        if (b2 == 0) { int c1 = Bit(), c2 = Bit(); if (ip >= rom.Length) return (op, false); len = (c1 << 1 | c2) + 2; dist = 256 - rom[ip++]; }
        else
        {
            if (ip + 1 >= rom.Length) return (op, false);
            int b0 = rom[ip], b1 = rom[ip + 1]; ip += 2; int field = ((b0 << 8 | b1) >> 3) | 0xE000; dist = 0x10000 - field;
            int k = b1 & 7;
            if (k != 0) len = k + 2; else { if (ip >= rom.Length) return (op, false); int b3 = rom[ip++]; if (b3 == 0) return (op, true); len = b3 + 1; }
        }
        if (dist > op) return (op, false);
        op += len;
    }
    return (op, false);
}

int Cpu(int fileOff) => ((fileOff / 0x8000) << 16) | (0x8000 + fileOff % 0x8000);
var seen = new HashSet<string>();
int calls = 0, valid = 0;
for (int i = 0; i + 4 <= rom.Length; i++)
{
    if (!(rom[i] == 0x22 && rom[i + 1] == 0x22 && rom[i + 2] == 0x89 && rom[i + 3] == 0x00)) continue;
    calls++;
    // 8-bit accumulator sequence seen at the call sites: LDX #src ; LDA #srcBank ; XBA ; LDY #dst ; LDA #dstBank ; JSL
    int? x = null, a = null, y = null;
    if (i >= 11 && rom[i - 11] == 0xA2 && rom[i - 8] == 0xA9 && rom[i - 6] == 0xEB && rom[i - 5] == 0xA0 && rom[i - 2] == 0xA9)
    {
        x = rom[i - 10] | rom[i - 9] << 8;
        a = rom[i - 7] << 8 | rom[i - 1];
        y = rom[i - 4] | rom[i - 3] << 8;
    }
    string note = "";
    if (x != null && a != null)
    {
        int srcBank = (a.Value >> 8) & 0xFF, dstBank = a.Value & 0xFF;
        if (x.Value >= 0x8000)
        {
            int off = (srcBank & 0x7F) * 0x8000 + (x.Value - 0x8000);
            if (off < rom.Length)
            {
                var (len, ended) = Decode(off);
                note = $" src ${srcBank:X2}:{x.Value:X4} (file 0x{off:X6}) -> dest ${dstBank:X2}:{y ?? 0:X4}: {(ended ? "valid" : "no end marker")}, {len} bytes";
                if (ended) valid++;
            }
        }
    }
    Console.WriteLine($"call at file 0x{i:X6} (${Cpu(i) >> 16:X2}:{Cpu(i) & 0xFFFF:X4}){note}");
}
Console.WriteLine($"{calls} calls, {valid} with a valid compressed stream");
