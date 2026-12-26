using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Axelay.Game;

/// <summary>
/// The player's options, kept as JSON in <c>%AppData%/Axelay/settings.json</c> (M8 step 1). A missing file gives the defaults, and so
/// does a broken one, which is kept as <c>settings.json.bad</c>; a single value that cannot be read (from another version, or a slip
/// of a hand edit) gives its own default and leaves the others. Loading and saving never throw. Values out of range are put back to a
/// sane one.
/// <see cref="KeyMap"/> and <see cref="PadMap"/> are placeholders for the control rebinding (step 2): button name to key or
/// pad button name, empty = the defaults.
/// </summary>
public sealed record Settings
{
    public const int MinScale = 1, MaxScale = 8;

    public bool Fullscreen { get; init; }
    /// <summary>The window's size as a multiple of 256x224 (1-8).</summary>
    public int WindowScale { get; init; } = 3;
    /// <summary>The picture only at whole multiples of 256x224 (black borders around), as against any size that fits.</summary>
    public bool IntegerScale { get; init; }
    public bool Vsync { get; init; } = true;
    /// <summary>Top-view stages: the bend smooth at the window's size (true) or one table entry per original line (false).</summary>
    public bool SmoothBend { get; init; } = true;
    /// <summary>M16 (decision 0008): on screens faster than 60 Hz (or vsync off) the picture blends between the last two logic steps, up
    /// to one step later; off (the default, chosen by the user 2026-11-29) draws each step exactly as before.</summary>
    public bool SmoothMotion { get; init; }
    public bool Mute { get; init; }
    /// <summary>Classic (the original, exact) or New (remixed content; decision 0006). Applies at the next new game.</summary>
    public Axelay.Core.Flow.GameMode GameMode { get; init; }
    /// <summary>The display filter pass (M9 step 3; F7 cycles). Off draws the plain picture.</summary>
    public DisplayFilter Filter { get; init; }
    /// <summary>The audio output stage (M9 step 4). Off hands the chip's samples on untouched.</summary>
    public AudioFilter AudioFilter { get; init; }
    /// <summary>0 to 1.</summary>
    public float Volume { get; init; } = 1f;
    public Dictionary<string, string> KeyMap { get; init; } = [];
    public Dictionary<string, string> PadMap { get; init; } = [];

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };

    /// <summary>The standard place of the file.</summary>
    public static string DefaultPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.DoNotVerify), "Axelay", "settings.json");

    /// <summary>Reads the file; the defaults when it is missing or broken (never throws).</summary>
    public static Settings Load(string? path = null)
    {
        try
        {
            path ??= DefaultPath;
            if (!File.Exists(path)) return new Settings();
            var text = File.ReadAllText(path);
            Settings? read;
            try { read = JsonSerializer.Deserialize<Settings>(text, Json); }
            catch (JsonException) { read = ReadableValues(text); }
            return read?.Sanitised() ?? new Settings();
        }
        catch (Exception)
        {
            // the next change saves over the file: keep what the player had
            try { File.Copy(path!, path + ".bad", overwrite: true); } catch (Exception) { }
            return new Settings();
        }
    }

    /// <summary>The settings from the values that can be read, each tried alone; throws when the text is not a JSON object at all.</summary>
    private static Settings? ReadableValues(string text)
    {
        var good = new JsonObject();
        foreach (var (name, value) in JsonNode.Parse(text)!.AsObject())
        {
            var one = new JsonObject { [name] = value?.DeepClone() };
            try { one.Deserialize<Settings>(Json); }
            catch (JsonException) { continue; }
            good[name] = value?.DeepClone();
        }
        return good.Deserialize<Settings>(Json);
    }

    /// <summary>Writes the file (through a temporary one, so a crash leaves the old file); false when it could not (never throws).</summary>
    public bool Save(string? path = null)
    {
        try
        {
            path ??= DefaultPath;
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            var temp = path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(this, Json));
            File.Move(temp, path, overwrite: true);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>The same with every value in range (null maps from a hand-edited file become empty).</summary>
    public Settings Sanitised() => this with
    {
        WindowScale = Math.Clamp(WindowScale, MinScale, MaxScale),
        Volume = float.IsNaN(Volume) ? 1f : Math.Clamp(Volume, 0f, 1f),
        GameMode = Enum.IsDefined(GameMode) ? GameMode : Axelay.Core.Flow.GameMode.Classic,
        Filter = Enum.IsDefined(Filter) ? Filter : DisplayFilter.Off,
        AudioFilter = Enum.IsDefined(AudioFilter) ? AudioFilter : AudioFilter.Off,
        KeyMap = KeyMap ?? [],
        PadMap = PadMap ?? [],
    };
}
