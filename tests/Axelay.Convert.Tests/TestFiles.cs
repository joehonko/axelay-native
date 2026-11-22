using Axelay.RomTools;

namespace Axelay.Convert.Tests;

/// <summary>
/// Locates the research files the ROM tests need. None of them are in git: the ROM (Mesen/, or AXELAY_ROM), the stage 1
/// snapshot and the headless captures (captures/). Tests that need a missing file skip, never pass silently.
/// </summary>
public static class TestFiles
{
    public const string RomVariable = "AXELAY_ROM";

    public static string? RepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "Axelay.slnx"))) return dir.FullName;
        return null;
    }

    public static string? RomPath()
    {
        var path = Environment.GetEnvironmentVariable(RomVariable);
        if (!string.IsNullOrWhiteSpace(path)) return File.Exists(path) ? path : null;
        var root = RepoRoot();
        if (root == null) return null;
        path = Path.Combine(root, "Mesen", "Axelay (USA).sfc");
        return File.Exists(path) ? path : null;
    }

    public static SnesRom Rom()
    {
        var path = RomPath();
        Skip.If(path == null, $"ROM not found (Mesen/Axelay (USA).sfc or {RomVariable})");
        try { BootRomFile.Load(null, path); }
        catch (PackSetupException e) { Skip.If(true, e.Message); }
        return SnesRom.Load(path!);
    }

    /// <summary>A file under captures/ (git-ignored), e.g. "snapshot-stage1/snap-20261010-193248-1-vram.bin".</summary>
    public static string Capture(string relative)
    {
        var root = RepoRoot();
        var path = root == null ? null : Path.Combine(root, "captures", relative);
        Skip.If(path == null || !(File.Exists(path) || Directory.Exists(path)), $"capture not found: captures/{relative}");
        return path!;
    }

    /// <summary>The repository's assets/base, or a skip when the pack is not there.</summary>
    public static string BasePack()
    {
        var root = RepoRoot();
        var path = root == null ? null : Path.Combine(root, "assets", "base");
        Skip.IfNot(path != null && File.Exists(Path.Combine(path, "manifest.json")), "base pack not found: assets/base");
        return path!;
    }

    public const string SnapshotPrefix = "snapshot-stage1/snap-20261010-193248-1";
}
