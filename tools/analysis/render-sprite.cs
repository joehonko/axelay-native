// render-sprite.cs: draws one metasprite (a list of 16x16 sprite pieces) from the ROM, using tile graphics and palette from a
// Mesen2 snapshot (vram.bin, cgram.bin). First check that sprite frames can be built from ROM data (Spike B).
// Piece format (read from the ROM, checked against sprite memory): 4 bytes = dy (signed), dx (signed), tile, attribute
// (attribute bits: v h pp ccc n = flips, priority, palette, name table). A header (pointer to the pieces, count) precedes it.
// Usage: dotnet build tools/analysis/render-sprite.cs -o <dir>
//        dotnet <dir>/render-sprite.dll <rom> <snapshot prefix> <bank:addr of header hex> <out.png> [scale]
// Research aid; output is derived from the ROM and is not committed.
using System.IO.Compression;

var rom = File.ReadAllBytes(args[0]);
string prefix = args[1];
var hp = args[2].Split(':'); int hb = Convert.ToInt32(hp[0], 16), ha = Convert.ToInt32(hp[1], 16);
string outPath = args[3]; int scale = args.Length > 4 ? int.Parse(args[4]) : 8;
var vram = File.ReadAllBytes(prefix + "-vram.bin"); var cg = File.ReadAllBytes(prefix + "-cgram.bin");
int Off(int b, int a) => (b & 0x7F) * 0x8000 + (a - 0x8000);
int ptr = rom[Off(hb, ha)] | rom[Off(hb, ha) + 1] << 8, count = rom[Off(hb, ha) + 2];
Console.WriteLine($"header ${hb:X2}:{ha:X4}: pieces at ${hb:X2}:{ptr:X4}, count {count}");
const int objBaseWord = 0x6000;      // ppu.oamBaseAddress in the snapshots (words)
var pieces = new List<(int dx, int dy, int tile, int attr)>();
for (int i = 0; i < count; i++)
{
    int o = Off(hb, ptr) + i * 4;
    pieces.Add(((sbyte)rom[o + 1], (sbyte)rom[o], rom[o + 2], rom[o + 3]));   // byte 0 = Y offset, byte 1 = X offset (checked against sprite memory)
    Console.WriteLine($"  piece {i}: dy {(sbyte)rom[o]}, dx {(sbyte)rom[o + 1]}, tile 0x{rom[o + 2]:X2}, attr 0x{rom[o + 3]:X2}");
}
int minX = pieces.Min(p => p.dx), minY = pieces.Min(p => p.dy), maxX = pieces.Max(p => p.dx) + 16, maxY = pieces.Max(p => p.dy) + 16;
int w = maxX - minX, h = maxY - minY;
var img = new byte[w * h * 4];   // RGBA, transparent background
int Pix(int tile, int px, int py, bool hf, bool vf)
{
    // 16x16 sprite: 8x8 tiles tile, tile+1 (top row), tile+16, tile+17 (bottom row)
    if (hf) px = 15 - px; if (vf) py = 15 - py;
    int t = tile + (px / 8) + (py / 8) * 16; px %= 8; py %= 8;
    int baseB = objBaseWord * 2 + t * 32, row = baseB + py * 2, bit = 7 - px;
    return ((vram[row] >> bit) & 1) | (((vram[row + 1] >> bit) & 1) << 1) | (((vram[row + 16] >> bit) & 1) << 2) | (((vram[row + 17] >> bit) & 1) << 3);
}
foreach (var p in pieces)
    for (int y = 0; y < 16; y++) for (int x = 0; x < 16; x++)
    {
        int v = Pix(p.tile, x, y, (p.attr & 0x40) != 0, (p.attr & 0x80) != 0);
        if (v == 0) continue;
        int pal = (p.attr >> 1) & 7;
        int c = cg[(128 + pal * 16 + v) * 2] | cg[(128 + pal * 16 + v) * 2 + 1] << 8;
        int r = c & 31, g = (c >> 5) & 31, b = (c >> 10) & 31;
        int ix = p.dx - minX + x, iy = p.dy - minY + y, o = (iy * w + ix) * 4;
        img[o] = (byte)((r << 3) | (r >> 2)); img[o + 1] = (byte)((g << 3) | (g >> 2)); img[o + 2] = (byte)((b << 3) | (b >> 2)); img[o + 3] = 255;
    }
// PNG (RGBA)
int W = w * scale, H = h * scale;
var raw = new byte[(W * 4 + 1) * H];
for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) { int si = ((y / scale) * w + x / scale) * 4, di = y * (W * 4 + 1) + 1 + x * 4; Array.Copy(img, si, raw, di, 4); }
using var ms = new MemoryStream();
using (var z = new ZLibStream(ms, CompressionLevel.Optimal, true)) z.Write(raw, 0, raw.Length);
using var f = File.Create(outPath);
f.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
void Chunk(string t, byte[] d)
{
    var len = BitConverter.GetBytes(d.Length); Array.Reverse(len); f.Write(len);
    var td = new byte[4 + d.Length]; System.Text.Encoding.ASCII.GetBytes(t).CopyTo(td, 0); d.CopyTo(td, 4); f.Write(td);
    uint crc = 0xFFFFFFFF; foreach (var b in td) { crc ^= b; for (int k = 0; k < 8; k++) crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320 : crc >> 1; }
    var cb = BitConverter.GetBytes(~crc); Array.Reverse(cb); f.Write(cb);
}
var ihdr = new byte[13]; var ww = BitConverter.GetBytes(W); Array.Reverse(ww); ww.CopyTo(ihdr, 0); var hh = BitConverter.GetBytes(H); Array.Reverse(hh); hh.CopyTo(ihdr, 4); ihdr[8] = 8; ihdr[9] = 6;
Chunk("IHDR", ihdr); Chunk("IDAT", ms.ToArray()); Chunk("IEND", Array.Empty<byte>());
Console.WriteLine($"wrote {outPath} ({W}x{H})");
