// ending-screens.cs: M6 step 8. Replays the ending's set-ups (RomTools EndingScreens) and compares video memory with the dumps of
// captures/ending-20261117/normal: per $400-word block, bytes the replay wrote that differ (low / high bytes counted apart).
// Research aid. Usage: dotnet build tools/analysis/ending-screens.cs -o <dir>; dotnet <dir>/ending-screens.dll <rom> <dump folder>
#:project ../../src/Axelay.RomTools/Axelay.RomTools.csproj
using Axelay.RomTools;

var rom = SnesRom.Load(args[0]);
string dumps = args[1];
var memory = new LoadedMemory();
foreach (var scene in EndingScreens.Scenes)
{
    EndingScreens.SetUp(rom, scene, memory);
    int frame = scene.DumpFrames[0];
    var vram = File.ReadAllBytes(Path.Combine(dumps, $"dump-{frame}-vram.bin"));
    Console.WriteLine($"{scene.Name} at {frame}");
    for (int block = 0; block < 32; block++)
    {
        int lo = 0, hi = 0, known = 0, first = -1;
        for (int i = 0x800 * block; i < 0x800 * (block + 1); i++)
        {
            if (!memory.VramWritten[i]) continue;
            known++;
            if (memory.Vram[i] == vram[i]) continue;
            if (first < 0) first = i;
            if ((i & 1) == 0) lo++; else hi++;
        }
        if (lo + hi > 0) Console.WriteLine($"  words ${0x400 * block:X4}: {lo} low, {hi} high differ of {known} known, first byte ${first:X4}: replay {memory.Vram[first]:X2} dump {vram[first]:X2}");
    }
}
