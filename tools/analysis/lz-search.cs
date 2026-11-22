// lz-search.cs: tests a reading of Axelay's decompressor (routine at $00:8922-$8A18, docs/rom-notes.md) against real data.
// For every ROM offset it decodes the first bytes and looks them up in a Mesen2 video-memory dump (snapshot-frame.lua -vram.bin).
// A hit means: this ROM position decompresses into data that was DMA'd into VRAM, i.e. the format reading is right and the
// position is a compressed graphics block. Reports file offset, LoROM address, VRAM byte address and the length of the match.
// Usage: dotnet build tools/analysis/lz-search.cs -o <dir>; dotnet <dir>/lz-search.dll <rom> <vram.bin> [minDistinctBytes]
// Format as read (Hypothesis until this finds hits):
//   flag bits come MSB first from flag bytes in the stream (8 bits each, a new flag byte is taken when the 8 are used up);
//   bit 1: literal, copy one source byte to the output;
//   bit 0 then bit 0: short match: two more bits = n (0..3), one byte b: copy n+2 bytes from output position - (256 - b);
//   bit 0 then bit 1: long match: bytes b0 b1: distance field = ((b0 << 8 | b1) >> 3) | 0xE000 (negative, 13 bits);
//       k = b1 & 7; if k != 0 copy k+2 bytes; else read b2: 0 ends the stream, else copy b2+1 bytes.
using System.Text;

var rom = File.ReadAllBytes(args[0]);
var vram = File.ReadAllBytes(args[1]);
int minDistinct = args.Length > 2 ? int.Parse(args[2]) : 6;

// Decodes up to max bytes; returns count (stops early at the end marker or when the source runs out)
int Decode(byte[] src, int ip, byte[] outBuf, int max)
{
    int op = 0, flag = 0, left = 1;
    int Bit()
    {
        if (--left == 0) { if (ip >= src.Length) return -1; flag = src[ip++]; left = 8; }
        int b = (flag >> 7) & 1; flag = (flag << 1) & 0xFF; return b;
    }
    while (op < max)
    {
        int b = Bit(); if (b < 0) return op;
        if (b == 1) { if (ip >= src.Length) return op; outBuf[op++] = src[ip++]; continue; }
        int b2 = Bit(); if (b2 < 0) return op;
        int dist, len;
        if (b2 == 0)
        {
            int c1 = Bit(), c2 = Bit(); if (c1 < 0 || c2 < 0 || ip >= src.Length) return op;
            len = (c1 << 1 | c2) + 2; dist = 256 - src[ip++];
        }
        else
        {
            if (ip + 1 >= src.Length) return op;
            int b0 = src[ip], b1 = src[ip + 1]; ip += 2;
            int field = ((b0 << 8 | b1) >> 3) | 0xE000;
            dist = 0x10000 - field;
            int k = b1 & 7;
            if (k != 0) len = k + 2;
            else { if (ip >= src.Length) return op; int b3 = src[ip++]; if (b3 == 0) return op; len = b3 + 1; }
        }
        if (dist > op) return -2 - op;     // reaches before the start of the output: not a valid stream here
        for (int i = 0; i < len && op < max; i++) { outBuf[op] = outBuf[op - dist]; op++; }
    }
    return op;
}

// index all 16-byte windows of the VRAM dump
const int W = 16;
var index = new Dictionary<ulong, List<int>>();
ulong Hash(ReadOnlySpan<byte> s) { ulong h = 1469598103934665603UL; foreach (var x in s) { h ^= x; h *= 1099511628211UL; } return h; }
for (int i = 0; i + W <= vram.Length; i++)
{
    var w = vram.AsSpan(i, W);
    if (w.ToArray().Distinct().Count() < minDistinct) continue;
    ulong h = Hash(w);
    if (!index.TryGetValue(h, out var l)) index[h] = l = new List<int>();
    l.Add(i);
}
Console.WriteLine($"indexed {index.Count} distinct 16-byte windows of VRAM");

var buf = new byte[8192];
int hits = 0;
for (int o = 0; o < rom.Length - 8; o++)
{
    int n = Decode(rom, o, buf, W);
    if (n < W) continue;
    if (buf.AsSpan(0, W).ToArray().Distinct().Count() < minDistinct) continue;
    if (!index.TryGetValue(Hash(buf.AsSpan(0, W)), out var cands)) continue;
    // extend: decode more and compare along the VRAM
    int m = Decode(rom, o, buf, buf.Length);
    foreach (var v in cands)
    {
        int len = 0;
        while (len < m && v + len < vram.Length && buf[len] == vram[v + len]) len++;
        if (len >= 64)
        {
            int bank = (o / 0x8000) | 0x80 ; int addr = (o % 0x8000) + 0x8000;
            Console.WriteLine($"ROM file offset 0x{o:X6} (LoROM ${o / 0x8000:X2}:{addr:X4}) -> VRAM byte 0x{v:X4} (word 0x{v / 2:X4}), matching {len} bytes (decoded {m})");
            hits++;
            break;
        }
    }
}
Console.WriteLine($"{hits} hits");
