// shot-shift.cs: M5 step 12ac2. For each picture row of the port's shot, the shift (dy rows, dx pixels) of Mesen's shot that matches its columns x0-x1 best
// (share of pixels within 8 per channel): tells a wrong wave (dx) from a wrong vertical position (dy). Usage: dotnet <out>/shot-shift.dll <dir> <capture> <frame> <x0> <x1> <row0> <row1>
#:project ../../src/Axelay.Assets/Axelay.Assets.csproj
#:property JsonSerializerIsReflectionEnabledByDefault=true
using Axelay.Assets.Png;

string dir = args[0], capture = args[1], frame = args[2];
int x0 = int.Parse(args[3]), x1 = int.Parse(args[4]), r0 = int.Parse(args[5]), r1 = int.Parse(args[6]);
var port = PngCodec.Load(Path.Combine(dir, $"p{frame}.png"));
var shot = PngCodec.Load(Path.Combine(capture, $"shot-{frame}.png"));
for (int y = r0; y <= r1; y++)
{
    int best = -1, bdy = 0, bdx = 0, zero = 0;
    for (int dy = -4; dy <= 4; dy++)
        for (int dx = -12; dx <= 12; dx++)
        {
            int same = 0, yy = y + dy;
            if (yy < 0 || yy > 223) continue;
            for (int x = x0; x <= x1; x++)
            {
                int xx = x + dx;
                if (xx < 0 || xx > 255) continue;
                int a = port.ColorAt(x, y), b = shot.ColorAt(xx, yy);
                bool near = true;
                for (int k = 0; k < 24; k += 8) near &= Math.Abs((a >> k & 255) - (b >> k & 255)) <= 8;
                if (near) same++;
            }
            if (dy == 0 && dx == 0) zero = same;
            if (same > best) (best, bdy, bdx) = (same, dy, dx);
        }
    Console.Write($"{y}:{100 * zero / (x1 - x0 + 1)}->{100 * best / (x1 - x0 + 1)}({bdy},{bdx}) ");
    if ((y - r0) % 6 == 5) Console.WriteLine();
}
Console.WriteLine();
