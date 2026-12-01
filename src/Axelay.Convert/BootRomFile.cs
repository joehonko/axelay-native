using System.Security.Cryptography;

namespace Axelay.Convert;

/// <summary>
/// The sound chip's 64-byte boot ROM (M10 step 3b). It is part of the console's sound chip, not of the game ROM, so the converter
/// takes it from a small dump file (<c>spc-boot.bin</c>, made with <c>tools/mesen/dump-spc-boot.lua</c> from Mesen2's SPC ROM
/// memory) and stores it in the pack as <c>sound/boot.bin</c>. The game reads it from the pack; there is no copy in the code.
/// </summary>
public static class BootRomFile
{
    public const string FileName = "spc-boot.bin";
    public const string EnvironmentVariable = "AXELAY_SPC_BOOT";
    public const int Length = 64;

    /// <summary>SHA-256 of the real boot ROM (checked when a file is loaded, so a wrong or damaged file is refused).</summary>
    public const string Sha256 = "c95f88b299030d5afa55b1031e2b5ef2dff650c4b4e6bb6f8b1359436521278f";

    /// <summary>Where a dump is looked for, in order: the given path, <c>AXELAY_SPC_BOOT</c>, next to the ROM, the repository's
    /// <c>tools/boot-rom/</c> (the copy the repository ships) or <c>Mesen/</c> folder (found upward from the program and the current folder), <c>%AppData%/Axelay/</c>. The first that exists.</summary>
    public static IEnumerable<string> Candidates(string? explicitPath, string? romPath)
    {
        if (!string.IsNullOrWhiteSpace(explicitPath)) yield return explicitPath;
        var env = Environment.GetEnvironmentVariable(EnvironmentVariable);
        if (!string.IsNullOrWhiteSpace(env)) yield return env;
        if (!string.IsNullOrWhiteSpace(romPath))
            yield return Path.Combine(Path.GetDirectoryName(Path.GetFullPath(romPath)) ?? ".", FileName);
        foreach (var start in new[] { AppContext.BaseDirectory, Directory.GetCurrentDirectory() })
            for (var dir = new DirectoryInfo(start); dir != null; dir = dir.Parent)
            {
                yield return Path.Combine(dir.FullName, "tools", "boot-rom", FileName);
                yield return Path.Combine(dir.FullName, "Mesen", FileName);
            }
        yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.DoNotVerify), "Axelay", FileName);
    }

    /// <summary>Reads and checks the boot ROM dump; throws <see cref="PackSetupException"/> with what to do when there is none.</summary>
    public static byte[] Load(string? explicitPath = null, string? romPath = null)
    {
        string? path = null;
        foreach (var candidate in Candidates(explicitPath, romPath))
            if (File.Exists(candidate)) { path = candidate; break; }
        if (path == null)
            throw new PackSetupException(
                $"The sound chip's boot ROM dump ({FileName}, 64 bytes) was not found (the repository ships it in tools/boot-rom/). If your copy lacks it, make it once with " +
                $"tools/mesen/dump-spc-boot.lua in Mesen2, then put it next to your ROM, or give its path with --spc-boot or {EnvironmentVariable}.");
        return Check(File.ReadAllBytes(path), path);
    }

    public static byte[] Check(byte[] bytes, string name = "the boot ROM")
    {
        if (bytes.Length != Length)
            throw new PackSetupException($"{name}: {bytes.Length} bytes; the boot ROM dump has {Length}.");
        if (System.Convert.ToHexStringLower(SHA256.HashData(bytes)) != Sha256)
            throw new PackSetupException($"{name} is not the SNES sound chip's boot ROM (checksum differs); dump it again with tools/mesen/dump-spc-boot.lua.");
        return bytes;
    }
}
