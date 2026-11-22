// intro-screens.cs: M6 step 7. Replays the intro's scene set-ups (bank 5) one after the other on one video memory and compares it
// with the dumps of captures/intro-20261117/poweron: per $400-word block, bytes the replay wrote that differ, and bytes it did not
// write that differ from 0 in the dump (unknown to the replay). Research aid for RomTools IntroScreens.
// Usage: dotnet build tools/analysis/intro-screens.cs -o <dir>; dotnet <dir>/intro-screens.dll <rom> <dump folder>
#:project ../../src/Axelay.RomTools/Axelay.RomTools.csproj
using Axelay.RomTools;

var rom = SnesRom.Load(args[0]);
string dumps = args[1];
var memory = IntroScreens.StartMemory(rom);
foreach (var scene in IntroScreens.Scenes)
{
    IntroScreens.SetUp(rom, scene, memory);
    foreach (int frame in scene.DumpFrames)
    {
        var vram = File.ReadAllBytes(Path.Combine(dumps, $"dump-{frame}-vram.bin"));
        Console.Write($"{scene.Name} @{frame}:");
        for (int block = 0; block < 32; block++)
        {
            int bad = 0, unknown = 0, ok = 0;
            for (int i = block * 0x800; i < (block + 1) * 0x800; i++)
                if (memory.VramWritten[i]) { if (memory.Vram[i] != vram[i]) bad++; else ok++; }
                else if (vram[i] != 0) unknown++;
            if (bad + unknown + ok > 0 && (bad > 0 || unknown > 0 || ok > 0))
                Console.Write($" {block * 0x400:X4}[{ok}/{bad}/{unknown}]");
        }
        Console.WriteLine();
    }
}
