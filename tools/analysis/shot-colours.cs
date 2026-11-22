// shot-colours.cs: M5 step 12ac2. Mean colour (R G B) of columns x0-x1 per picture row of the port's shot and of Mesen's shot, rows r0-r1.
// Usage: dotnet <out>/shot-colours.dll <dir> <capture> <frame> <x0> <x1> <r0> <r1>
#:project ../../src/Axelay.Assets/Axelay.Assets.csproj
#:property JsonSerializerIsReflectionEnabledByDefault=true
using Axelay.Assets.Png;

string dir = args[0], capture = args[1], frame = args[2];
int x0 = int.Parse(args[3]), x1 = int.Parse(args[4]), r0 = int.Parse(args[5]), r1 = int.Parse(args[6]);
var port = PngCodec.Load(Path.Combine(dir, $"p{frame}.png"));
var shot = PngCodec.Load(Path.Combine(capture, $"shot-{frame}.png"));
string Mean(PngImage img, int y)
{
    long r = 0, g = 0, b = 0; int n = x1 - x0 + 1;
    for (int x = x0; x <= x1; x++) { int c = img.ColorAt(x, y); r += c >> 16 & 255; g += c >> 8 & 255; b += c & 255; }
    return $"{r / n,3} {g / n,3} {b / n,3}";
}
for (int y = r0; y <= r1; y++) Console.WriteLine($"{y}: port {Mean(port, y)}   shot {Mean(shot, y)}");
