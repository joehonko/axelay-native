using Axelay.Assets.Pack;
using Axelay.Convert;
using Axelay.RomTools;

// Axelay.Convert <rom> [outDir] [--spc-boot <spc-boot.bin>]: writes the base pack (default assets/base) from the ROM, then validates it.
// The sound chip's boot ROM is not in the game ROM: it comes from the dump file (BootRomFile: --spc-boot, AXELAY_SPC_BOOT, next to the ROM, Mesen/).
var rest = args.ToList();
string? bootPath = null;
int bootAt = rest.IndexOf("--spc-boot");
if (bootAt >= 0 && bootAt + 1 < rest.Count) { bootPath = rest[bootAt + 1]; rest.RemoveRange(bootAt, 2); }
if (rest.Count < 1)
{
    Console.Error.WriteLine("usage: Axelay.Convert <rom.sfc> [outDir (default assets/base)] [--spc-boot <spc-boot.bin>]");
    return 2;
}
var outDir = rest.Count > 1 ? rest[1] : Path.Combine("assets", "base");
Manifest manifest;
try { manifest = BasePackConverter.Convert(SnesRom.Load(rest[0]), outDir, BootRomFile.Load(bootPath, rest[0])); }
catch (PackSetupException e) { Console.Error.WriteLine(e.Message); return 1; }
catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException) { Console.Error.WriteLine(e.Message); return 1; }
var problems = PackValidator.Validate(outDir);
Console.WriteLine($"{outDir}: {manifest.Files.Count} files, {manifest.Skipped.Count} skipped items");
foreach (var s in manifest.Skipped) Console.WriteLine($"  skipped {s.Item}: {s.Reason}");
foreach (var p in problems) Console.Error.WriteLine($"  INVALID {p}");
return problems.Count == 0 ? 0 : 1;
