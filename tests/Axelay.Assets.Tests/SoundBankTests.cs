using Axelay.Assets.Pack;

namespace Axelay.Assets.Tests;

/// <summary>sound.json and its pieces (M7 step 1) in a small synthetic pack: loaded, written over a sound-chip image, and damaged.</summary>
public sealed class SoundBankTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "axelay-sound-test-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    private void Write(string piece = "AAAAAA", int length = 3, bool bootRom = true, int bootLength = 64)
    {
        var w = new PackWriter(_root);
        w.WriteBytes("sound/AAAAAA.bin", [1, 2, 3]);
        w.WriteBytes("sound/BBBBBB.bin", [9, 9]);
        if (bootRom) w.WriteBytes("sound/boot.bin", new byte[bootLength]);
        w.WriteJson("sound.json", new SoundFile("test", "$01:8000",
            [new SoundPieceInfo("AAAAAA", "sound/AAAAAA.bin", "$AA:AAAA", false, length), new SoundPieceInfo("BBBBBB", "sound/BBBBBB.bin", "$BB:BBBB", true, 2)],
            new SortedDictionary<string, List<SoundSetEntryInfo>>(StringComparer.Ordinal)
            {
                ["$01:8000"] = [new(0x0200, piece), new(0x0201, "BBBBBB")],
                ["$01:8009"] = [new(0xFFFE, "BBBBBB")],
            },
            [new SoundStageInfo(0, "$01:8009", 0x69, 0x4E)], [new SoundScriptInfo(1, "$01:8009")], [new SoundSongInfo(0x4E, 0x69, "$01:8000")], bootRom ? "sound/boot.bin" : null));
        w.Finish("test", "0000");
    }

    [Fact]
    public void SetsWriteTheirPiecesInOrder()
    {
        Write();
        Assert.Empty(PackValidator.Validate(_root));
        var bank = Pack.Pack.Load(_root).Sound()!;
        var memory = new byte[0x10000];
        var written = new bool[0x10000];
        bank.WriteSet("$01:8000", memory, written);
        Assert.Equal([1, 9, 9], memory[0x200..0x203]);   // the later piece overwrites the earlier
        Assert.Equal(3, written.Count(b => b));
        bank.WriteSet("$01:8009", memory);
        Assert.Equal([9, 9], memory[0xFFFE..]);
        Assert.Equal(["$01:8000", "$01:8009"], bank.SetNames);
    }

    [Fact]
    public void ValidatorReportsBadSoundData()
    {
        Write(piece: "CCCCCC");
        Assert.Contains(PackValidator.Validate(_root), p => p.StartsWith("sound.json") && p.Contains("CCCCCC"));
        Directory.Delete(_root, recursive: true);
        Write(length: 4);
        Assert.Contains(PackValidator.Validate(_root), p => p.StartsWith("sound.json"));
    }

    [Fact]
    public void BootRomComesFromThePack()
    {
        Write();
        Assert.Equal(64, Pack.Pack.Load(_root).Sound()!.BootRom.Length);
    }

    [Fact]
    public void PackWithoutBootRomIsRefusedWithARebuildMessage()
    {
        Write(bootRom: false);
        var e = Assert.Throws<OutdatedPackException>(() => Pack.Pack.Load(_root).Sound());
        Assert.Contains("Rebuild your pack", e.Message);
        Assert.Contains(PackValidator.Validate(_root), p => p.StartsWith("sound.json") && p.Contains("Rebuild your pack"));
    }

    [Fact]
    public void BootRomOfTheWrongSizeIsInvalid()
    {
        Write(bootLength: 63);
        Assert.Contains(PackValidator.Validate(_root), p => p.StartsWith("sound.json") && p.Contains("63 bytes"));
    }
}
