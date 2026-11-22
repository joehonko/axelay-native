using Axelay.Assets.Pack;
using Axelay.Assets.Png;
using Axelay.PackView;

// Axelay.PackView [packDir (default assets/base)] [outDir (default captures/pack-preview)]
// Loads a pack (no ROM needed), validates it and writes preview pictures: each stage layer, its metatile set as written
// in the pack, the stage's BG3 picture if it has one, and a sheet of the sprite frames.
// Axelay.PackView --screen <packDir> <stage> <bg1X> <bg1Y> <bg2X> <bg2Y> <bg3X> <bg3Y> <out.png> [tile load arguments, hex...]
// writes one 256 x 224 screen of the stage's layers at those positions (Previews.Screen), with the given script tile loads
// applied in order, e.g. to compare with a screenshot.
// Axelay.PackView --menu <packDir> <screen> <out.png> [layer:x:y ...] draws a menu screen (screens/<screen>) with the given layer scrolls.
if (args.Length >= 4 && args[0] == "--menu")
{
    var scrolls = args[4..].Select(a => a.Split(':')).ToDictionary(p => p[0], p => (int.Parse(p[1]), int.Parse(p[2])));
    PngCodec.Save(args[3], MenuScreenPreview.Draw(Pack.Load(args[1]), args[2], scrolls));
    Console.WriteLine($"wrote {args[3]}");
    return 0;
}
if (args.Length >= 10 && args[0] == "--screen")
{
    var p = args[3..9].Select(int.Parse).ToArray();
    var screenPack = Pack.Load(args[1]);
    var tileLoads = screenPack.Stage(args[2]).TileLoads ?? [];
    var applied = args[10..].Select(a => tileLoads.Single(l => l.Argument == System.Convert.ToInt32(a, 16)));
    PngCodec.Save(args[9], Previews.Screen(screenPack, args[2], p[0], p[1], p[2], p[3], p[4], p[5], applied));
    Console.WriteLine($"wrote {args[9]}");
    return 0;
}
var packDir = args.Length > 0 ? args[0] : Path.Combine("assets", "base");
var outDir = args.Length > 1 ? args[1] : Path.Combine("captures", "pack-preview");

var problems = PackValidator.Validate(packDir);
foreach (var p in problems) Console.Error.WriteLine($"INVALID {p}");
if (problems.Count > 0) return 1;

var pack = Pack.Load(packDir);
Directory.CreateDirectory(outDir);
foreach (var stageFile in pack.Manifest.Files.Keys.Where(f => f.StartsWith("stages/") && f.EndsWith("/stage.json")))
{
    var name = stageFile.Split('/')[1];
    var stage = pack.Stage(name);
    foreach (var layer in stage.Layers)
    {
        var path = Path.Combine(outDir, $"{name}-{layer.Name}.png");
        PngCodec.Save(path, Previews.Layer(pack, name, layer));
        Console.WriteLine($"wrote {path}");
        // the layer again with each BG tile load of the script (e.g. the mid-boss's tiles), as it looks once loaded
        foreach (var load in (stage.TileLoads ?? []).Where(l => l.Target == TileLoadInfo.Bg))
        {
            path = Path.Combine(outDir, $"{name}-{layer.Name}-load-{load.Argument:X2}.png");
            PngCodec.Save(path, Previews.Layer(pack, name, layer, load));
            Console.WriteLine($"wrote {path}");
        }
    }
    if (stage.Bg3 != null)
    {
        var path = Path.Combine(outDir, $"{name}-bg3.png");
        PngCodec.Save(path, Previews.Bg3(pack, name));
        Console.WriteLine($"wrote {path}");
    }
}
// the menu screens (M6): each as its set-up leaves it, unscrolled
foreach (var screenFile in pack.Manifest.Files.Keys.Where(f => f.StartsWith("screens/") && f.EndsWith("/screen.json")))
{
    var name = screenFile.Split('/')[1];
    var path = Path.Combine(outDir, $"screen-{name}.png");
    PngCodec.Save(path, MenuScreenPreview.Draw(pack, name));
    Console.WriteLine($"wrote {path}");
}
var frames = Path.Combine(outDir, "frames.png");
PngCodec.Save(frames, Previews.Frames(pack));
Console.WriteLine($"wrote {frames}");
Console.WriteLine($"{pack.Manifest.Skipped.Count} items the pack lists as skipped (see manifest.json)");
return 0;
