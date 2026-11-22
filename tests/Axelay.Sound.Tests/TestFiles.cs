namespace Axelay.Sound.Tests;

/// <summary>Locates the repository and the research captures (git-ignored); a test that needs a missing capture skips.</summary>
public static class TestFiles
{
    public static string? RepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "Axelay.slnx"))) return dir.FullName;
        return null;
    }

    /// <summary>A file under captures/, e.g. "sound-20261011/sound-20261011-015431.csv".</summary>
    public static string Capture(string relative)
    {
        var root = RepoRoot();
        var path = root == null ? null : Path.Combine(root, "captures", relative);
        Skip.If(path == null || !(File.Exists(path) || Directory.Exists(path)), $"capture not found: captures/{relative}");
        return path!;
    }

    /// <summary>The repository's assets/base, or a skip when the pack is not there (it is not in the public tree: it is built from the ROM).</summary>
    public static string BasePack()
    {
        var root = RepoRoot();
        var path = root == null ? null : Path.Combine(root, "assets", "base");
        Skip.IfNot(path != null && File.Exists(Path.Combine(path, "manifest.json")), "base pack not found: assets/base");
        return path!;
    }

    /// <summary>The boot ROM from the repository pack (skips without the pack).</summary>
    public static byte[] BootRom() => Axelay.Assets.Pack.Pack.Load(BasePack()).Sound()!.BootRom;

    /// <summary>captures/sound-20261011 (log-sound.lua, 2026-10-11): rows upload/load/reset/cmd and, per upload n, the sound-chip
    /// RAM, DSP registers and processor state at the final kick.</summary>
    public const string SoundStamp = "sound-20261011/sound-20261011-015431";
}
