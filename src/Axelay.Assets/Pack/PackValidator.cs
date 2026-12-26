using Axelay.Assets.Png;

namespace Axelay.Assets.Pack;

/// <summary>
/// Checks a pack: every file listed in the manifest exists with its SHA-256, no file is unlisted, and the sections parse
/// and refer to things that exist (stage files, maps, metatiles, tile sheets, frame images).
/// </summary>
public static class PackValidator
{
    /// <summary>A check before play: the first listed file that is missing, or that differs from the manifest and cannot be read any
    /// more (cut short, say); null when there is none. A changed file that still reads is fine (an edited pack), but changed JSON must
    /// still hold what the game needs: the sections are then checked as after a build.</summary>
    public static string? FirstUnreadable(Pack pack)
    {
        bool jsonChanged = false;
        foreach (var (file, sha) in pack.Manifest.Files)
        {
            var path = pack.FullPath(file);
            if (!File.Exists(path)) return $"{file} is missing.";
            var bytes = File.ReadAllBytes(path);
            if (Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)).Equals(sha, StringComparison.OrdinalIgnoreCase)) continue;
            try
            {
                if (bytes.Length == 0) throw new InvalidDataException();
                if (file.EndsWith(".png")) PngCodec.Decode(bytes);
                else if (file.EndsWith(".json") || file.EndsWith(".tmj"))   // .tmj: the stage maps, JSON too
                {
                    using (System.Text.Json.JsonDocument.Parse(File.ReadAllText(path))) { }
                    jsonChanged = true;
                }
            }
            catch (Exception) { return $"{file} cannot be read."; }
        }
        return jsonChanged ? SectionProblems(pack).FirstOrDefault() : null;
    }

    public static IReadOnlyList<string> Validate(string root)
    {
        var problems = new List<string>();
        Pack pack;
        try { pack = Pack.Load(root); }
        catch (Exception e) { return [e.Message]; }

        foreach (var (file, sha) in pack.Manifest.Files)
        {
            string path;
            try { path = pack.FullPath(file); }
            catch (InvalidDataException e) { problems.Add(e.Message); continue; }
            if (!File.Exists(path)) problems.Add($"missing: {file}");
            else if (Pack.Sha256(path) != sha) problems.Add($"changed: {file}");
        }
        foreach (var path in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(root, path).Replace(Path.DirectorySeparatorChar, '/');
            if (relative != "manifest.json" && !pack.Manifest.Files.ContainsKey(relative)) problems.Add($"unlisted: {relative}");
        }
        return problems.Count > 0 ? problems : SectionProblems(pack);
    }

    /// <summary>What is wrong with the contents of the files: each section parses and refers to things that exist.</summary>
    private static List<string> SectionProblems(Pack pack)
    {
        var problems = new List<string>();
        void Check(string what, Action action)
        {
            try { action(); }
            catch (Exception e) { problems.Add($"{what}: {e.Message}"); }
        }

        foreach (var file in pack.Manifest.Files.Keys)
        {
            if (file.EndsWith(".png")) Check(file, () => pack.ReadPng(file));
            if (file.StartsWith("palettes/")) Check(file, () =>
            {
                var p = pack.ReadJson<PaletteFile>(file);
                if (p.Colours.Count != 256 || p.Raw.Count != 256) throw new InvalidDataException("a palette has 256 colours");
            });
        }

        if (pack.Manifest.Files.ContainsKey("sound.json")) Check("sound.json", () => pack.Sound());
        if (pack.Manifest.Files.ContainsKey("hud.json")) Check("hud.json", () =>
        {
            var hud = pack.Hud()!;
            Require(pack, hud.Chr);
            if (hud.Icons.ById.Any(states => states.Count != 4 || states.Any(e => e.Count != 0 && e.Count != 2 * hud.Icons.Width)))
                throw new InvalidDataException("weapon icons: four states per id, each none or two rows of width entries");
        });

        foreach (var stageFile in pack.Manifest.Files.Keys.Where(f => f.StartsWith("stages/") && f.EndsWith("/stage.json")))
        {
            var name = stageFile.Split('/')[1];
            Check(stageFile, () =>
            {
                var stage = pack.Stage(name);
                Require(pack, stage.Palette);
                Require(pack, $"stages/{name}/{stage.Script}");
                pack.ReadJson<ScriptFile>($"stages/{name}/{stage.Script}");
                foreach (var chr in stage.Chr.Values) Require(pack, chr.File);
                foreach (var load in stage.TileLoads ?? [])
                {
                    if (load.Target == TileLoadInfo.Bg2Map)
                    {
                        if (load.Entries?.Count != load.TileCount || load.FirstTile < 0 || load.FirstTile + load.TileCount > 2048)
                            throw new InvalidDataException($"tile load {load.Argument}: the BG2 map entries do not fit");
                        continue;
                    }
                    int tiles = load.Target switch
                    {
                        TileLoadInfo.Bg => 1024,
                        TileLoadInfo.Obj => 512,
                        _ => throw new InvalidDataException($"tile load {load.Argument}: unknown target '{load.Target}'"),
                    };
                    if (!stage.Chr.TryGetValue(load.Chr, out var sheet)) throw new InvalidDataException($"tile load {load.Argument}: unknown chr '{load.Chr}'");
                    if (load.FirstTile < 0 || load.TileCount < 1 || load.FirstTile + load.TileCount > tiles || load.TileCount > sheet.TileCount)
                        throw new InvalidDataException($"tile load {load.Argument}: tiles {load.FirstTile}+{load.TileCount} do not fit");
                }
                if (stage.View is not (null or StageFile.Top or StageFile.Side)) throw new InvalidDataException($"unknown view '{stage.View}'");
                if (stage.Sprites != null) Require(pack, $"stages/{name}/{stage.Sprites}");
                if (stage.Sprites != null || name == "stage1")
                {
                    var sprites = pack.Sprites(name, stage);
                    var sheets = sprites.ShipFrames.Select(f => f.Sheet).Concat(sprites.StageUploads.Select(u => u.Sheet))
                        .Concat(sprites.Weapons.Select(x => x.Sheet)).Concat(sprites.EnemyCycle is { } cycle ? [cycle.Sheet] : []);
                    foreach (var sheet in sheets.Distinct())
                        if (!stage.Chr.ContainsKey(sheet)) throw new InvalidDataException($"sprites: unknown chr '{sheet}'");
                }
                if (stage.Ground != null)
                {
                    Require(pack, $"stages/{name}/{stage.Ground}");
                    if (pack.Ground(name, stage)!.Tiles.Count != 1024) throw new InvalidDataException("ground: 1024 tiles");
                }
                if (stage.Bg3 != null)
                {
                    Require(pack, $"stages/{name}/{stage.Bg3}");
                    var bg3 = pack.Bg3(name, stage)!;
                    if (!stage.Chr.TryGetValue(bg3.Chr, out var sheet)) throw new InvalidDataException($"bg3: unknown chr '{bg3.Chr}'");
                    if (bg3.Entries.Count != bg3.Columns * bg3.Rows) throw new InvalidDataException("bg3: entries are rows x columns");
                    if (bg3.Entries.Any(e => (e & 0x3FF) >= bg3.FirstTile + sheet.TileCount))
                        throw new InvalidDataException("bg3: a tile number is past the sheet");
                    if (bg3.FirstRow + bg3.Rows > (bg3.MapRows ?? 32)) throw new InvalidDataException("bg3: rows past the map height");
                    if (bg3.Animation is { } anim && (anim.Frames.Count == 0 || anim.StepsPerFrame <= 0 || anim.FirstRow < bg3.FirstRow
                            || anim.FirstRow + anim.Rows > bg3.FirstRow + bg3.Rows || anim.Frames.Any(f => f.Count != anim.Rows * bg3.Columns)
                            || anim.Frames.SelectMany(f => f).Any(e => (e & 0x3FF) >= bg3.FirstTile + sheet.TileCount)))
                        throw new InvalidDataException("bg3: animation frames must be rows x columns entries within the picture");
                }
                if (stage.Scroll != null && stage.View == StageFile.Side)
                {
                    Require(pack, $"stages/{name}/{stage.Scroll}");
                    var side = pack.SideScroll(name, stage)!;
                    if (side.Layers.Count != 2) throw new InvalidDataException("side scroll: two layers");
                    if (side.Gradient.Count != 224) throw new InvalidDataException("side scroll: a gradient colour per line 0-223");
                    if (side.StarLines <= 0 || side.StarsFirstLine is < 0 or >= 224) throw new InvalidDataException("side scroll: star lines");
                    if (!stage.Layers.Any(l => l.Name == side.GradientLayer)) throw new InvalidDataException($"side scroll: unknown layer '{side.GradientLayer}'");
                }
                foreach (var layer in stage.Layers)
                {
                    if (!stage.Chr.ContainsKey(layer.Chr)) throw new InvalidDataException($"layer {layer.Name}: unknown chr '{layer.Chr}'");
                    if (layer.Direction is not (null or StageLayerInfo.Up or StageLayerInfo.Right))
                        throw new InvalidDataException($"layer {layer.Name}: unknown direction '{layer.Direction}'");
                    var grid = pack.Layer(name, layer);
                    if (grid.WidthInMetatiles != layer.WidthInMetatiles || grid.RowCount != layer.RowCount)
                        throw new InvalidDataException($"layer {layer.Name}: map size differs from stage.json");
                    for (int r = 0; r < grid.RowCount; r++)
                        for (int c = 0; c < grid.WidthInMetatiles; c++)
                            if (!grid.HasMetatile(grid.Cell(c, r).Number))
                                throw new InvalidDataException($"layer {layer.Name}: cell ({c},{r}) uses metatile {grid.Cell(c, r).Number}, not in {layer.Metatiles}");
                }
            });
        }

        // menu screens (M6): sheets, palette and texts exist; maps have columns x rows entries; every text run and entry lands in a layer
        TextsFile? texts = null;
        if (pack.Manifest.Files.ContainsKey("texts.json")) Check("texts.json", () => texts = pack.Texts());
        if (texts != null) Check("texts.json", () =>
        {
            foreach (var t in texts.Tables)
                foreach (var r in t.Records)
                    if (!texts.Records.ContainsKey(r)) throw new InvalidDataException($"table {t.Name}: record {r} is missing");
        });
        foreach (var screenFile in pack.Manifest.Files.Keys.Where(f => f.StartsWith("screens/") && f.EndsWith("/screen.json")))
            Check(screenFile, () =>
            {
                var screen = pack.Screen(screenFile.Split('/')[1]);
                Require(pack, screen.Palette);
                foreach (var sheet in screen.Chr.Values) Require(pack, sheet.File);
                bool InLayer(int word) => screen.Layers.Any(l => word >= l.MapWord && word < l.MapWord + l.Columns * l.Rows);
                foreach (var layer in screen.Layers)
                {
                    if (!screen.Chr.ContainsKey(layer.Chr)) throw new InvalidDataException($"layer {layer.Name}: no sheet '{layer.Chr}'");
                    if (layer.Entries.Count != layer.Columns * layer.Rows) throw new InvalidDataException($"layer {layer.Name}: {layer.Entries.Count} entries, expected {layer.Columns * layer.Rows}");
                    if (layer.TileSize is not (null or 8 or 16)) throw new InvalidDataException($"layer {layer.Name}: tile size {layer.TileSize} (8 or 16)");
                }
                foreach (var use in screen.Texts)
                {
                    if (texts == null || !texts.Records.TryGetValue(use.Text, out var runs)) throw new InvalidDataException($"text {use.Text} is not in texts.json");
                    foreach (var run in runs)
                        if (!InLayer(run.Word) || !InLayer(run.Word + Math.Max(0, run.Entries.Count - 1))) throw new InvalidDataException($"text {use.Text}: run at ${run.Word:X4} is outside the layers");
                }
                foreach (var e in screen.Entries)
                    if (!InLayer(e.Word)) throw new InvalidDataException($"entry at ${e.Word:X4} is outside the layers");
            });

        if (pack.Manifest.Files.ContainsKey("screens/logo/logo.json"))
            Check("screens/logo/logo.json", () =>
            {
                var logo = pack.Logo()!;
                if (!pack.Manifest.Files.ContainsKey("screens/logo/screen.json")) throw new InvalidDataException("no screens/logo/screen.json");
                var bg1 = pack.Screen("logo").Layers.FirstOrDefault(l => l.Name == "bg1") ?? throw new InvalidDataException("the logo has no bg1");
                if (logo.Frames.Count == 0) throw new InvalidDataException("no frames");
                foreach (var f in logo.Frames)
                    if (logo.FrameWord < bg1.MapWord || logo.FrameWord + f.Count > bg1.MapWord + bg1.Columns * bg1.Rows)
                        throw new InvalidDataException($"a frame at ${logo.FrameWord:X4} is outside bg1");
                foreach (var r in logo.RowLoads)
                    if (r.FirstColour < 0 || r.FirstColour + r.Colours.Count > 256 || r.Colours.Any(c => c is < 0 or > 0x7FFF))
                        throw new InvalidDataException($"row load {r.Number}: colours outside the palette or not 15-bit");
            });

        if (pack.Manifest.Files.ContainsKey("screens/weapon/selection.json"))
            Check("screens/weapon/selection.json", () =>
            {
                var s = pack.WeaponSelection();
                if (s.Options.Count != 6 || s.Options.Any(stage => stage.Count != 3 || stage.Any(slot => slot.Count is < 1 or > 3)))
                    throw new InvalidDataException("options: 6 stages of 3 slots with 1-3 weapons each expected");
                int ids = s.Names.Count;
                if (s.Options.SelectMany(x => x).SelectMany(x => x).Any(id => id <= 0 || id >= ids)) throw new InvalidDataException("an option's id has no name");
                if (s.Places.Count != 12 || s.Highs.Count != 4 || s.Glow.Count != 3 || s.SlotColours.Count != 6 || s.Labels.Count != 2)
                    throw new InvalidDataException("places, highs, glow, slot colours or labels: wrong count");
                if (s.Previews.Any(p => p.Count != 56) || s.PreviewTypes.Any(t => t < 0 || t >= s.Previews.Count))
                    throw new InvalidDataException("previews: 8 x 7 entries each, every type present");
            });

        if (pack.Manifest.Files.ContainsKey("frames.json"))
            Check("frames.json", () =>
            {
                foreach (var d in pack.ReadJson<FramesFile>("frames.json").Definitions)
                    if (d.Frame != null)
                    {
                        var png = pack.ReadPng(d.Frame.File);
                        if (png.Width != d.Frame.Width || png.Height != d.Frame.Height) throw new InvalidDataException($"{d.Address}: image size differs");
                    }
            });
        return problems;
    }

    private static void Require(Pack pack, string relative)
    {
        if (!pack.Manifest.Files.ContainsKey(relative)) throw new InvalidDataException($"refers to {relative}, not in the pack");
    }
}
