// logo-screen.cs: M6 step 5c. Checks RomTools LogoScreen (the Konami logo's set-up: tiles, BG1's and BG2's maps, the set-up palette)
// against the poweron dumps of log-flow.lua (captures/flow-20261117/poweron): per dump the set-up's VRAM bytes that differ (only the
// beam's head entry, word $0030, which the animation writes, is expected to), whether the rest of both 64 x 64 maps is empty, and the
// set-up palette against the first dump's CGRAM.
// Usage: dotnet build tools/analysis/logo-screen.cs -o <dir>; dotnet <dir>/logo-screen.dll <rom> <dumps folder> [frames]
#:project ../../src/Axelay.RomTools/Axelay.RomTools.csproj
using Axelay.RomTools;

var rom = SnesRom.Load(args[0]);
string dumps = args[1];
var frames = args.Length > 2 ? args[2].Split(',').Select(int.Parse).ToArray() : [150, 250, 330, 420, 500, 560, 620];
var memory = LogoScreen.Memory(rom);
foreach (int f in frames)
{
    var vram = File.ReadAllBytes(Path.Combine(dumps, $"dump-{f}-vram.bin"));
    var differ = new SortedSet<int>();
    for (int a = 0; a < 0x10000; a++) if (memory.VramWritten[a] && vram[a] != memory.Vram[a]) differ.Add(a / 2);
    int stray = 0;
    foreach (int word in new[] { LogoScreen.Bg1MapWord, LogoScreen.Bg2MapWord })
        for (int i = 0x400; i < 0x1000; i++) if ((vram[2 * (word + i)] | vram[2 * (word + i) + 1]) != 0) stray++;
    Console.WriteLine($"dump {f}: set-up words differing {differ.Count} ({string.Join(' ', differ.Select(w => "$" + w.ToString("X4")))}); " +
        $"entries set outside the first screens {stray}");
}
var palette = LogoScreen.Palette(rom);
var cgram = File.ReadAllBytes(Path.Combine(dumps, $"dump-{frames[0]}-cgram.bin"));
Console.WriteLine($"palette vs dump {frames[0]}: {Enumerable.Range(0, 256).Count(c => Palettes.Colour(palette, c) != Palettes.Colour(cgram, c))} colours differ");
