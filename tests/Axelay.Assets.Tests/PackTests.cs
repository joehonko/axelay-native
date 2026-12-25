using Axelay.Assets.Pack;
using Axelay.Assets.Png;

namespace Axelay.Assets.Tests;

/// <summary>A small synthetic pack (no ROM involved): written, loaded, validated, and damaged.</summary>
public sealed class PackTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "axelay-pack-test-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    private void WriteSample()
    {
        var w = new PackWriter(_root);
        w.WriteJson("palettes/test.json", new PaletteFile("test", Enumerable.Repeat("#000000", 256).ToList(), Enumerable.Repeat(0, 256).ToList(), [], ""));
        var grey = Enumerable.Range(0, 16).Select(i => unchecked((int)0xFF000000) | i * 0x111111).ToArray();
        w.WritePng("chr/test.png", PngImage.CreateIndexed(8, 8, new byte[64], grey));
        // metatile 5: entries 0..15; map 2x1: (5 plain), (5 mirrored)
        w.WriteJson("stages/t/metatiles.json", new MetatileFile(0, [new MetatileEntry(5, Enumerable.Range(0, 16).ToArray())]));
        var map = new TiledMap("map", "1.10", "orthogonal", "right-down", 2, 1, 32, 32, false, 2, 1,
            [new TiledLayer(1, "t", "tilelayer", 2, 1, 0, 0, 1, true, [6, 6 | StageGrid.FlipHorizontal])],
            [new TiledTileset(1, "t", "t.png", 32, 32, 32, 32, 1, 1, 0, 0)]);
        w.WriteJson("stages/t/map.tmj", map);
        w.WriteJson("stages/t/script.json", new ScriptFile("", []));
        w.WriteJson("stages/t/stage.json", new StageFile("t", "palettes/test.json", "script.json",
            new SortedDictionary<string, ChrSheetInfo> { ["bg"] = new("chr/test.png", 4, 1, "test") },
            [new StageLayerInfo("t", "map.tmj", "metatiles.json", "bg", 2, 1, 0, "")]));
        w.Skip("something", "not in this test");
        w.Finish("test", "0000");
    }

    // M14: the writer replaces a pack or an empty folder, never another folder
    [Fact]
    public void WriterRefusesAFolderThatIsNotAPack()
    {
        Directory.CreateDirectory(_root);
        File.WriteAllText(Path.Combine(_root, "keep.txt"), "mine");
        Assert.Throws<IOException>(() => new PackWriter(_root));
        Assert.True(File.Exists(Path.Combine(_root, "keep.txt")));
        File.Delete(Path.Combine(_root, "keep.txt"));
        WriteSample();   // empty: fine
        WriteSample();   // a pack: replaced
        Assert.Empty(PackValidator.Validate(_root));
    }

    // M14: '..' with backslashes cannot leave the pack either
    [Fact]
    public void PathsWithBackslashDotsAreRefused()
    {
        WriteSample();
        var pack = Pack.Pack.Load(_root);
        Assert.Throws<InvalidDataException>(() => pack.FullPath("palettes/..\\..\\x.json"));
        Assert.Throws<InvalidDataException>(() => pack.FullPath("../x.json"));
    }

    [Fact]
    public void WrittenPackLoadsAndValidates()
    {
        WriteSample();
        Assert.Empty(PackValidator.Validate(_root));
        var pack = Pack.Pack.Load(_root);
        Assert.Equal(Manifest.FormatName, pack.Manifest.Format);
        Assert.Single(pack.Manifest.Skipped);
        var stage = pack.Stage("t");
        var grid = pack.Layer("t", stage.Layers[0]);
        Assert.Equal(5, grid.Cell(0, 0).Number);
        Assert.True(grid.Cell(1, 0).Mirror);
        Assert.Equal(0, grid.EntryAt(0, 0));
        Assert.Equal(3 ^ 0x4000, grid.EntryAt(4, 0));   // mirrored: column 3 first, X flip toggled
    }

    [Fact]
    public void WritingTwiceGivesIdenticalFiles()
    {
        WriteSample();
        var first = Directory.GetFiles(_root, "*", SearchOption.AllDirectories).OrderBy(f => f).Select(File.ReadAllBytes).ToList();
        WriteSample();
        var second = Directory.GetFiles(_root, "*", SearchOption.AllDirectories).OrderBy(f => f).Select(File.ReadAllBytes).ToList();
        Assert.Equal(first, second);
    }

    [Fact]
    public void ValidatorReportsChangedAndUnlistedFiles()
    {
        WriteSample();
        File.AppendAllText(Path.Combine(_root, "stages", "t", "script.json"), " ");
        File.WriteAllText(Path.Combine(_root, "extra.txt"), "x");
        var problems = PackValidator.Validate(_root);
        Assert.Contains("changed: stages/t/script.json", problems);
        Assert.Contains("unlisted: extra.txt", problems);
    }

    [Fact]
    public void ValidatorReportsMissingMetatiles()
    {
        WriteSample();
        var w = Path.Combine(_root, "stages", "t", "metatiles.json");
        File.WriteAllText(w, File.ReadAllText(w).Replace("\"number\": 5", "\"number\": 7"));
        // refresh the manifest entry so only the content problem remains
        var m = Path.Combine(_root, "manifest.json");
        var manifest = File.ReadAllText(m);
        var old = Pack.Pack.Load(_root).Manifest.Files["stages/t/metatiles.json"];
        File.WriteAllText(m, manifest.Replace(old, Pack.Pack.Sha256(w)));
        Assert.Contains(PackValidator.Validate(_root), p => p.Contains("uses metatile 5"));
    }

    [Fact]
    public void ValidatorReportsBrokenTexts()
    {
        var w = new PackWriter(_root);
        w.WriteBytes("texts.json", "{ \"records\": "u8.ToArray());   // listed with its right checksum, but cut short
        w.Finish("test", "0000");
        Assert.Contains(PackValidator.Validate(_root), p => p.StartsWith("texts.json: "));
    }

    [Theory]
    [InlineData(int.MaxValue, 1)]
    [InlineData(50000, 50000)]
    [InlineData(1 << 26, 1)]
    public void AnAbsurdPngSizeIsRefusedWithAMessage(int width, int height)
    {
        var file = PngCodec.Encode(PngImage.CreateIndexed(1, 1, [0], [0]));
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(file.AsSpan(16), width);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(file.AsSpan(20), height);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(29), Crc(file.AsSpan(12, 17)));   // the header's checksum made right again
        Assert.Contains("too large", Assert.Throws<FormatException>(() => PngCodec.Decode(file)).Message);
    }

    private static uint Crc(ReadOnlySpan<byte> data)
    {
        uint c = 0xFFFFFFFF;
        foreach (byte b in data)
        {
            c ^= b;
            for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
        }
        return ~c;
    }

    [Fact]
    public void PathsMustStayInsideThePack()
    {
        WriteSample();
        var pack = Pack.Pack.Load(_root);
        Assert.Throws<InvalidDataException>(() => pack.FullPath("../outside.json"));
    }
}
