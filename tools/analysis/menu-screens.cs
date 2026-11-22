// menu-screens.cs: M6 step 2. Checks RomTools MenuScreens (each menu screen's loads, set-up texts and palette) against the
// video-memory and palette dumps of log-flow.lua (AXELAY_DUMP_AT) in captures/flow-20261116/dumps. Per shown layer: the map
// entries that differ from the dump (by row), and the tiles the dump's map uses whose bytes the replay does not give; the
// sprite tiles; the palette colours that differ.
// Usage: dotnet build tools/analysis/menu-screens.cs -o <dir>; dotnet <dir>/menu-screens.dll <rom> <dumps folder>
#:project ../../src/Axelay.RomTools/Axelay.RomTools.csproj
using Axelay.RomTools;

var rom = SnesRom.Load(args[0]);
string dumps = args[1];
var screens = new (MenuScreens.Screen Screen, string Dump, LoadedMemory Memory, byte[] Palette)[]
{
    (MenuScreens.Title, "title/dump-1650", MenuScreens.TitleMemory(rom), MenuScreens.TitlePalette(rom)),
    (MenuScreens.SetupScreen(rom, 0, MenuScreens.PowerOnButtons, MenuScreens.PowerOnValues), "setup/dump-1600", MenuScreens.SetupMemory(rom), MenuScreens.ListPalette(rom, MenuScreens.SetupPaletteList)),
    (MenuScreens.Weapon, "start/dump-1500", MenuScreens.WeaponMemory(rom), MenuScreens.WeaponPalette(rom)),
    (MenuScreens.Continue, "gameover/dump-17700", MenuScreens.ContinueMemory(rom), MenuScreens.ContinuePalette(rom)),
};
foreach (var (screen, dump, memory, palette) in screens)
{
    MenuScreens.WithTexts(rom, memory, screen);
    var vram = File.ReadAllBytes(Path.Combine(dumps, dump + "-vram.bin"));
    Console.WriteLine($"== {screen.Name}");
    foreach (var layer in screen.Layers)
    {
        int words = layer.BitsPerPixel == 2 ? 8 : 16;
        var badTiles = new SortedSet<int>(); var badRows = new SortedDictionary<int, int>();
        for (int e = 0; e < 32 * layer.Rows; e++)
        {
            int a = 2 * (layer.MapWord + e);
            if (memory.Vram[a] != vram[a] || memory.Vram[a + 1] != vram[a + 1]) badRows[e / 32] = badRows.GetValueOrDefault(e / 32) + 1;
            int tile = (vram[a] | vram[a + 1] << 8) & 0x3FF, t = 2 * ((layer.ChrWord + tile * words) & 0x7FFF);
            for (int i = 0; i < 2 * words; i++) if (!memory.VramWritten[t + i] || memory.Vram[t + i] != vram[t + i]) { badTiles.Add(tile); break; }
        }
        Console.WriteLine($"  {layer.Name}: map entries differ by row {{{string.Join(" ", badRows.Select(r => $"{r.Key}:{r.Value}"))}}}; tiles used not from loads {badTiles.Count}: {string.Join(" ", badTiles.Take(20))}");
    }
    int objDiff = 0;
    for (int i = 2 * screen.ObjWord; i < 2 * screen.ObjWord + 0x4000; i++) if (memory.VramWritten[i] && memory.Vram[i] != vram[i]) objDiff++;
    var oam = File.ReadAllBytes(Path.Combine(dumps, dump + "-oam.bin"));
    var objTiles = Enumerable.Range(0, 128).Where(s => oam[4 * s + 1] < 224).Select(s => oam[4 * s + 2] | (oam[4 * s + 3] & 1) << 8).Distinct().Order().ToList();
    var objBad = objTiles.Where(t => Enumerable.Range(0, 32).Any(i => { int a = 2 * screen.ObjWord + 32 * t + i; return !memory.VramWritten[a] || memory.Vram[a] != vram[a]; })).ToList();
    Console.WriteLine($"  sprites: loaded bytes that differ {objDiff}; tiles on screen {objTiles.Count}, not from loads {objBad.Count}: {string.Join(" ", objBad.Take(20))}");
    var cgram = File.ReadAllBytes(Path.Combine(dumps, dump + "-cgram.bin"));
    var diff = Enumerable.Range(0, 256).Where(c => Palettes.Colour(palette, c) != (cgram[2 * c] | cgram[2 * c + 1] << 8)).ToList();
    Console.WriteLine($"  palette: {diff.Count} colours differ: {string.Join(" ", diff.Take(60))}");
}
