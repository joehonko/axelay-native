// shot-compare.cs: compares the port's pictures with Mesen2's screenshots, for M5's picture checks (replaces side-by-side.ps1 where PowerShell scripts are blocked).
// For each frame: <dir>/p<frame>.png against <capture>/shot-<frame>.png: the share of pixels of lines y0-223 whose channels are all within 8 of
// each other, and a side-by-side picture (port | shot | differences in magenta), scaled by 2, written to <dir>/s<frame>.png.
// Usage: dotnet build tools/analysis/shot-compare.cs -o <out>; dotnet <out>/shot-compare.dll <dir> <capture folder> <y0> <frames...>
// Research aid; outputs are not committed.
#:project ../../src/Axelay.Assets/Axelay.Assets.csproj
#:property JsonSerializerIsReflectionEnabledByDefault=true
using Axelay.Assets.Png;

string dir = args[0], capture = args[1];
int y0 = int.Parse(args[2]);
foreach (string frame in args[3..])
{
    var port = PngCodec.Load(Path.Combine(dir, $"p{frame}.png"));
    var shot = PngCodec.Load(Path.Combine(capture, $"shot-{frame}.png"));
    const int W = 256, H = 224;
    int same = 0, hud = 0;
    var picture = new int[(3 * W + 8) * 2 * H * 2];
    void Put(int x, int y, int c) { for (int b = 0; b < 2; b++) for (int a = 0; a < 2; a++) picture[(y * 2 + b) * (3 * W + 8) * 2 + x * 2 + a] = c; }
    for (int y = 0; y < H; y++)
        for (int x = 0; x < W; x++)
        {
            int a = port.ColorAt(x, y), b = shot.ColorAt(x, y);
            bool near = true;
            for (int k = 0; k < 24; k += 8) near &= Math.Abs((a >> k & 255) - (b >> k & 255)) <= 8;
            if (near && y >= y0) same++;
            if (near && y < y0) hud++;
            Put(x, y, a); Put(W + 4 + x, y, b); Put(2 * W + 8 + x, y, near ? unchecked((int)0xFF000000) | (b >> 2 & 0x3F3F3F) : unchecked((int)0xFFFF00FF));
        }
    PngCodec.Save(Path.Combine(dir, $"s{frame}.png"), PngImage.CreateArgb((3 * W + 8) * 2, H * 2, picture));
    Console.WriteLine($"{frame}: lines {y0}-223 {same * 100.0 / (W * (H - y0)):0.0} %" + (y0 > 0 ? $", lines above {hud * 100.0 / (W * y0):0.0} %" : ""));
}
