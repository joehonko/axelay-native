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
