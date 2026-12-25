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
    /// Checked before the game starts, since a stage's files are otherwise only read when the stage begins.</summary>
    public static string? Damage(string packDir)
    {
        try { return PackValidator.FirstUnreadable(Pack.Load(packDir)); }
        catch (Exception e) { return e.Message; }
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
    /// then renames it into place (an existing pack there is replaced only after the new one is valid).
    /// </summary>
    public static void Build(SnesRom rom, string packDir, Action<string>? log = null, byte[]? bootRom = null)
    {
        CheckReference(rom);
        var parent = Path.GetDirectoryName(Path.GetFullPath(packDir))!;
        Directory.CreateDirectory(parent);
        var temp = Path.Combine(parent, ".pack-build-" + Guid.NewGuid().ToString("N"));
        try
        {
            log?.Invoke("Building the asset pack from your ROM (once)...");
            BasePackConverter.Convert(rom, temp, bootRom);
            log?.Invoke("Checking the new pack...");
            var problems = PackValidator.Validate(temp);
            if (problems.Count > 0)
                throw new PackSetupException("The built pack failed validation: " + string.Join("; ", problems.Take(3)));
            // the old pack is set aside, not deleted, until the new one is in place (M14: a failed move keeps it)
            string? old = Directory.Exists(packDir) ? Path.Combine(parent, ".pack-old-" + Guid.NewGuid().ToString("N")) : null;
            if (old != null) Directory.Move(packDir, old);
            try { Directory.Move(temp, packDir); }
            catch
            {
                if (old != null) Directory.Move(old, packDir);
                throw;
            }
            if (old != null) Directory.Delete(old, recursive: true);
            log?.Invoke($"Pack ready: {packDir}");
        }
        finally
        {
            if (Directory.Exists(temp)) Directory.Delete(temp, recursive: true);
        }
    }
}
