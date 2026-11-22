using Axelay.Assets.Pack;
using Axelay.RomTools;

namespace Axelay.Convert;

public static partial class BasePackConverter
{
    /// <summary>
    /// M6 step 7: the intro story (mode 2, bank 5): per scene screens/intro-&lt;scene&gt;/screen.json (video memory as the scene's set-up
    /// leaves it, the set-ups run one after the other: RomTools IntroScreens) with its tile sheets and target palette, and screens/intro/intro.json
    /// (the scenes' palette loads and PPU words, the tables the logic reads). Checked against the dumps of captures/intro-20261117/poweron
    /// (tools/analysis/intro-screens.cs: every byte the replay knows equals the dumps).
    /// </summary>
    private static void WriteIntro(SnesRom rom, PackWriter w)
    {
        var memory = IntroScreens.StartMemory(rom);
        var target = new int[256];
        for (int i = 1; i < 256; i++) target[i] = 0x7FFF;   // the boot's: colour 0 black, the rest white (Verified: the capture's t rows)
        var startTarget = target.ToList();
        var scenes = new List<IntroSceneInfo>();
        foreach (var scene in IntroScreens.Scenes)
        {
            IntroScreens.SetUp(rom, scene, memory);
            var loads = Palettes.ReadList(rom, scene.PaletteProgram).Select(item =>
            {
                bool live = item.Destination >= Palettes.Base;
                int first = (item.Destination - (live ? Palettes.Base : 0x2000)) / 2;
                var colours = Enumerable.Range(0, item.Bytes.Length / 2).Select(i => item.Bytes[2 * i] | item.Bytes[2 * i + 1] << 8).ToList();
                if (!live) for (int i = 0; i < colours.Count; i++) target[first + i] = colours[i];
                return new IntroPaletteLoad(live ? "live" : "target", first, colours);
            }).ToList();
            string name = "intro-" + scene.Name;
            w.WriteJson($"palettes/screen-{name}.json", new PaletteFile($"screen-{name}",
                [.. target.Select(c => Bgr555.ToHex(c))], [.. target], [],
                $"The fades' target ($7E:2000) once the {scene.Name} scene's set-up ran its palette program $01:{scene.PaletteProgram:X4} (the earlier scenes' " +
                "colours stay where it loads none). What the screen shows is faded from it by the logic (Core IntroScreen)."));
            WriteIntroScreen(w, scene, name, memory);
            scenes.Add(new IntroSceneInfo(scene.Name, name, loads, scene.Name == "clouds" ? 7 : 1, scene.Main, scene.Sub, scene.MathControl, scene.Math,
                $"Set-up ${scene.Start:X6}-${scene.End:X6}."));
        }

        List<int> Colours(int address, int count) => [.. Enumerable.Range(0, count).Select(i => rom.Word(address >> 16, (address & 0xFFFF) + 2 * i))];
        var frames = new SortedDictionary<string, List<int[]>>(StringComparer.Ordinal);
        void Frame(int address) => frames[$"$04:{address:X4}"] = WeaponSelect.Definition(rom, 0x040000 | address);
        for (int a = 0xEB37; a <= 0xEBCB; a += 4) Frame(a);   // the sparks ($EB37 + 4 k, k < 30) and the explosions ($EBAF, $EBBF + 0-12)
        foreach (int a in new[] { 0xEC97, 0xEC9B, 0xEC9F }) Frame(a);   // the hand
        for (int a = 0xEE0B; a <= 0xEE53; a += 4) Frame(a);   // the clouds' objects, the ship, its beams
        var script = new List<int[]>();
        for (int p = 0x8B74; ; p += 4)
        {
            script.Add([rom.Word(0x13, p), rom.Word(0x13, p + 2)]);
            if (rom.Word(0x13, p) == 0xFFFF) break;
        }
        int cloudSets = script.Where(e => e[0] != 0xFFFF && (e[1] & 0x8000) != 0).Max(e => e[1] & 0xF) + 1;
        w.WriteJson("screens/intro/intro.json", new IntroFile(
            "The intro story (mode 2, $05:8000; docs/flow-findings.md section 9). See PackModel IntroFile for the fields.",
            scenes, startTarget,
            [.. Enumerable.Range(0, 6).Select(k => Colours(0x04D0C7 + rom.Word(0x01, 0xF75E + 2 * k), 16))],
            Colours(0x04D2AB, 16), Colours(0x04D5AD, 16), Colours(0x04D68D, 16), Colours(0x04DCFD, 16),
            [.. Enumerable.Range(0, cloudSets).Select(n => Colours(0x04DCBD + 32 * n, 16))], script, frames));
    }

    /// <param name="mode7">The scene is mode 7 (default: the clouds).</param>
    /// <param name="note">The screen's note (default: the intro's); the ending's mode 7 map is built by $05:9089.</param>
    /// <param name="moreBg1Maps">More BG1 maps (VRAM words) the logic switches to, as layers "bg1-&lt;word&gt;".</param>
    /// <param name="minTiles">At least this many tiles in each BG sheet (tiles only the logic writes into a map: the ending's pilot text).</param>
    private static void WriteIntroScreen(PackWriter w, IntroScreens.Scene scene, string name, LoadedMemory memory, bool? mode7 = null,
        string? note = null, int[]? moreBg1Maps = null, int minTiles = 0)
    {
        var chr = new SortedDictionary<string, ChrSheetInfo>(StringComparer.Ordinal);
        var layers = new List<ScreenLayerInfo>();
        var vram = memory.Vram;
        if (mode7 ?? scene.Name == "clouds")
        {
            // mode 7: the map is the low bytes of words 0-$3FFF (128 x 128), the pixels the high bytes (256 tiles of 8 x 8 bytes)
            var map = Enumerable.Range(0, 0x4000).Select(i => (int)vram[2 * i]).ToList();
            CheckKnown(memory, map.Distinct().SelectMany(t => Enumerable.Range(64 * t, 64)).Select(word => 2 * word + 1), name, "mode 7 tile");
            var pixels = Enumerable.Range(0, 0x4000).Select(i => vram[2 * i + 1]).ToArray();
            chr["m7"] = Sheet(w, $"{name}-m7", pixels, 0, 256, 8, "the high bytes of VRAM words 0-$3FFF ($7F:8000 by $00:8869)");
            layers.Add(new ScreenLayerInfo("bg1", "m7", 0, 0, 128, 128, map,
                $"Mode 7: tile numbers (the low bytes of words 0-$3FFF, built by {(note == null ? "$05:904C" : "$05:9089")} at $7F:C000 and sent by $00:883A); the map wraps."));
        }
        else
        {
            var maps = new List<(string, int, int)> { ("bg1", scene.Bg1Map, (scene.Chr & 0xF) << 12), ("bg2", scene.Bg2Map, (scene.Chr >> 4) << 12) };
            foreach (int word in moreBg1Maps ?? []) maps.Add(($"bg1-{word:X4}", word >> 10 << 2 | scene.Bg1Map & 3, (scene.Chr & 0xF) << 12));
            if (note != null && ((scene.Main | scene.Sub) & 2) == 0) maps.RemoveAt(1);   // the ending's scenes without BG2 (its map is other data)
            foreach (var (layerName, mapReg, chrBase) in maps)
            {
                int mapWord = (mapReg >> 2) << 10, columns = (mapReg & 1) != 0 ? 64 : 32, rows = (mapReg & 2) != 0 ? 64 : 32;
                // screens of 32 x 32 in video memory order (top left, top right, bottom left, bottom right) as one row-major map
                var entries = new List<int>();
                for (int y = 0; y < rows; y++)
                    for (int x = 0; x < columns; x++)
                    {
                        int screen = (x >= 32 ? 1 : 0) + (y >= 32 ? (columns == 64 ? 2 : 1) : 0);
                        int word = mapWord + 0x400 * screen + 32 * (y % 32) + x % 32;
                        entries.Add(vram[2 * word] | vram[2 * word + 1] << 8);
                    }
                // the ending's earth: its BG1 maps' rows 28-31 are stale words (the ship's mode 7 bytes); the two tiles there no replayed load
                // wrote ($300, $392: the last stage's leftovers) are drawn as tile 0 (Hypothesis: blank in the original too; dumps show no picture)
                if (note != null)
                    for (int i = 0; i < entries.Count; i++)
                        if (Enumerable.Range(2 * (chrBase + 16 * (entries[i] & 0x3FF)), 32).Any(b => !memory.VramWritten[b & 0xFFFF])) entries[i] = 0;
                string key = $"bg-{chrBase:X4}";
                CheckKnown(memory, entries.Select(e => e & 0x3FF).Distinct().SelectMany(t => Enumerable.Range(2 * (chrBase + 16 * t), 32)), name, $"{layerName} tile");
                layers.Add(new ScreenLayerInfo(layerName, key, 0, mapWord, columns, rows, entries,
                    $"$210{(layerName == "bg1" ? 7 : 8)} = ${mapReg:X2}: {columns} x {rows} entries row by row (the original's 32 x 32 screens joined)."));
            }
            // one sheet per tile base, as many tiles as the layers using it need
            foreach (var group in layers.GroupBy(l => l.Chr))
            {
                int count = (group.SelectMany(l => l.Entries).Max(e => e & 0x3FF) + 16) / 16 * 16, word = System.Convert.ToInt32(group.Key[3..], 16);
                count = Math.Max(count, (minTiles + 15) / 16 * 16);
                chr[group.Key] = Sheet(w, $"{name}-{group.Key}", vram, 2 * word, count, 4, $"VRAM word ${word:X4}");
            }
        }
        if ((scene.Main | scene.Sub) is var on && (on & 0x10) != 0 || scene.Name is "planet" or "hand")
        {
            chr["obj-page0"] = Sheet(w, $"{name}-obj0", vram, 2 * 0x6000, 256, 4, "VRAM word $6000 (sprite tiles 0-255; bytes no load wrote: zero)");
            chr["obj-page1"] = Sheet(w, $"{name}-obj1", vram, 2 * 0x7000, 256, 4, "VRAM word $7000 (sprite tiles 256-511; bytes no load wrote: zero)");
        }
        w.WriteJson($"screens/{name}/screen.json", new ScreenFile(name,
            note ?? $"The intro's {scene.Name} scene as its set-up (${scene.Start:X6}) leaves video memory (RomTools IntroScreens); its logic (Core IntroScreen) " +
            "scrolls the layers, fades the palette and draws the sprites; intro.json has its PPU words.",
            $"palettes/screen-{name}.json", chr, layers, scene.Main, [], []));
    }

    private static ChrSheetInfo Sheet(PackWriter w, string file, byte[] data, int start, int tiles, int bpp, string source)
    {
        var path = $"chr/{file}.png";
        w.WritePng(path, TileSheet(data, start, tiles, bpp));
        return new ChrSheetInfo(path, bpp, tiles, source);
    }

    private static void CheckKnown(LoadedMemory memory, IEnumerable<int> bytes, string screen, string what)
    {
        foreach (int b in bytes)
            if (!memory.VramWritten[b & 0xFFFF])
                throw new InvalidDataException($"{screen}: a {what} uses VRAM byte ${b:X4}, which no load the converter replays wrote");
    }
}
