// stage6-loads.cs: M5 step 12ah research. Lists the script's loads ($02:BFD7 table $04:A863 entries: sub-commands 06, 07, 08) of stage 6 in script order.
// Usage: dotnet build tools/analysis/stage6-loads.cs -o <dir>; dotnet <dir>/stage6-loads.dll <rom>
#:project ../../src/Axelay.RomTools/Axelay.RomTools.csproj
using Axelay.RomTools;

var rom = SnesRom.Load(args[0]);
foreach (var r in StageScript.Read(rom, 5).Where(r => r.IsCommand && r.Command is 6 or 7 or 8).OrderBy(r => r.Position))
{
    var e = TileLoads.Read(rom, r.CommandArgument);
    int len = e.Source == 0 ? 0 : TileLoads.Data(rom, e).Length;
    Console.WriteLine($"pos {r.Position,5} cmd {r.Command:X2} arg {r.CommandArgument:X2}: source ${e.Source:X6} data ${len:X} -> buffer ${e.Buffer:X6}, VRAM word ${e.VramWord:X4}, ${e.Bytes:X} bytes");
}
