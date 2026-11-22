// png-rows.cs: prints the mean RGB of selected rows of one or two PNG files (8-bit RGB or RGBA, non-interlaced), to compare a
// Mesen2 screenshot with a software/shader render row by row (Spike A check).
// Usage: dotnet build tools/analysis/png-rows.cs -o <dir>; dotnet <dir>/png-rows.dll <a.png> [b.png] [step] [xFrom xTo]
// Also reports the mean absolute difference per channel over the whole picture when two files of the same size are given.
using System.IO.Compression;

(int w, int h, byte[] rgb) Load(string path)
{
    var d = File.ReadAllBytes(path);
    int pos = 8, w = 0, h = 0, ct = 2; var idat = new MemoryStream();
    while (pos < d.Length)
    {
        int len = d[pos] << 24 | d[pos + 1] << 16 | d[pos + 2] << 8 | d[pos + 3];
        string type = System.Text.Encoding.ASCII.GetString(d, pos + 4, 4);
        if (type == "IHDR") { w = d[pos + 8] << 24 | d[pos + 9] << 16 | d[pos + 10] << 8 | d[pos + 11]; h = d[pos + 12] << 24 | d[pos + 13] << 16 | d[pos + 14] << 8 | d[pos + 15]; ct = d[pos + 17]; if (d[pos + 16] != 8 || d[pos + 20] != 0) throw new Exception("only 8-bit non-interlaced PNG supported"); }
        if (type == "IDAT") idat.Write(d, pos + 8, len);
        pos += 12 + len;
    }
    int bpp = ct == 6 ? 4 : 3;
    idat.Position = 0;
    var raw = new byte[(w * bpp + 1) * h];
    using (var z = new ZLibStream(idat, CompressionMode.Decompress)) { int n = 0; while (n < raw.Length) { int r = z.Read(raw, n, raw.Length - n); if (r <= 0) break; n += r; } }
    var rgb = new byte[w * h * 3]; var prev = new byte[w * bpp]; var cur = new byte[w * bpp];
    for (int y = 0; y < h; y++)
    {
        int f = raw[y * (w * bpp + 1)];
        for (int i = 0; i < w * bpp; i++)
        {
            int x = raw[y * (w * bpp + 1) + 1 + i];
            int a = i >= bpp ? cur[i - bpp] : 0, b = prev[i], c = i >= bpp ? prev[i - bpp] : 0;
            int v = f switch
            {
                0 => x, 1 => x + a, 2 => x + b, 3 => x + (a + b) / 2,
                _ => x + Paeth(a, b, c),
            };
            cur[i] = (byte)v;
        }
        for (int xx = 0; xx < w; xx++) { rgb[(y * w + xx) * 3] = cur[xx * bpp]; rgb[(y * w + xx) * 3 + 1] = cur[xx * bpp + 1]; rgb[(y * w + xx) * 3 + 2] = cur[xx * bpp + 2]; }
        (prev, cur) = (cur, prev);
    }
    return (w, h, rgb);
}
static int Paeth(int a, int b, int c) { int p = a + b - c, pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c); return pa <= pb && pa <= pc ? a : pb <= pc ? b : c; }

var A = Load(args[0]);
bool two = args.Length > 1 && args[1].EndsWith(".png");
var Bm = two ? Load(args[1]) : A;
int ai = two ? 2 : 1;
int step = args.Length > ai && int.TryParse(args[ai], out var s) ? s : 8;
int x0 = args.Length > ai + 2 ? int.Parse(args[ai + 1]) : 0, x1 = args.Length > ai + 2 ? int.Parse(args[ai + 2]) : A.w;
Console.WriteLine($"A {A.w}x{A.h}" + (two ? $"  B {Bm.w}x{Bm.h}" : ""));
for (int y = 0; y < A.h; y += step)
{
    (double r, double g, double b) Mean((int w, int h, byte[] rgb) im)
    {
        double r = 0, g = 0, b = 0; int n = 0;
        for (int x = x0; x < x1; x++) { int o = (y * im.w + x) * 3; r += im.rgb[o]; g += im.rgb[o + 1]; b += im.rgb[o + 2]; n++; }
        return (r / n, g / n, b / n);
    }
    var ma = Mean(A);
    Console.Write($"row {y,3}  A ({ma.r,5:F0},{ma.g,5:F0},{ma.b,5:F0})");
    if (two && Bm.h > y) { var mb = Mean(Bm); Console.Write($"  B ({mb.r,5:F0},{mb.g,5:F0},{mb.b,5:F0})"); }
    Console.WriteLine();
}
if (two && A.w == Bm.w && A.h == Bm.h)
{
    double d = 0; for (int i = 0; i < A.rgb.Length; i++) d += Math.Abs(A.rgb[i] - Bm.rgb[i]);
    Console.WriteLine($"mean absolute difference per channel value: {d / A.rgb.Length:F1} (0-255 scale)");
}
