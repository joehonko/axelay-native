// sound-speed.cs (M7 step 4): how fast the emulated sound chip runs (Release): boot, the intro set, the intro music for 20 s of
// chip time; prints wall time per second of sound and the time of each upload.
// Build: dotnet build tools/analysis/sound-speed.cs -c Release -o tools/analysis/bin/sound-speed
#:project ../../src/Axelay.Sound/Axelay.Sound.csproj
#:project ../../src/Axelay.Assets/Axelay.Assets.csproj
#:property JsonSerializerIsReflectionEnabledByDefault=true
using System.Diagnostics;
using Axelay.Assets.Pack;
using Axelay.Sound;

var bank = Pack.Load(Path.Combine(Directory.GetCurrentDirectory(), "assets", "base")).Sound()!;
var sw = Stopwatch.StartNew();
var p = new SoundPort(bank);
p.Boot();
for (int i = 0; i < 3; i++) p.Step();
Console.WriteLine($"boot upload: {sw.Elapsed.TotalMilliseconds:0} ms, {p.Chip.Clocks} chip clocks");
foreach (var set in new[] { "$01:8171", "$01:80FC", "$01:80E1", "$01:817A", "$01:8183", "$01:8117" })
{
    long c0 = p.Chip.Clocks; sw.Restart();
    p.LoadSet(set);
    for (int i = 0; i < 3; i++) p.Step();
    long bytes = bank.Set(set).Sum(b => b.Data.Length);
    Console.WriteLine($"load {set}: {bytes} bytes, {sw.Elapsed.TotalMilliseconds:0} ms, {p.Chip.Clocks - c0} chip clocks ({(p.Chip.Clocks - c0) / 17039.0:0.0} frames)");
}
p.LoadSet("$01:80FC");
for (int i = 0; i < 10; i++) p.Step();
p.Push(0x6E); p.Push(0x63);
sw.Restart();
for (int i = 0; i < 1202; i++) { p.Step(); p.Chip.TakeSamples(); }
Console.WriteLine($"20 s of music: {sw.Elapsed.TotalMilliseconds:0} ms ({sw.Elapsed.TotalMilliseconds / 20:0.0} ms per second of sound)");
