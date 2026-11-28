using System.Text;
using System.Text.Json;
using Axelay.Assets.Png;

namespace Axelay.Assets.Pack;

/// <summary>
/// Writes a pack folder: JSON (camelCase, indented, LF line ends), PNG files, then the manifest with the SHA-256 of every
/// file. Output is deterministic for the same input (and the same .NET compression code), so regenerating a pack from the
/// same ROM gives byte-identical files.
/// </summary>
public sealed class PackWriter
{
    private readonly string _root;
    private readonly List<string> _files = [];
    private readonly List<SkippedItem> _skipped = [];

    public PackWriter(string root)
    {
        _root = root;
        if (Directory.Exists(root))
        {
            // only a pack (or an empty folder) is replaced: a mistyped output folder is never wiped (M14)
            if (!File.Exists(Path.Combine(root, "manifest.json")) && Directory.EnumerateFileSystemEntries(root).Any())
                throw new IOException($"{root} exists and is not a pack (no manifest.json); refusing to replace it.");
            Directory.Delete(root, recursive: true);
        }
        Directory.CreateDirectory(root);
    }

    public void WriteJson<T>(string relative, T value) =>
        WriteBytes(relative, Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value, Pack.Json).ReplaceLineEndings("\n") + "\n"));

    public void WritePng(string relative, PngImage image) => WriteBytes(relative, PngCodec.Encode(image));

    public void Skip(string item, string reason) => _skipped.Add(new SkippedItem(item, reason));

    public void WriteBytes(string relative, byte[] bytes)
    {
        if (relative.Contains('\\') || relative.Split('/').Contains("..") || Path.IsPathRooted(relative))
            throw new ArgumentException($"Pack paths use '/' and stay inside the pack: {relative}");
        var path = Path.Combine(_root, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes);
        _files.Add(relative);
    }

    public Manifest Finish(string generator, string sourceRomSha1)
    {
        var files = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var f in _files) files[f] = Pack.Sha256(Path.Combine(_root, f.Replace('/', Path.DirectorySeparatorChar)));
        var manifest = new Manifest(Manifest.FormatName, Manifest.CurrentVersion, generator, sourceRomSha1, false, files,
            _skipped.OrderBy(s => s.Item, StringComparer.Ordinal).ToList());
        WriteManifest(manifest);
        return manifest;
    }

    private void WriteManifest(Manifest manifest) =>
        File.WriteAllBytes(Path.Combine(_root, "manifest.json"),
            Encoding.UTF8.GetBytes(JsonSerializer.Serialize(manifest, Pack.Json).ReplaceLineEndings("\n") + "\n"));
}
