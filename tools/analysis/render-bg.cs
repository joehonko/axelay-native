// render-bg.cs: software reconstruction of the stage 1 background from a snapshot-frame.lua dump (Spike A check).
// Draws BG2 then BG1 from the video-memory dump with the per-scanline vertical scroll from the HDMA tables, the per-line
// backdrop colour, and the per-line colour-maths constant (haze). Sprites and the HUD (BG3) are not drawn.
// Usage: dotnet build tools/analysis/render-bg.cs -o <dir>; dotnet <dir>/render-bg.dll <snapshot prefix> <out.png> [scale] [vOffset]
//   <snapshot prefix> = path up to and including the "-1" of snap-<stamp>-1 (files are prefix + "-vram.bin", etc.)
//   vOffset: shifts which table entry applies to which screen row (default 0), to test the one-line uncertainty.
// Output is a research aid and derived from the ROM: it is not committed.
using System.IO.Compression;

string prefix = args[0], outPath = args[1];
bool sheetMode = args.Length > 2 && args[2] == "sheet";
int scale = !sheetMode && args.Length > 2 ? int.Parse(args[2]) : 1;
int vOff = !sheetMode && args.Length > 3 ? int.Parse(args[3]) : 0;

var vram = File.ReadAllBytes(prefix + "-vram.bin");
var cgram = File.ReadAllBytes(prefix + "-cgram.bin");
var state = new Dictionary<string, string>();
foreach (var l in File.ReadLines(prefix + "-state.txt")) { var i = l.IndexOf(" = "); if (i > 0) state[l[..i]] = l[(i + 3)..]; }
int S(string k) => int.Parse(state[k]);
bool B(string k) => state[k] == "true";

// ---- HDMA tables ----
List<int> Decode(string file, int size, int mask)
{
    var d = File.ReadAllBytes(file); var res = new List<int>(); int pos = 0;
    int Entry(int p) => size == 1 ? d[p] : ((d[p] | d[p + 1] << 8) & mask);
    while (pos < d.Length)
    {
        int c = d[pos++]; if (c == 0) break;
        int n = c & 0x7F;
        if ((c & 0x80) == 0) { int v = Entry(pos); pos += size; for (int i = 0; i < n; i++) res.Add(v); }
        else for (int i = 0; i < n; i++) { res.Add(Entry(pos)); pos += size; }
    }
    return res;
}
var vs1 = Decode(prefix + "-hdma-ch7.bin", 2, 0x3FF);   // BG1 vscroll
var vs2 = Decode(prefix + "-hdma-ch6.bin", 2, 0x3FF);   // BG2 vscroll
var haze = Decode(prefix + "-hdma-ch3.bin", 1, 0xFF);   // $2132
var backdrop = Decode(prefix + "-hdma-ch5.bin", 2, 0xFFFF); // palette entry 0 (lines 0..)

int Cg(int idx) => cgram[idx * 2] | cgram[idx * 2 + 1] << 8;
(int r, int g, int b) Rgb5(int c) => (c & 31, (c >> 5) & 31, (c >> 10) & 31);

// ---- tile helpers ----
int Word(int wordAddr) { int a = (wordAddr * 2) & 0xFFFF; return vram[a] | vram[a + 1] << 8; }
int Pixel4(int chrWord, int tile, int px, int py)
{
    int baseB = (chrWord * 2 + tile * 32) & 0xFFFF;
    int row = baseB + py * 2;
    int bit = 7 - px;
    int p0 = (vram[row] >> bit) & 1, p1 = (vram[row + 1] >> bit) & 1;
    int p2 = (vram[(row + 16) & 0xFFFF] >> bit) & 1, p3 = (vram[(row + 17) & 0xFFFF] >> bit) & 1;
    return p0 | p1 << 1 | p2 << 2 | p3 << 3;
}
// returns (colorIndexIn15bit or -1 for transparent)
int lastPriority;
int Pixel2(int chrWord, int tile, int px, int py)
{
    int row = (chrWord * 2 + tile * 16 + py * 2) & 0xFFFF; int bit = 7 - px;
    return ((vram[row] >> bit) & 1) | (((vram[row + 1] >> bit) & 1) << 1);
}
int Sample(int layer, int x, int y)
{
    string p = $"ppu.layers[{layer}].";
    bool dw = B(p + "doubleWidth"), dh = B(p + "doubleHeight");
    int w = dw ? 512 : 256, h = dh ? 512 : 256;
    x &= w - 1; y &= h - 1;
    int tx = x / 8, ty = y / 8;
    int screen = (ty / 32) * (dw ? 2 : 1) + (tx / 32);
    int map = S(p + "tilemapAddress") + screen * 0x400 + (ty % 32) * 32 + (tx % 32);
    int e = Word(map);
    lastPriority = (e >> 13) & 1;
    int tile = e & 0x3FF, pal = (e >> 10) & 7; bool hf = (e & 0x4000) != 0, vf = (e & 0x8000) != 0;
    int px = x % 8, py = y % 8;
    if (hf) px = 7 - px; if (vf) py = 7 - py;
    if (layer == 2) { int v2 = Pixel2(S(p + "chrAddress"), tile, px, py); return v2 == 0 ? -1 : Cg(pal * 4 + v2); }
    int v = Pixel4(S(p + "chrAddress"), tile, px, py);
    return v == 0 ? -1 : Cg(pal * 16 + v);
}

if (sheetMode)
{
    // tile sheet: <chrWord> <palette> <rows of 32 tiles> -- shows 4bpp tiles from video memory word address chrWord with palette row
    int chr = Convert.ToInt32(args[3], 16), palRow = int.Parse(args[4]), rows = int.Parse(args[5]);
    var sheet = new byte[256 * rows * 8 * 3];
    for (int ty = 0; ty < rows; ty++) for (int tx = 0; tx < 32; tx++)
        for (int py = 0; py < 8; py++) for (int px = 0; px < 8; px++)
        {
            int v = Pixel4(chr, ty * 32 + tx, px, py);
            var (r, g, b) = Rgb5(Cg(palRow * 16 + v));
            int o = ((ty * 8 + py) * 256 + tx * 8 + px) * 3;
            sheet[o] = (byte)((r << 3) | (r >> 2)); sheet[o + 1] = (byte)((g << 3) | (g >> 2)); sheet[o + 2] = (byte)((b << 3) | (b >> 2));
        }
    WritePng(outPath, sheet, 256, rows * 8, 2);
    Console.WriteLine("sheet written");
    return;
}
int hs1Top = S("ppu.layers[0].hscroll"), hs2 = S("ppu.layers[1].hscroll");
int hs1Ground = 1;   // set by the IRQ at line 36 (rom-notes)
int fixedAddMask = S("ppu.colorMathEnabled");
int bright = S("ppu.screenBrightness");

var img = new byte[256 * 224 * 3];
for (int y = 0; y < 224; y++)
{
    int ty = y + vOff; if (ty < 0) ty = 0; if (ty >= vs1.Count) ty = vs1.Count - 1;
    int v1 = vs1[ty], v2 = vs2[Math.Min(ty, vs2.Count - 1)];
    int g = (y < haze.Count ? haze[y] : haze[^1]) & 31;
    int bd = y < backdrop.Count ? backdrop[y] : Cg(0);
    bool bg2On = !(y >= 33 && y < 37);
    int h1 = y < 37 ? hs1Top : hs1Ground;
    for (int x = 0; x < 256; x++)
    {
        int c = -1;
        // Mode 1 order for BG1/BG2: BG1 pri1, BG2 pri1, BG1 pri0, BG2 pri0 (sprites and BG3 not drawn here)
        int s1 = Sample(0, x + h1, y + v1), p1 = lastPriority;
        int s2 = bg2On ? Sample(1, x + hs2, y + v2) : -1, p2 = lastPriority;
        int rank1 = s1 >= 0 ? (p1 == 1 ? 3 : 1) : -1, rank2 = s2 >= 0 ? (p2 == 1 ? 2 : 0) : -1;
        int s3 = Sample(2, x, y), p3 = lastPriority;
        int rank3 = s3 >= 0 ? (p3 == 1 ? 5 : -1) : -2;   // BG3: above everything with its priority bit (mode 1 flag set), else below BG2/BG1
        int best = Math.Max(Math.Max(rank1 >= 0 ? rank1 + 1 : -9, rank2 >= 0 ? rank2 + 1 : -9), rank3 >= 0 ? rank3 : (s3 >= 0 ? 0 : -9));
        if (best >= 0)
        {
            if (rank3 >= 0 && rank3 == best) c = s3;
            else if (rank1 >= 0 && rank1 + 1 == best) c = s1;
            else if (rank2 >= 0 && rank2 + 1 == best) c = s2;
            else c = s3;
        }
        if (c < 0) c = bd;
        var (r, gg, b) = Rgb5(c);
        r = Math.Min(31, r + g); gg = Math.Min(31, gg + g); b = Math.Min(31, b + g);   // colour maths: add the fixed colour
        int f = bright + 1;   // INIDISP brightness (0..15): scale by (n+1)/16
        r = r * f / 16; gg = gg * f / 16; b = b * f / 16;
        int o = (y * 256 + x) * 3;
        img[o] = (byte)((r << 3) | (r >> 2)); img[o + 1] = (byte)((gg << 3) | (gg >> 2)); img[o + 2] = (byte)((b << 3) | (b >> 2));
    }
}
WritePng(outPath, img, 256, 224, scale);
Console.WriteLine($"wrote {outPath} ({256 * scale}x{224 * scale}); BG1 hscroll top/ground {hs1Top}/{hs1Ground}, BG2 hscroll {hs2}, brightness {bright}");

static void WritePng(string path, byte[] rgb, int w, int h, int scale)
{
    int W = w * scale, H = h * scale;
    var raw = new byte[(W * 3 + 1) * H];
    for (int y = 0; y < H; y++)
    {
        raw[y * (W * 3 + 1)] = 0;
        for (int x = 0; x < W; x++)
        {
            int si = ((y / scale) * w + x / scale) * 3, di = y * (W * 3 + 1) + 1 + x * 3;
            raw[di] = rgb[si]; raw[di + 1] = rgb[si + 1]; raw[di + 2] = rgb[si + 2];
        }
    }
    using var ms = new MemoryStream();
    using (var z = new ZLibStream(ms, CompressionLevel.Optimal, true)) z.Write(raw, 0, raw.Length);
    using var f = File.Create(path);
    f.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
    void Chunk(string t, byte[] d)
    {
        var len = BitConverter.GetBytes(d.Length); Array.Reverse(len); f.Write(len);
        var td = new byte[4 + d.Length]; System.Text.Encoding.ASCII.GetBytes(t).CopyTo(td, 0); d.CopyTo(td, 4);
        f.Write(td);
        uint crc = 0xFFFFFFFF;
        foreach (var b in td) { crc ^= b; for (int k = 0; k < 8; k++) crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320 : crc >> 1; }
        var cb = BitConverter.GetBytes(~crc); Array.Reverse(cb); f.Write(cb);
    }
    var ihdr = new byte[13];
    var ww = BitConverter.GetBytes(W); Array.Reverse(ww); ww.CopyTo(ihdr, 0);
    var hh = BitConverter.GetBytes(H); Array.Reverse(hh); hh.CopyTo(ihdr, 4);
    ihdr[8] = 8; ihdr[9] = 2;
    Chunk("IHDR", ihdr); Chunk("IDAT", ms.ToArray()); Chunk("IEND", Array.Empty<byte>());
}
