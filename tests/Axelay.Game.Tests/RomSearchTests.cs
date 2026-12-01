using Axelay.Game;

namespace Axelay.Game.Tests;

/// <summary>M17 step 2: the first run finds the player's ROM by itself (<see cref="RomSearch"/>).</summary>
public class RomSearchTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "axelay-romsearch-" + Guid.NewGuid().ToString("N"));

    public RomSearchTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    private string Folder(string name) => Directory.CreateDirectory(Path.Combine(_root, name)).FullName;

    // the reference ROM (not in git): Mesen/ found upward from the test program, or AXELAY_ROM
    private static string? ReferenceRom()
    {
        var env = Environment.GetEnvironmentVariable("AXELAY_ROM");
        if (!string.IsNullOrWhiteSpace(env) && File.Exists(env)) return env;
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            var path = Path.Combine(dir.FullName, "Mesen", "Axelay (USA).sfc");
            if (File.Exists(path)) return path;
        }
        return null;
    }

    [Fact]
    public void LinuxFoldersAreProgramHomeAndUserData()
    {
        var f = RomSearch.Folders("/opt/axelay/", null, "/home/p", "/home/p/Documents", "/home/p/.config/Axelay", windows: false);
        Assert.Equal([Path.GetFullPath("/opt/axelay"), Path.GetFullPath("/home/p/Axelay"), Path.GetFullPath("/home/p/.config/Axelay")], f);
    }

    [Fact]
    public void AnAppImageIsLookedForBesideTheImageNotInsideIt()
    {
        var f = RomSearch.Folders("/tmp/.mount_AxelayX/usr/bin", "/home/p/Games/Axelay-Native-x86_64.AppImage", "/home/p", "", "/home/p/.config/Axelay", windows: false);
        Assert.Equal(Path.GetFullPath("/home/p/Games"), f[0]);
        Assert.DoesNotContain(f, d => d.Contains(".mount_"));
    }

    [Fact]
    public void WindowsUsesDocumentsAndLeavesOutDuplicates()
    {
        var program = Folder("Program");
        var docs = Folder("Docs");
        var f = RomSearch.Folders(program, null, Folder("Home"), docs, Path.Combine(program.ToUpperInvariant()), windows: true);
        Assert.Equal([program, Path.Combine(docs, "Axelay")], f);
    }

    [Theory]
    [InlineData("game.sfc", true)]
    [InlineData("GAME.SFC", true)]
    [InlineData("game.Smc", true)]
    [InlineData("game.zip", false)]
    [InlineData("game.sfc.txt", false)]
    public void RomFilesByExtensionInAnyCase(string name, bool rom) => Assert.Equal(rom, RomSearch.LooksLikeRom(name));

    [Fact]
    public void NothingFoundInMissingOrEmptyFolders()
    {
        var result = RomSearch.Find([Path.Combine(_root, "missing"), Folder("empty")]);
        Assert.Null(result.Found);
        Assert.Empty(result.Rejected);
    }

    [Fact]
    public void OtherFilesAreRejectedAndNotTaken()
    {
        var dir = Folder("other");
        File.WriteAllBytes(Path.Combine(dir, "hack.sfc"), new byte[0x100000]);           // the right size, the wrong SHA-1
        File.WriteAllBytes(Path.Combine(dir, "headered.smc"), new byte[0x100000 + 512]);  // a copier header
        File.WriteAllBytes(Path.Combine(dir, "tiny.sfc"), [1, 2, 3]);
        File.WriteAllText(Path.Combine(dir, "readme.txt"), "not a rom");
        var result = RomSearch.Find([dir]);
        Assert.Null(result.Found);
        Assert.Equal(["hack.sfc", "headered.smc", "tiny.sfc"], result.Rejected.Select(Path.GetFileName));   // in name order
    }

    [SkippableFact]
    public void TheReferenceRomIsFoundUnderAnyNameAfterTheFoldersBeforeIt()
    {
        var rom = ReferenceRom();
        Skip.If(rom == null, "ROM not found (Mesen/Axelay (USA).sfc or AXELAY_ROM)");
        var first = Folder("first");
        File.WriteAllBytes(Path.Combine(first, "wrong.sfc"), new byte[0x100000]);
        var second = Folder("second");
        File.Copy(rom!, Path.Combine(second, "MY COPY.SFC"));
        var result = RomSearch.Find([Path.Combine(_root, "missing"), first, second]);
        Assert.Equal(Path.Combine(second, "MY COPY.SFC"), result.Found);
        Assert.Equal([Path.Combine(first, "wrong.sfc")], result.Rejected);
    }
}
