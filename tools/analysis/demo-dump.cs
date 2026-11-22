// demo-dump.cs: prints the six demo recordings (RomTools Demos): header and the first pairs, the step total. Research aid (M6 step 5).
// Usage: dotnet build tools/analysis/demo-dump.cs -o <dir>; dotnet <dir>/demo-dump.dll <rom>
#:project ../../src/Axelay.RomTools/Axelay.RomTools.csproj
using Axelay.RomTools;
var rom = SnesRom.Load(args[0]);
for (int s = 0; s < 6; s++)
{
    var d = Demos.Read(rom, s);
    Console.WriteLine($"stage {s + 1}: bytes {d.BlockBytes} word0 {d.Stage} rapid {d.RapidFire} diff {d.Difficulty} rng ${d.Random:X4} clock ${d.Clock:X4} slots {string.Join(" ", d.Slots.Select(x => x.ToString("X")))}");
    Console.WriteLine($"  pairs {d.Input.Count}, steps {d.Input.Sum(p => p.Steps)}; first {string.Join(" ", d.Input.Take(6).Select(p => $"{p.Pad:X4}x{p.Steps}"))}; last {string.Join(" ", d.Input.TakeLast(3).Select(p => $"{p.Pad:X4}x{p.Steps}"))}");
}
