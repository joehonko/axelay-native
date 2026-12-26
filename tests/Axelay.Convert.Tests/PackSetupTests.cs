using Axelay.RomTools;

namespace Axelay.Convert.Tests;

/// <summary>First-run pack handling (M10 step 1): lookup order, version check, atomic build.</summary>
public sealed class PackSetupTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "axelay-setup-" + Guid.NewGuid().ToString("N"));

    public void Dispose() { if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true); }

    private string FakePack(string name)
    {
        var dir = Path.Combine(_root, name);
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "manifest.json"), "{}");
        return dir;
    }

    [Fact]
    public void LookupOrderIsCliThenUserThenRepo()
    {
        var cli = FakePack("cli"); var user = FakePack("user"); var repo = FakePack("repo");
        Assert.Equal(cli, PackSetup.Resolve(cli, user, repo));
        Assert.Equal(user, PackSetup.Resolve(null, user, repo));
        Assert.Equal(user, PackSetup.Resolve(Path.Combine(_root, "missing"), user, repo));
        Assert.Equal(repo, PackSetup.Resolve(null, Path.Combine(_root, "none"), repo));
        Assert.Null(PackSetup.Resolve(null, Path.Combine(_root, "none"), null));
    }

    [Fact]
    public void FolderWithoutManifestIsNotAPack()
    {
        var empty = Path.Combine(_root, "empty"); Directory.CreateDirectory(empty);
        Assert.Null(PackSetup.Resolve(empty, empty, null));
    }

    [Fact]
    public void OtherRomIsRefusedWithItsHash()
    {
        var other = new SnesRom(new byte[0x100000]);
        var e = Assert.Throws<PackSetupException>(() => PackSetup.CheckReference(other));
        Assert.Contains(SnesRom.ReferenceSha1, e.Message);
        Assert.Contains(other.Sha1, e.Message);
    }

    [Fact]
    public void RefusedRomLeavesNothingBehind()
    {
        var target = Path.Combine(_root, "out", "pack");
        Assert.Throws<PackSetupException>(() => PackSetup.Build(new SnesRom(new byte[0x100000]), target));
        Assert.False(Directory.Exists(target));
        Assert.False(Directory.Exists(Path.Combine(_root, "out")) && Directory.GetFileSystemEntries(Path.Combine(_root, "out")).Length > 0);
    }

    [Fact]
    public void MissingRomFileGivesAClearMessage()
    {
        var e = Assert.Throws<PackSetupException>(() => PackSetup.LoadReferenceRom(Path.Combine(_root, "nope.sfc")));
        Assert.Contains("not found", e.Message);
    }

    [SkippableFact]
    public void BuildCreatesValidPackAndNoTempFolder()
    {
        var rom = TestFiles.Rom();
        var target = Path.Combine(_root, "out", "pack");
        PackSetup.Build(rom, target);
        Assert.True(PackSetup.IsPack(target));
        Assert.Empty(Axelay.Assets.Pack.PackValidator.Validate(target));
        Assert.Equal(new[] { target }, Directory.GetDirectories(Path.Combine(_root, "out")));
        Assert.Equal(target, PackSetup.Resolve(null, target, null));
    }

    [SkippableFact]
    public void ReferenceRomLoadsFromFile()
    {
        var path = TestFiles.RomPath();
        Skip.If(path == null, "ROM not found");
        Assert.True(PackSetup.LoadReferenceRom(path!).IsReference);
    }

    [Fact]
    public void PackWithoutTheBootRomIsReportedAsOutdated()
    {
        var dir = Path.Combine(_root, "old");
        var w = new Axelay.Assets.Pack.PackWriter(dir);
        w.WriteJson("sound.json", new Axelay.Assets.Pack.SoundFile("old", "$01:8000", [], [], [], [], []));
        w.Finish("test", "0000");
        var message = PackSetup.OutdatedMessage(dir);
        Assert.NotNull(message);
        Assert.Contains("Rebuild your pack", message);
        Assert.Null(PackSetup.OutdatedMessage(Path.Combine(_root, "none")));   // not a pack: nothing to say here
    }

    [Fact]
    public void PackWithoutSoundIsNotOutdated()
    {
        var dir = Path.Combine(_root, "nosound");
        var w = new Axelay.Assets.Pack.PackWriter(dir);
        w.WriteJson("other.json", new { });
        w.Finish("test", "0000");
        Assert.Null(PackSetup.OutdatedMessage(dir));
    }

    [Fact]
    public void BootRomDumpIsCheckedByLengthAndChecksum()
    {
        Assert.Contains("bytes", Assert.Throws<PackSetupException>(() => BootRomFile.Check(new byte[10])).Message);
        Assert.Contains("checksum", Assert.Throws<PackSetupException>(() => BootRomFile.Check(new byte[64])).Message);
    }

    [Fact]
    public void ShippedBootRomCopyLoadsWithoutMesenOrAppData()
    {
        var shipped = BootRomFile.Candidates(null, null).FirstOrDefault(c => c.Replace('\\', '/').EndsWith("tools/boot-rom/spc-boot.bin") && File.Exists(c));
        Assert.NotNull(shipped);
        Assert.Equal(BootRomFile.Length, BootRomFile.Check(File.ReadAllBytes(shipped!)).Length);
    }

    [Fact]
    public void DamageNamesMissingAndBrokenFilesButAllowsEditedOnes()
    {
        var dir = Path.Combine(_root, "damage");
        var w = new Axelay.Assets.Pack.PackWriter(dir);
        w.WriteJson("later.json", new { a = 1 });
        w.WriteBytes("art.png", Axelay.Assets.Png.PngCodec.Encode(Axelay.Assets.Png.PngImage.CreateIndexed(1, 1, [0], [0])));
        w.Finish("test", "0000");
        string json = Path.Combine(dir, "later.json"), png = Path.Combine(dir, "art.png");
        Assert.Null(PackSetup.Damage(dir));
        File.WriteAllText(json, "{ \"a\": 2 }");   // edited by the player: still reads
        Assert.Null(PackSetup.Damage(dir));
        File.WriteAllText(json, "{ \"a\": ");
        Assert.StartsWith("later.json", PackSetup.Damage(dir));
        File.WriteAllText(json, "");
        Assert.Equal("later.json cannot be read.", PackSetup.Damage(dir));
        File.Delete(json);
        Assert.Equal("later.json is missing.", PackSetup.Damage(dir));
        File.WriteAllText(json, "{}");
        File.WriteAllBytes(png, File.ReadAllBytes(png)[..20]);
        Assert.StartsWith("art.png", PackSetup.Damage(dir));
        File.WriteAllText(Path.Combine(dir, "manifest.json"), "{");
        Assert.NotNull(PackSetup.Damage(dir));
    }

    [Fact]
    public void DamageFindsACutStageMapAndJsonWithTheWrongContents()
    {
        var dir = Path.Combine(_root, "maps");
        var w = new Axelay.Assets.Pack.PackWriter(dir);
        w.WriteBytes("stages/stage3/bg1.tmj", "{ \"layers\": [1, 2, 3] }"u8.ToArray());
        w.WriteJson("palettes/one.json", new { Colours = Enumerable.Repeat("#000000", 256), Raw = Enumerable.Repeat(0, 256) });
        w.Finish("test", "0000");
        string map = Path.Combine(dir, "stages", "stage3", "bg1.tmj"), palette = Path.Combine(dir, "palettes", "one.json"), good = File.ReadAllText(palette);
        Assert.Null(PackSetup.Damage(dir));
        File.WriteAllText(map, "{ \"layers\": [1, ");
        Assert.Equal("stages/stage3/bg1.tmj cannot be read.", PackSetup.Damage(dir));
        File.WriteAllText(map, "{ \"layers\": [3, 2, 1] }");
        Assert.Null(PackSetup.Damage(dir));
        File.WriteAllText(palette, "{}");   // reads as JSON, but holds no palette
        Assert.StartsWith("palettes/one.json", PackSetup.Damage(dir));
        File.WriteAllText(palette, good.Replace("#000000", "#0000FF"));   // edited by the player
        Assert.Null(PackSetup.Damage(dir));
    }

    [Fact]
    public void AGoodCheckIsRememberedUntilAFileChanges()
    {
        var dir = Path.Combine(_root, "stamped");
        var w = new Axelay.Assets.Pack.PackWriter(dir);
        w.WriteJson("later.json", new { a = 1 });
        w.Finish("test", "0000");
        string json = Path.Combine(dir, "later.json"), stamp = Path.Combine(_root, "pack-check.txt");
        int checks = 0;
        string? Damage() => PackSetup.Damage(dir, stamp, () => checks++);
        Assert.Null(Damage());
        Assert.Equal(1, checks);
        using (new FileStream(json, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) Assert.Null(Damage());   // not opened again
        Assert.Equal(1, checks);

        File.WriteAllText(json, "{ \"a\": 1234 }");   // edited: checked again, once
        Assert.Null(Damage());
        Assert.Null(Damage());
        Assert.Equal(2, checks);
        File.WriteAllText(json, "{ \"a\": ");
        Assert.Equal("later.json cannot be read.", Damage());
        Assert.Equal("later.json cannot be read.", Damage());   // a bad check is not remembered
        File.Delete(json);
        Assert.Equal("later.json is missing.", Damage());

        File.WriteAllText(stamp, "something else");
        File.WriteAllText(json, "{}");
        checks = 0;
        Assert.Null(Damage());
        Assert.Equal(1, checks);
        File.WriteAllText(Path.Combine(dir, "manifest.json"), "{");
        Assert.NotNull(Damage());
    }

    [Fact]
    public void ANewPackIsNoFailureWhenTheOldOneCannotBeDeleted()
    {
        string pack = FakePack("pack"), built = FakePack(".pack-build-" + Guid.NewGuid().ToString("N"));
        File.WriteAllText(Path.Combine(pack, "old.txt"), "");
        File.WriteAllText(Path.Combine(built, "new.txt"), "");
        File.SetAttributes(Path.Combine(pack, "old.txt"), FileAttributes.ReadOnly);
        try
        {
            PackSetup.PutInPlace(built, pack);
            Assert.True(File.Exists(Path.Combine(pack, "new.txt")));
            Assert.False(File.Exists(Path.Combine(pack, "old.txt")));
            Assert.False(Directory.Exists(built));
        }
        finally
        {
            foreach (var f in Directory.EnumerateFiles(_root, "old.txt", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal);
        }
        PackSetup.RemoveLeftovers(pack, DateTime.UtcNow);   // the next build's start
        Assert.Equal([pack], Directory.GetDirectories(_root));
    }

    [Fact]
    public void LeftoversOfCutOffBuildsAreRemovedAndNothingElse()
    {
        string pack = Path.Combine(_root, "pack"), id = Guid.NewGuid().ToString("N");
        string build = FakePack(".pack-build-" + id), old = FakePack(".pack-old-" + id);
        string[] mine = [FakePack(".pack-build-mine"), FakePack(".pack-old-2026"), FakePack("other")];
        var now = DateTime.UtcNow;
        PackSetup.RemoveLeftovers(pack, now);   // the build may still run in another window; the old pack is the only one there is
        Assert.True(Directory.Exists(build));
        Assert.True(Directory.Exists(old));
        FakePack("pack");
        PackSetup.RemoveLeftovers(pack, now.AddHours(2));
        Assert.False(Directory.Exists(build));
        Assert.False(Directory.Exists(old));
        Assert.All(mine.Append(pack), dir => Assert.True(File.Exists(Path.Combine(dir, "manifest.json"))));
    }

    [Fact]
    public void OnlyAFaultyPackIsBlamedForAnUnclearError()
    {
        var good = Path.Combine(_root, "good");
        var w = new Axelay.Assets.Pack.PackWriter(good);
        w.WriteJson("other.json", new { });
        w.Finish("test", "0000");
        Assert.Empty(Axelay.Assets.Pack.PackValidator.Validate(good));
        Assert.False(PackSetup.IsPackFault(new NullReferenceException(), good));   // a mistake in the program: not hidden
        Assert.True(PackSetup.IsPackFault(new InvalidDataException(), good));
        File.WriteAllText(Path.Combine(good, "other.json"), "{ \"changed\": 1 }");
        Assert.True(PackSetup.IsPackFault(new NullReferenceException(), good));
        Assert.True(PackSetup.IsPackFault(new KeyNotFoundException(), FakePack("empty-manifest")));
    }
}
