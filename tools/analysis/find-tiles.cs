// find-tiles.cs: reads 4bpp tiles from a video-memory dump and looks for each in the pack's tile sheets (colour indices), to
// tell where tiles the pack does not place come from (M4 step 12: the explosions' sprite tiles 226-255).
// Usage: dotnet build tools/analysis/find-tiles.cs -o <dir>
//        dotnet <dir>/find-tiles.dll <vram.bin> <first byte hex> <first tile> <count> <pack chr folder>
// Prints per tile: the sheets and tile numbers holding the same 64 indices (blank tiles are skipped).
#:project ../../src/Axelay.Assets/Axelay.Assets.csproj
using Axelay.Assets.Png;

var vram = File.ReadAllBytes(args[0]);
int baseByte = Convert.ToInt32(args[1], 16), first = int.Parse(args[2]), count = int.Parse(args[3]);
var sheets = Directory.GetFiles(args[4], "*.png").ToDictionary(f => Path.GetFileNameWithoutExtension(f)!, PngCodec.Load);

byte[] VramTile(int t)
{
    var px = new byte[64];
    int o = baseByte + t * 32;
    for (int y = 0; y < 8; y++)
        for (int x = 0; x < 8; x++)
        {
            int bit = 7 - x;
            px[y * 8 + x] = (byte)((vram[o + 2 * y] >> bit & 1) | (vram[o + 2 * y + 1] >> bit & 1) << 1 |
                                   (vram[o + 16 + 2 * y] >> bit & 1) << 2 | (vram[o + 17 + 2 * y] >> bit & 1) << 3);
        }
    return px;
}

for (int t = first; t < first + count; t++)
{
    var want = VramTile(t);
    if (want.All(b => b == 0)) { Console.WriteLine($"tile {t}: blank"); continue; }
    var hits = new List<string>();
    foreach (var (name, png) in sheets)
    {
        if (png.Indices == null) continue;
        int tiles = png.Width / 8 * (png.Height / 8);
        for (int s = 0; s < tiles; s++)
        {
            int x0 = s % (png.Width / 8) * 8, y0 = s / (png.Width / 8) * 8;
            bool same = true;
            for (int k = 0; k < 64 && same; k++) same = png.Indices[(y0 + k / 8) * png.Width + x0 + k % 8] == want[k];
            if (same) hits.Add($"{name}:{s}");
        }
    }
    Console.WriteLine($"tile {t}: {(hits.Count == 0 ? "not found" : string.Join(" ", hits.Take(6)))}");
}
