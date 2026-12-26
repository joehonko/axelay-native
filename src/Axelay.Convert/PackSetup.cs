using System.Security.Cryptography;
using System.Text;
using Axelay.Assets.Pack;
using Axelay.RomTools;

namespace Axelay.Convert;

/// <summary>A pack could not be set up; the message is meant for the player.</summary>
public sealed class PackSetupException(string message) : Exception(message);

/// <summary>
/// First-run pack handling (M10 step 1): where the game looks for its pack, and building one from the player's own ROM.
/// Lookup order: the pack folder given on the command line, the player's pack (<c>%AppData%/Axelay/pack</c>), then the
/// repository's <c>assets/base</c> (development). A build goes into a temporary sibling folder and is renamed into place
/// only after it validates, so a failed build leaves nothing behind.
/// </summary>
public static class PackSetup
{
    public static string DefaultUserPackDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.DoNotVerify), "Axelay", "pack");

    public static bool IsPack(string? dir) => dir != null && File.Exists(Path.Combine(dir, "manifest.json"));

    /// <summary>The first existing pack in lookup order, or null.</summary>
    public static string? Resolve(string? cliPack, string userPackDir, string? repoPack)
    {
        foreach (var candidate in new[] { cliPack, userPackDir, repoPack })
            if (IsPack(candidate)) return candidate;
        return null;
    }

    /// <summary>Null when the pack is current; otherwise the "rebuild your pack" message (the pack was built by an older version,
    /// before the sound boot ROM was kept in it, or cannot be read).</summary>
    public static string? OutdatedMessage(string packDir)
    {
        try { Pack.Load(packDir).Sound(); return null; }
        catch (OutdatedPackException e) { return $"{e.Message} ({packDir})"; }
        catch (InvalidDataException) { return null; }   // other faults are reported by the code that uses the pack
        catch (IOException) { return null; }
    }

    /// <summary>Why the pack cannot be played (its manifest or a file is missing or broken, or its format is another version's), or null.
    /// Checked before the game starts, since a stage's files are otherwise only read when the stage begins. Reading them all takes
    /// seconds after the PC was switched on, so with a <paramref name="stampFile"/> a good check is remembered there and made again
    /// only when a file's size or time has changed; <paramref name="onCheck"/> is called before the files are read.</summary>
    public static string? Damage(string packDir, string? stampFile = null, Action? onCheck = null)
    {
        try
        {
            var pack = Pack.Load(packDir);   // the manifest alone; refuses another version's format
            if (stampFile != null && File.Exists(stampFile) && File.ReadAllText(stampFile) == Stamp(packDir)) return null;
            onCheck?.Invoke();
            var damage = PackValidator.FirstUnreadable(pack);
            if (damage == null && stampFile != null) RememberGood(packDir, stampFile);
            return damage;
        }
        catch (Exception e) { return e.Message; }
    }

    /// <summary>The file that remembers the last good check of the player's own pack; beside the pack, since a pack holds only listed files.</summary>
    public static string DefaultStampFile => Path.Combine(Path.GetDirectoryName(DefaultUserPackDir)!, "pack-check.txt");

    /// <summary>Notes the pack as checked (after a good check or a build); when that cannot be written the next start checks again.</summary>
    public static void RememberGood(string packDir, string stampFile)
    {
        try { File.WriteAllText(stampFile, Stamp(packDir)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>The names, sizes and times of the pack's files as one hash, read from the folder without opening the files. The number is
    /// raised when the check itself finds more than before.</summary>
    private static string Stamp(string packDir)
    {
        var files = new DirectoryInfo(packDir).EnumerateFiles("*", SearchOption.AllDirectories)
            .Select(f => $"{Path.GetRelativePath(packDir, f.FullName)}|{f.Length}|{f.LastWriteTimeUtc.Ticks}").Order(StringComparer.Ordinal);
        return "check 1 " + System.Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', files))));
    }

    /// <summary>True when loading the pack in <paramref name="packDir"/> failed because the pack is damaged or incomplete: files missing or
    /// unreadable, broken JSON, wrong contents. Any other exception counts only when the validator finds fault with the pack, so a
    /// mistake in the program is not blamed on it.</summary>
    public static bool IsPackFault(Exception e, string packDir)
    {
        if (e is OutdatedPackException or InvalidDataException or IOException or UnauthorizedAccessException or System.Text.Json.JsonException) return true;
        try { return PackValidator.Validate(packDir).Count > 0; }
        catch (Exception) { return true; }   // not even the validator can read it
    }

    /// <summary>Loads the ROM and refuses anything but the reference version (USA, no copier header).</summary>
    public static SnesRom LoadReferenceRom(string romPath)
    {
        if (!File.Exists(romPath)) throw new PackSetupException($"ROM file not found: {romPath}");
        SnesRom rom;
        try { rom = SnesRom.Load(romPath); }
        catch (InvalidDataException e) { throw new PackSetupException($"{romPath}: {e.Message}"); }
        return CheckReference(rom, romPath);
    }

    public static SnesRom CheckReference(SnesRom rom, string name = "the ROM")
    {
        if (!rom.IsReference)
            throw new PackSetupException(
                $"{name} is not the supported version of Axelay (SNES, USA). Its SHA-1 is {rom.Sha1}; the game needs {SnesRom.ReferenceSha1}. " +
                "Other regions and patched or hacked ROMs are not supported.");
        return rom;
    }

    /// <summary>
    /// Builds the pack from the ROM into <paramref name="packDir"/>: converts and validates in a temporary sibling folder,
    /// then renames it into place (an existing pack there is replaced only after the new one is valid). Folders left by a build that
    /// was cut off (the window closed meanwhile) are removed first.
    /// </summary>
    public static void Build(SnesRom rom, string packDir, Action<string>? log = null, byte[]? bootRom = null)
    {
        CheckReference(rom);
        var parent = Path.GetDirectoryName(Path.GetFullPath(packDir))!;
        Directory.CreateDirectory(parent);
        RemoveLeftovers(packDir, DateTime.UtcNow);
        var temp = Path.Combine(parent, BuildPrefix + Guid.NewGuid().ToString("N"));
        try
        {
            log?.Invoke("Building the asset pack from your ROM (once)...");
            BasePackConverter.Convert(rom, temp, bootRom);
            log?.Invoke("Checking the new pack...");
            var problems = PackValidator.Validate(temp);
            if (problems.Count > 0)
                throw new PackSetupException("The built pack failed validation: " + string.Join("; ", problems.Take(3)));
            PutInPlace(temp, packDir);
            log?.Invoke($"Pack ready: {packDir}");
        }
        finally
        {
            TryDelete(temp);
        }
    }

    private const string BuildPrefix = ".pack-build-", OldPrefix = ".pack-old-";

    /// <summary>Moves the finished build to <paramref name="packDir"/>. The old pack is set aside, not deleted, until the new one is in
    /// place (M14: a failed move keeps it). Once it is, an old pack that cannot be deleted (a file open in another program) is no
    /// failure: the next build tries again.</summary>
    public static void PutInPlace(string built, string packDir)
    {
        var parent = Path.GetDirectoryName(Path.GetFullPath(packDir))!;
        string? old = Directory.Exists(packDir) ? Path.Combine(parent, OldPrefix + Guid.NewGuid().ToString("N")) : null;
        if (old != null) Directory.Move(packDir, old);
        try { Directory.Move(built, packDir); }
        catch
        {
            if (old != null) Directory.Move(old, packDir);
            throw;
        }
        if (old != null) TryDelete(old);
    }

    /// <summary>Deletes what earlier builds left beside the pack: unfinished builds more than an hour old (a newer one may be another
    /// window's, still running), and old packs once there is a pack in place (until then the old one may be the player's only one).</summary>
    public static void RemoveLeftovers(string packDir, DateTime utcNow)
    {
        var parent = Path.GetDirectoryName(Path.GetFullPath(packDir))!;
        if (!Directory.Exists(parent)) return;
        foreach (var dir in Directory.EnumerateDirectories(parent, ".pack-*").ToList())
        {
            var name = Path.GetFileName(dir);
            bool Made(string prefix) => name.StartsWith(prefix, StringComparison.Ordinal) && Guid.TryParseExact(name[prefix.Length..], "N", out _);
            if (Made(BuildPrefix) && utcNow - Directory.GetLastWriteTimeUtc(dir) > TimeSpan.FromHours(1) || Made(OldPrefix) && IsPack(packDir)) TryDelete(dir);
        }
    }

    private static void TryDelete(string dir)
    {
        try { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
