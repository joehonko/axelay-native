namespace Axelay.Assets.Pack;

/// <summary>The pack is older than this build (it lacks something the build needs); the message tells the player to rebuild it.</summary>
public sealed class OutdatedPackException(string message) : Exception(message);

/// <summary>
/// The pack's sound sets ready to upload (M7): sound.json with its pieces read. A set is a list of (sound-chip address, bytes); writing
/// it over a 64 KB image gives the sound chip's memory after the original's load. Knows nothing about the ROM.
/// </summary>
public sealed class SoundBank
{
    public sealed record Block(int Destination, byte[] Data);

    public const int BootRomLength = 64;

    public SoundFile File { get; }
    /// <summary>The sound chip's 64-byte boot ROM, read from the pack (M10 step 3b).</summary>
    public byte[] BootRom { get; }
    private readonly Dictionary<string, byte[]> _pieces;

    private SoundBank(SoundFile file, Dictionary<string, byte[]> pieces, byte[] bootRom)
    {
        File = file;
        _pieces = pieces;
        BootRom = bootRom;
    }

    public static SoundBank Load(Pack pack)
    {
        var file = pack.ReadJson<SoundFile>("sound.json");
        if (file.BootRom == null || !pack.Manifest.Files.ContainsKey(file.BootRom))
            throw new OutdatedPackException("This asset pack has no sound boot ROM: it was built by an older version. Rebuild your pack (delete it and let the game build it again from your ROM, or run Axelay.Convert).");
        var bootRom = System.IO.File.ReadAllBytes(pack.FullPath(file.BootRom));
        if (bootRom.Length != BootRomLength) throw new InvalidDataException($"{file.BootRom}: {bootRom.Length} bytes, the boot ROM has {BootRomLength}.");
        var pieces = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var piece in file.Pieces)
        {
            var bytes = System.IO.File.ReadAllBytes(pack.FullPath(piece.File));
            if (bytes.Length != piece.Length) throw new InvalidDataException($"{piece.File}: {bytes.Length} bytes, sound.json says {piece.Length}.");
            pieces.Add(piece.Name, bytes);
        }
        foreach (var (set, entries) in file.Sets)
            foreach (var entry in entries)
            {
                if (!pieces.TryGetValue(entry.Piece, out var data)) throw new InvalidDataException($"sound set {set}: no piece {entry.Piece}.");
                if (entry.Destination < 0 || entry.Destination + data.Length > 0x10000)
                    throw new InvalidDataException($"sound set {set}: piece {entry.Piece} at ${entry.Destination:X4} runs past the 64 KB memory.");
            }
        if (!file.Sets.ContainsKey(file.BootSet)) throw new InvalidDataException($"sound.json: boot set {file.BootSet} is not a set.");
        foreach (var name in file.Stages.Select(s => s.Set).Concat(file.Script.Select(s => s.Set)).Concat(file.Songs.Select(s => s.Set)))
            if (!file.Sets.ContainsKey(name)) throw new InvalidDataException($"sound.json: a table names {name}, which is not a set.");
        return new SoundBank(file, pieces, bootRom);
    }

    public IEnumerable<string> SetNames => File.Sets.Keys;

    public bool HasSet(string name) => File.Sets.ContainsKey(name);

    /// <summary>The blocks of a set (by list address, e.g. "$01:801B") in the order the original writes them.</summary>
    public List<Block> Set(string name) => [.. File.Sets[name].Select(e => new Block(e.Destination, _pieces[e.Piece]))];

    /// <summary>Writes a set over a 64 KB sound-chip image; <paramref name="written"/> (optional) marks the bytes it wrote.</summary>
    public void WriteSet(string name, byte[] memory, bool[]? written = null)
    {
        foreach (var block in Set(name))
        {
            block.Data.CopyTo(memory, block.Destination);
            if (written != null) Array.Fill(written, true, block.Destination, block.Data.Length);
        }
    }
}
