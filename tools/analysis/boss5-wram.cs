// boss5-wram.cs: M5 step 12ac2 research. Compares the stage 5 loader's work RAM ($7E:DB00-$E1FF and $7F:F080-$F3FF, the boss body's
// tile sources of $05:C340/$C2B6/$C310) with the dump captures/m5-12ac2/B/m93100.hex (work RAM $7E:DB00 to $7F:F3FF at frame 93,100).
// Usage: dotnet build tools/analysis/boss5-wram.cs -o <dir>; dotnet <dir>/boss5-wram.dll <rom> <dump hex file>
#:project ../../src/Axelay.RomTools/Axelay.RomTools.csproj
using Axelay.RomTools;

var rom = SnesRom.Load(args[0]);
var mem = Stage5Setup.LoadMemory(rom);
var hex = File.ReadAllText(args[1]).Trim();
var dump = Convert.FromHexString(hex);
void Cmp(string name, byte[] ram, int from, int to, int dumpAt)
{
    int same = 0, diff = 0, zeros = 0;
    for (int a = from; a < to; a++)
    {
        byte d = dump[dumpAt + a - from];
        if (ram[a] == d) { same++; if (d == 0) zeros++; } else diff++;
    }
    Console.WriteLine($"{name}: {same} same ({zeros} zero), {diff} different");
}
Cmp("7E:DB00-E1FF", mem.Wram7E, 0xDB00, 0xE200, 0);
Cmp("7F:F080-F3FF", mem.Wram7F, 0xF080, 0xF400, 0x1F080 - 0xDB00);
for (int a = 0xDB00; a < 0xE200; a++) if (mem.Wram7E[a] != dump[a - 0xDB00]) Console.Write($"{a:X4} ");
Console.WriteLine();
