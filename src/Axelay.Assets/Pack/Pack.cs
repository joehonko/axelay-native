using System.Security.Cryptography;
using System.Text.Json;
using Axelay.Assets.Png;

namespace Axelay.Assets.Pack;

/// <summary>A pack folder: its manifest and typed access to its files. Knows nothing about the ROM.</summary>
public sealed class Pack
{
    public static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
    };

    public string Root { get; }
    public Manifest Manifest { get; }

    private Pack(string root, Manifest manifest)
    {
        Root = root;
        Manifest = manifest;
    }

    public static Pack Load(string root)
    {
        var path = Path.Combine(root, "manifest.json");
        if (!File.Exists(path)) throw new FileNotFoundException($"No manifest.json in {root}; not a pack.", path);
        var manifest = JsonSerializer.Deserialize<Manifest>(File.ReadAllText(path), Json)
            ?? throw new InvalidDataException("manifest.json is empty.");
        if (manifest.Format != Manifest.FormatName) throw new InvalidDataException($"manifest.json format is '{manifest.Format}', expected '{Manifest.FormatName}'.");
        if (manifest.Version != Manifest.CurrentVersion) throw new InvalidDataException($"Pack version {manifest.Version} is not supported (this build reads {Manifest.CurrentVersion}).");
        return new Pack(root, manifest);
    }

    public string FullPath(string relative)
    {
        if (Path.IsPathRooted(relative) || relative.Split('/', '\\').Contains(".."))   // both separators (M14)
            throw new InvalidDataException($"Pack path '{relative}' must be relative and stay inside the pack.");
        return Path.Combine(Root, relative.Replace('/', Path.DirectorySeparatorChar));
    }

    public T ReadJson<T>(string relative) =>
        JsonSerializer.Deserialize<T>(File.ReadAllText(FullPath(relative)), Json)
        ?? throw new InvalidDataException($"{relative} is empty.");

    public PngImage ReadPng(string relative) => PngCodec.Load(FullPath(relative));

    public StageFile Stage(string name) => ReadJson<StageFile>($"stages/{name}/stage.json");

    /// <summary>Whether the pack has the stage (its stage.json).</summary>
    public bool StageExists(string name) => File.Exists(FullPath($"stages/{name}/stage.json"));

    /// <summary>The stage's scroll.json, or null for a stage without one.</summary>
    public ScrollFile? Scroll(string stage, StageFile file) =>
        file.Scroll == null || file.View == StageFile.Side ? null : ReadJson<ScrollFile>($"stages/{stage}/{file.Scroll}");

    /// <summary>A side-view stage's scroll.json (stage.json `view` "side"), or null.</summary>
    public SideScrollFile? SideScroll(string stage, StageFile file) =>
        file.Scroll == null || file.View != StageFile.Side ? null : ReadJson<SideScrollFile>($"stages/{stage}/{file.Scroll}");

    /// <summary>The stage's ground.json (M3), or null for a stage without one.</summary>
    public GroundFile? Ground(string stage, StageFile file) =>
        file.Ground == null ? null : ReadJson<GroundFile>($"stages/{stage}/{file.Ground}");

    /// <summary>The sprite page description of a stage: its own sprites file (M5) or the pack's sprites.json.</summary>
    public SpritesFile Sprites(string stage, StageFile file) =>
        ReadJson<SpritesFile>(file.Sprites == null ? "sprites.json" : $"stages/{stage}/{file.Sprites}");

    /// <summary>The stage's fixed BG3 picture (M5), or null.</summary>
    public Bg3File? Bg3(string stage, StageFile file) =>
        file.Bg3 == null ? null : ReadJson<Bg3File>($"stages/{stage}/{file.Bg3}");

    /// <summary>tables.json (M3), or null for a pack without it.</summary>
    public ObjectTablesFile? Tables() => File.Exists(FullPath("tables.json")) ? ReadJson<ObjectTablesFile>("tables.json") : null;

    /// <summary>enemies.json (M4), or null for a pack without it.</summary>
    public EnemiesFile? Enemies() => File.Exists(FullPath("enemies.json")) ? ReadJson<EnemiesFile>("enemies.json") : null;

    /// <summary>The HUD layout (hud.json), or null for a pack without one.</summary>
    public HudFile? Hud() => File.Exists(FullPath("hud.json")) ? ReadJson<HudFile>("hud.json") : null;

    /// <summary>A menu screen (M6): screens/&lt;name&gt;/screen.json.</summary>
    public ScreenFile Screen(string name) => ReadJson<ScreenFile>($"screens/{name}/screen.json");

    /// <summary>screens/weapon/selection.json: the weapon select's tables (M6 step 4).</summary>
    public WeaponSelectionFile WeaponSelection() => ReadJson<WeaponSelectionFile>("screens/weapon/selection.json");

    /// <summary>screens/continue/countdown.json: the continue screen's countdown data (M6 step 4).</summary>
    public ContinueCountdownFile ContinueCountdown() => ReadJson<ContinueCountdownFile>("screens/continue/countdown.json");

    /// <summary>screens/title/flyin.json: the title fly-in's data (M6 step 5), or null for a pack without it.</summary>
    /// <summary>screens/logo/logo.json: the Konami logo's frames and later colours (M6 step 5c), or null for a pack without them.</summary>
    public LogoFile? Logo() => File.Exists(FullPath("screens/logo/logo.json")) ? ReadJson<LogoFile>("screens/logo/logo.json") : null;

    public TitleFlyInFile? TitleFlyIn() => File.Exists(FullPath("screens/title/flyin.json")) ? ReadJson<TitleFlyInFile>("screens/title/flyin.json") : null;

    /// <summary>screens/demo/demos.json: the six demos (M6 step 5), or null for a pack without them.</summary>
    public DemosFile? Demos() => File.Exists(FullPath("screens/demo/demos.json")) ? ReadJson<DemosFile>("screens/demo/demos.json") : null;

    /// <summary>screens/intro/intro.json: the intro story's data (M6 step 7), or null for a pack without it.</summary>
    public IntroFile? Intro() => File.Exists(FullPath("screens/intro/intro.json")) ? ReadJson<IntroFile>("screens/intro/intro.json") : null;

    /// <summary>screens/ending/ending.json (M6 step 8), or null for a pack without it.</summary>
    public EndingFile? Ending() => File.Exists(FullPath("screens/ending/ending.json")) ? ReadJson<EndingFile>("screens/ending/ending.json") : null;

    /// <summary>texts.json (M6), or null for a pack without it.</summary>
    public TextsFile? Texts() => File.Exists(FullPath("texts.json")) ? ReadJson<TextsFile>("texts.json") : null;

    /// <summary>The sound sets (sound.json and sound/*.bin, M7), or null for a pack without them.</summary>
    public SoundBank? Sound() => File.Exists(FullPath("sound.json")) ? SoundBank.Load(this) : null;

    public StageGrid Layer(string stage, StageLayerInfo layer) =>
        StageGrid.From(ReadJson<TiledMap>($"stages/{stage}/{layer.Map}"), ReadJson<MetatileFile>($"stages/{stage}/{layer.Metatiles}"));

    public static string Sha256(string path) => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)));
}
