namespace Axelay.Assets.Pack;

/// <summary>A menu screen's maps as its set-up leaves them (M6): the layers' entries with the screen's texts and single entries written over
/// them, addressed by VRAM word (each word belongs to the layer whose map holds it).</summary>
public static class ScreenMaps
{
    /// <summary>Per layer name its entries (a copy the caller may write over).</summary>
    public static Dictionary<string, int[]> Build(Pack pack, ScreenFile screen)
    {
        var maps = screen.Layers.ToDictionary(l => l.Name, l => l.Entries.ToArray());
        var texts = pack.Texts() ?? throw new InvalidDataException("texts.json is missing");
        foreach (var use in screen.Texts)
            foreach (var run in texts.Records[use.Text])
                for (int i = 0; i < run.Entries.Count; i++)
                    Put(screen, maps, run.Word + i, run.Entries[i] >= 0x10000 ? run.Entries[i] & 0xFFFF : run.Entries[i] | use.Base);
        foreach (var e in screen.Entries) Put(screen, maps, e.Word, e.Value);
        return maps;
    }

    /// <summary>Writes one entry at a VRAM word into the layer whose map holds it.</summary>
    public static void Put(ScreenFile screen, Dictionary<string, int[]> maps, int word, int value)
    {
        var layer = screen.Layers.FirstOrDefault(l => word >= l.MapWord && word < l.MapWord + l.Columns * l.Rows)
            ?? throw new InvalidDataException($"{screen.Name}: VRAM word ${word:X4} is in no layer's map");
        maps[layer.Name][word - layer.MapWord] = value;
    }
}
