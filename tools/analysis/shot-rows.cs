// shot-rows.cs: M5 step 12ac2. Per picture row, the share of pixels of the columns x0-x1 whose channels are within 8 of Mesen's shot: finds which
// rows of a layer (the lava beside the boss) differ. Usage: dotnet build tools/analysis/shot-rows.cs -o <out>; dotnet <out>/shot-rows.dll <dir> <capture> <frame> <x0> <x1> [firstRow lastRow]
#:project ../../src/Axelay.Assets/Axelay.Assets.csproj
#:property JsonSerializerIsReflectionEnabledByDefault=true
using Axelay.Assets.Png;

string dir = args[0], capture = args[1], frame = args[2];
int x0 = int.Parse(args[3]), x1 = int.Parse(args[4]);
int r0 = args.Length > 5 ? int.Parse(args[5]) : 32, r1 = args.Length > 6 ? int.Parse(args[6]) : 223;
var port = PngCodec.Load(Path.Combine(dir, $"p{frame}.png"));
var shot = PngCodec.Load(Path.Combine(capture, $"shot-{frame}.png"));
for (int y = r0; y <= r1; y++)
{
    int same = 0;
    for (int x = x0; x <= x1; x++)
    {
        int a = port.ColorAt(x, y), b = shot.ColorAt(x, y);
        bool near = true;
        for (int k = 0; k < 24; k += 8) near &= Math.Abs((a >> k & 255) - (b >> k & 255)) <= 8;
        if (near) same++;
    }
    Console.Write($"{y}:{100 * same / (x1 - x0 + 1)} ");
    if (y % 12 == 11) Console.WriteLine();
}
Console.WriteLine();
