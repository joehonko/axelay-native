using Axelay.Assets.Pack;
using Axelay.RomTools;

namespace Axelay.Convert;

public static partial class BasePackConverter
{
    /// <summary>
    /// M6 step 8: the ending (mode $0C, bank 4): per scene screens/ending-&lt;scene&gt;/screen.json (video memory as the scene's set-up leaves it;
    /// RomTools EndingScreens) with its tile sheets and target palette, and screens/ending/ending.json (the scenes' palette loads and PPU words,
    /// the tables the logic reads). Checked against the dumps of captures/ending-20261117/normal (Axelay.RomTools.Tests EndingScreensTests).
    /// </summary>
    private static void WriteEnding(SnesRom rom, PackWriter w)
    {
        var memory = new LoadedMemory();
        var target = new int[256];
        var scenes = new List<IntroSceneInfo>();
        List<List<int[]>>? patches = null;
        var text = new List<int[]>();
        for (int p = 0x8C00; rom.Word(0x13, p) != 0; p += 4) text.Add([rom.Word(0x13, p), rom.Word(0x13, p + 2)]);
        int textTiles = text.Max(e => (e[1] & 0x3FF) + 0x12);   // a character is tiles t, t + 1, t + $10, t + $11
        foreach (var scene in EndingScreens.Scenes)
        {
            EndingScreens.SetUp(rom, scene, memory);
            if (scene.Name == "ship") patches = EndingScreens.ShipPatches(memory);
            var loads = Palettes.ReadList(rom, scene.PaletteProgram).Select(item =>
            {
                bool live = item.Destination >= Palettes.Base;
                int first = (item.Destination - (live ? Palettes.Base : 0x2000)) / 2;
                var colours = Enumerable.Range(0, item.Bytes.Length / 2).Select(i => item.Bytes[2 * i] | item.Bytes[2 * i + 1] << 8).ToList();
                if (!live) for (int i = 0; i < colours.Count; i++) target[first + i] = colours[i];
                return new IntroPaletteLoad(live ? "live" : "target", first, colours);
            }).ToList();
            string name = "ending-" + scene.Name;
            w.WriteJson($"palettes/screen-{name}.json", new PaletteFile($"screen-{name}",
                [.. target.Select(c => Bgr555.ToHex(c))], [.. target], [],
                $"The fades' target ($7E:2000) once the ending's {scene.Name} set-up ran its palette program $01:{scene.PaletteProgram:X4} (the earlier " +
                "scenes' colours stay where it loads none; colours the ending's first set-up does not load start black here). What the screen shows is " +
                "set and faded by the logic (Core EndingScreen)."));
            bool mode7 = EndingScreens.IsMode7(scene);
            WriteIntroScreen(w, scene, name, memory, mode7,
                $"The ending's {scene.Name} scene as its set-up (${scene.Start:X6}) leaves video memory (RomTools EndingScreens); its logic (Core " +
                "EndingScreen) sets the palette, matrix and scrolls and draws the sprites and the texts; ending.json has its PPU words.",
                scene.Name == "earth" ? EndingScreens.EarthMaps[1..] : null, scene.Name == "pilot" ? textTiles : 0);
            if (scene.Name == "pilot")
                CheckKnown(memory, Enumerable.Range(0, textTiles).SelectMany(t => Enumerable.Range(2 * (0x6000 + 16 * t), 32)), name, "text tile");
            scenes.Add(new IntroSceneInfo(scene.Name, name, loads, mode7 ? 7 : 1, scene.Main, scene.Sub, scene.MathControl, scene.Math,
                $"Set-up ${scene.Start:X6}-${scene.End:X6}."));
        }

        List<int> Words(int address, int count) => [.. Enumerable.Range(0, count).Select(i => rom.Word(address >> 16, (address & 0xFFFF) + 2 * i))];
        List<int> Bytes(int address, int count) => [.. Enumerable.Range(0, count).Select(i => (int)rom.Byte(address >> 16, (address & 0xFFFF) + i))];
        var frames = new SortedDictionary<string, List<int[]>>(StringComparer.Ordinal);
        foreach (int a in new[] { 0xF207, 0xF20B, 0xF20F, 0xF387 }) frames[$"$04:{a:X4}"] = WeaponSelect.Definition(rom, 0x040000 | a);
        var small = new SortedDictionary<string, List<int[]>>(StringComparer.Ordinal);
        void Small(int first, int count) { for (int k = 0; k < count; k++) small[$"$04:{first + 4 * k:X4}"] = WeaponSelect.Definition(rom, 0x040000 | first + 4 * k); }
        Small(0xF33F, 4);    // $04:9EC1: debris kinds 1 and 3
        Small(0xF34F, 8);    // $04:9EDA: kind 0
        Small(0xF473, 8);    // $04:9EF4: kind 2
        Small(0xF49B, 16);   // $04:A4ED: the ship flying to the earth
        w.WriteJson("screens/ending/ending.json", new EndingFile(
            "The ending (mode $0C, $04:9589; docs/flow-findings.md section 10). See PackModel EndingFile for the fields.",
            scenes, Words(0x04E227, 80), text, [.. Enumerable.Range(0, 16).Select(p => Bytes(0x1AF993 + 32 * p, 32))],
            Bytes(0x01F319, 0xF368 - 0xF319), Bytes(0x01F368, 22), Words(0x04E953, 32), Words(0x04E973, 16), Words(0x04CAD3, 33),
            Words(0x04C9D5, 32), Words(0x1388E4, 4), Words(0x1388EC, 4), Words(0x1388F4, 256), frames, small, patches!));
    }
}
