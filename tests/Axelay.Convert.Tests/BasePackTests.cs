using Axelay.Assets.Pack;
using Axelay.RomTools;

namespace Axelay.Convert.Tests;

/// <summary>The converter against the ROM: deterministic, valid, and the pack's data equal to what RomTools decodes.</summary>
public sealed class BasePackTests : IDisposable
{
    private readonly string _a = Path.Combine(Path.GetTempPath(), "axelay-base-a-" + Guid.NewGuid().ToString("N"));
    private readonly string _b = Path.Combine(Path.GetTempPath(), "axelay-base-b-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        foreach (var d in new[] { _a, _b }) if (Directory.Exists(d)) Directory.Delete(d, recursive: true);
    }

    [SkippableFact]
    public void ConvertingTwiceGivesIdenticalValidPacks()
    {
        var rom = TestFiles.Rom();
        BasePackConverter.Convert(rom, _a);
        BasePackConverter.Convert(rom, _b);
        Assert.Empty(PackValidator.Validate(_a));
        var filesA = Directory.GetFiles(_a, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(_a, f)).Order().ToList();
        var filesB = Directory.GetFiles(_b, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(_b, f)).Order().ToList();
        Assert.Equal(filesA, filesB);
        foreach (var f in filesA) Assert.True(File.ReadAllBytes(Path.Combine(_a, f)).SequenceEqual(File.ReadAllBytes(Path.Combine(_b, f))), f);
    }

    /// <summary>Every tilemap entry of both stage 1 layers read back through the pack equals the RomTools decode.</summary>
    [SkippableFact]
    public void PackLayersEqualTheRomDecode()
    {
        var rom = TestFiles.Rom();
        BasePackConverter.Convert(rom, _a);
        var pack = Pack.Load(_a);
        var stage = pack.Stage("stage1");
        var (bg1, bg2) = StageMaps.Stage1(Stage1Setup.LoadMemory(rom).Wram7E);
        foreach (var (info, layer) in stage.Layers.Zip(new[] { bg1, bg2 }))
        {
            var grid = pack.Layer("stage1", info);
            Assert.Equal(layer.RowCount * 4, grid.HeightInTiles);
            for (int y = 0; y < grid.HeightInTiles; y++)
                for (int x = 0; x < grid.WidthInTiles; x++)
                    Assert.True(layer.EntryAt(x, y).Value == grid.EntryAt(x, y), $"{info.Name} ({x},{y})");
        }
    }

    [SkippableFact]
    public void PackContents()
    {
        var rom = TestFiles.Rom();
        var manifest = BasePackConverter.Convert(rom, _a);
        Assert.Equal(SnesRom.ReferenceSha1, manifest.SourceRomSha1);
        var pack = Pack.Load(_a);
        var frames = pack.ReadJson<FramesFile>("frames.json");
        // 41 seen in stage 1 (M1) + the ship's weapons and sparks (M3) + the ported enemies' (M4) + the side-view ship's (M5), all drawn
        var expected = Stage1Setup.SpriteDefinitionsSeen.Concat(Stage1Setup.EnemyDefinitions)
            .Concat(Stage1Setup.PlayerObjectDefinitions.Select(d => d.Address)).Concat(Stage1Setup.EnemyPieces)
            .Concat(Stage2Setup.SideViewDefinitions.Select(d => d.Address)).Concat(Stage2Setup.EnemyDefinitions).Concat(Stage2Setup.EnemyPieces).Concat(Stage3Setup.EnemyPieces).Concat(Stage4Setup.EnemyPieces)
            .Concat(Stage1Setup.EnemySmallDefinitions).Distinct().ToList();
        // the wind laser's bare pieces in bank $13 (M6 step 6), keyed "$13:xxxx"
        expected.AddRange(WindLaser.Pieces(rom!).Select(p => WindLaser.Bank << 16 | p.Address));
        // stage 3's (M5 step 12i) have no frame picture: its sprite tiles change with the loads
        var stage3Only = Stage3Setup.EnemyDefinitions.Except(expected).ToList();
        var stage4Only = Stage4Setup.EnemyDefinitions.Except(expected).Except(stage3Only).ToList();   // the same on stage 4 (M5 step 12o)
        var stage5Only = Stage5Setup.EnemyDefinitions.Except(expected).Except(stage3Only).Except(stage4Only).ToList();   // and on stage 5 (M5 step 12ac)
        var stage6Only = Stage6Setup.EnemyDefinitions.Except(expected).Except(stage3Only).Except(stage4Only).Except(stage5Only).ToList();   // and stage 6's (M5 step 12aj2; pictures in 12am)
        Assert.Equal(expected.Count + stage3Only.Count + stage4Only.Count + stage5Only.Count + stage6Only.Count, frames.Definitions.Count);
        Assert.True(expected.Count >= 97);
        Assert.Equal(expected.Count, frames.Definitions.Count(d => d.Frame != null));
        Assert.Equal(0, manifest.Skipped.Count(s => s.Item.StartsWith("frames/")));
        var sprites = pack.ReadJson<SpritesFile>("sprites.json");
        Assert.Equal(22, sprites.ShipFrames.Count);
        Assert.Equal(3, sprites.StageUploads.Count);   // the sparks (2) and the explosions' tiles (M4 step 12)
        Assert.Equal([2, 3, 5, 6, 7, 9, 10, 11], sprites.Weapons.Select(w => w.Id));
        Assert.Equal(326, pack.ReadJson<ScriptFile>("stages/stage1/script.json").Records.Count);
        var palette = pack.ReadJson<PaletteFile>("palettes/stage1.json");
        var cgram = File.ReadAllBytes(TestFiles.Capture(TestFiles.SnapshotPrefix + "-cgram.bin"));
        Assert.Equal(252, Enumerable.Range(0, 256).Count(c => palette.Raw[c] == (cgram[c * 2] | cgram[c * 2 + 1] << 8)));
    }

    /// <summary>M5 step 2: stage 2's folder (side view): both layers read back equal the RomTools decode, and its palette,
    /// sheets, BG3, ground table and sprite page are there.</summary>
    [SkippableFact]
    public void Stage2RoundTrips()
    {
        var rom = TestFiles.Rom();
        var manifest = BasePackConverter.Convert(rom, _a);
        var pack = Pack.Load(_a);
        var stage = pack.Stage("stage2");
        Assert.Equal((1, StageFile.Side), (stage.Index, stage.View));
        Assert.Equal((0, StageFile.Top), (pack.Stage("stage1").Index, pack.Stage("stage1").View));
        var memory = Stage2Setup.LoadMemory(rom);
        var (bg1, bg2) = StageMaps.Stage2(memory.Wram7E);
        Assert.Equal([248, 112], stage.Layers.Select(l => l.WidthInMetatiles));
        foreach (var (info, layer) in stage.Layers.Zip(new[] { bg1, bg2 }))
        {
            Assert.Equal((StageLayerInfo.Right, 8), (info.Direction, info.RowCount));
            var grid = pack.Layer("stage2", info);
            for (int y = 0; y < grid.HeightInTiles; y++)
                for (int x = 0; x < grid.WidthInTiles; x++)
                    Assert.True(layer.EntryAt(x, y).Value == grid.EntryAt(x, y), $"{info.Name} ({x},{y})");
        }
        Assert.Equal(Stage2Setup.RunTimeColours, pack.ReadJson<PaletteFile>(stage.Palette).RunTimeColours);
        Assert.Equal("chr/stage2-obj-fixed.png", stage.Chr["obj-fixed"].File);
        Assert.Equal("chr/weapon-side-02.png", stage.Chr["weapon-02"].File);
        var bg3 = pack.Bg3("stage2", stage)!;
        Assert.Equal((4, 28 * 32), (bg3.FirstRow, bg3.Entries.Count));
        Assert.Equal(Stage2Setup.Ground(memory).Select(b => (int)b), pack.Ground("stage2", stage)!.Tiles);
        var sprites = pack.Sprites("stage2", stage);
        // the side-view ship (M5 step 4): stage 1's frame table, the stage's own sheets
        Assert.Equal(ShipGraphics.FrameCount, sprites.ShipFrames.Count);
        Assert.Equal(["obj-stream-0AE29D", "obj-stream-0AF65A"], sprites.ShipFrames.Select(f => f.Sheet).Distinct().Order());
        Assert.DoesNotContain(manifest.Skipped, s => s.Item == "stage2 ship frames");
        Assert.Equal([0x0A, 0x38, 0x3C, 0x5A], stage.TileLoads!.Select(l => l.Argument).Order());   // $3D (boss arena) is skipped
        // $3C (M5 step 9d): the HUD font over BG2's tilemap, all 2,048 words
        Assert.Equal(2048, stage.TileLoads!.Single(l => l.Argument == 0x3C && l.Target == TileLoadInfo.Bg2Map).Entries!.Count);
        Assert.DoesNotContain(manifest.Skipped, s => s.Item == "stage2 tile load 60 ($06:8000)");
        Assert.Equal(272, pack.ReadJson<ScriptFile>("stages/stage2/script.json").Records.Count);
    }

    /// <summary>Stage 3 (M5 step 12b): a top view whose two layers come back from the pack as RomTools reads them (16 metatiles
    /// wide, read from the last row back), with its palette, ground table, script tile loads and sprite page.</summary>
    [SkippableFact]
    public void Stage3RoundTrips()
    {
        var rom = TestFiles.Rom();
        var manifest = BasePackConverter.Convert(rom, _a);
        var pack = Pack.Load(_a);
        var stage = pack.Stage("stage3");
        Assert.Equal((2, StageFile.Top), (stage.Index, stage.View));
        var memory = Stage3Setup.LoadMemory(rom);
        var (bg1, bg2) = StageMaps.Stage3(memory.Wram7E);
        Assert.Equal([(16, 280, 279), (16, 160, 159)], stage.Layers.Select(l => (l.WidthInMetatiles, l.RowCount, l.FirstRowRead)));
        foreach (var (info, layer) in stage.Layers.Zip(new[] { bg1, bg2 }))
        {
            Assert.Equal(StageLayerInfo.Up, info.Direction);
            var grid = pack.Layer("stage3", info);
            for (int y = 0; y < grid.HeightInTiles; y++)
                for (int x = 0; x < grid.WidthInTiles; x++)
                    Assert.True(layer.EntryAt(x, y).Value == grid.EntryAt(x, y), $"{info.Name} ({x},{y})");
        }
        Assert.Equal(Stage3Setup.RunTimeColours, pack.ReadJson<PaletteFile>(stage.Palette).RunTimeColours);
        Assert.Equal("chr/stage3-obj-fixed.png", stage.Chr["obj-fixed"].File);
        Assert.Equal("chr/weapon-02.png", stage.Chr["weapon-02"].File);
        var ground = pack.Ground("stage3", stage)!;
        Assert.All(ground.Tiles, t => Assert.Equal(0, t));
        Assert.Equal([0x01, 0x02, 0x11, 0x12, 0x13, 0x14], ground.Loads!.Select(l => l.Argument));
        // all 17 tile-load arguments of the script land in BG or sprite tiles
        Assert.Equal(17 + 6 + 2, stage.TileLoads!.Count);   // 17 loads, 6 video copies and the boss's 2 entries (M5 step 12i)
        Assert.DoesNotContain(manifest.Skipped, s => s.Item.StartsWith("stage3 tile load"));
        var sprites = pack.Sprites("stage3", stage);
        Assert.Equal(["obj-stream-0AECBB", "obj-stream-0CEC88"], sprites.ShipFrames.Select(f => f.Sheet).Distinct().Order());
        Assert.Equal([(128, 8), (144, 8), (136, 8), (152, 40), (226, 30)], sprites.StageUploads.Select(u => (u.Tile, u.Count)));
        Assert.Equal(266, pack.ReadJson<ScriptFile>("stages/stage3/script.json").Records.Count);   // the two guard records included
        // M5 step 12c: stage 3's scroll.json equals what RomTools reads
        var scroll3 = pack.Scroll("stage3", stage)!;
        var data3 = StageScrollData.Stage3(rom);
        Assert.Equal(new int?[] { data3.StartSpeed, data3.Bg2StartSpeed }, scroll3.Layers.Select(l => (int?)l.StartSpeed).ToArray());
        Assert.Equal([data3.Bg1SpeedAfterTrigger, data3.Bg2SpeedAfterTrigger], scroll3.Layers.Select(l => l.SpeedAfterTrigger));
        Assert.Equal(("bg1", 255, 256), (scroll3.TriggerLayer, scroll3.HorizontalRange, scroll3.HorizontalBase));
        Assert.Equal(data3.Backdrop, scroll3.Backdrop);
        Assert.Equal(data3.Haze, scroll3.Haze);
        Assert.DoesNotContain(manifest.Skipped, s => s.Item.StartsWith("stage3 scroll"));
    }

    /// <summary>Stage 4 (M5 step 12m): a side view with 16 metatile rows whose layers come back from the pack as RomTools reads them,
    /// with its palette, ground table, the water (bg3.json with its surface frames), script tile loads, the video copy and sprite page.</summary>
    [SkippableFact]
    public void Stage4RoundTrips()
    {
        var rom = TestFiles.Rom();
        var manifest = BasePackConverter.Convert(rom, _a);
        var pack = Pack.Load(_a);
        var stage = pack.Stage("stage4");
        Assert.Equal((3, StageFile.Side), (stage.Index, stage.View));
        var memory = Stage4Setup.LoadMemory(rom);
        var (bg1, bg2) = StageMaps.Stage4(memory.Wram7E);
        Assert.Equal([(248, 16), (40, 16)], stage.Layers.Select(l => (l.WidthInMetatiles, l.RowCount)));
        foreach (var (info, layer) in stage.Layers.Zip(new[] { bg1, bg2 }))
        {
            Assert.Equal(StageLayerInfo.Right, info.Direction);
            var grid = pack.Layer("stage4", info);
            for (int y = 0; y < grid.HeightInTiles; y++)
                for (int x = 0; x < grid.WidthInTiles; x++)
                    Assert.True(layer.EntryAt(x, y).Value == grid.EntryAt(x, y), $"{info.Name} ({x},{y})");
        }
        Assert.Equal(Stage4Setup.RunTimeColours, pack.ReadJson<PaletteFile>(stage.Palette).RunTimeColours);
        Assert.Equal(Stage4Setup.LoadedBgTiles, stage.Chr["stage4-bg"].TileCount);
        Assert.Equal("chr/stage4-obj-fixed.png", stage.Chr["obj-fixed"].File);
        var ground = pack.Ground("stage4", stage)!;
        Assert.Equal(Stage4Setup.Ground(memory).Select(b => (int)b), ground.Tiles);
        Assert.Equal([0x01, 0x02, 0x04, 0x05], ground.Loads!.Select(l => l.Argument));
        Assert.Equal([0x0F, 0x10, 0x16, 0x17, 0x1B, 0x1C, 0x100], stage.TileLoads!.Select(l => l.Argument));
        Assert.Equal(("obj", 384, 32), stage.TileLoads!.Where(l => l.Argument == 0x100).Select(l => (l.Target, l.FirstTile, l.TileCount)).Single());
        Assert.DoesNotContain(manifest.Skipped, s => s.Item.StartsWith("stage4 tile load"));
        var bg3 = pack.Bg3("stage4", stage)!;
        Assert.Equal((40, 24, 64, 4), (bg3.FirstRow, bg3.Rows, bg3.MapRows, bg3.Animation!.Frames.Count));
        Assert.Equal(bg3.Animation.Frames[0], bg3.Entries.Take(64));
        var sprites = pack.Sprites("stage4", stage);
        Assert.Equal(["obj-stream-0AE29D", "obj-stream-0AF65A"], sprites.ShipFrames.Select(f => f.Sheet).Distinct().Order());
        Assert.Equal([(128, 8), (144, 8), (136, 8), (152, 40), (226, 30)], sprites.StageUploads.Select(u => (u.Tile, u.Count)));
        Assert.Equal(296, pack.ReadJson<ScriptFile>("stages/stage4/script.json").Records.Count);   // the two guard records included
    }

    /// <summary>Stage 5 (M5 step 12w): a top view with 8-metatile-wide layers whose rows come back from the pack as RomTools reads them,
    /// with its palette, ground table, script tile loads, the video copies and sprite page.</summary>
    [SkippableFact]
    public void Stage5RoundTrips()
    {
        var rom = TestFiles.Rom();
        var manifest = BasePackConverter.Convert(rom, _a);
        var pack = Pack.Load(_a);
        var stage = pack.Stage("stage5");
        Assert.Equal((4, StageFile.Top), (stage.Index, stage.View));
        var memory = Stage5Setup.LoadMemory(rom);
        var (bg1, bg2) = StageMaps.Stage5(memory.Wram7E);
        Assert.Equal([(8, 320), (8, 320)], stage.Layers.Select(l => (l.WidthInMetatiles, l.RowCount)));
        foreach (var (info, layer) in stage.Layers.Zip(new[] { bg1, bg2 }))
        {
            Assert.Equal(StageLayerInfo.Up, info.Direction);
            var grid = pack.Layer("stage5", info);
            for (int y = 0; y < grid.HeightInTiles; y += 3)
                for (int x = 0; x < grid.WidthInTiles; x++)
                    Assert.True(layer.EntryAt(x, y).Value == grid.EntryAt(x, y), $"{info.Name} ({x},{y})");
        }
        Assert.Equal(Stage5Setup.RunTimeColours, pack.ReadJson<PaletteFile>(stage.Palette).RunTimeColours);
        Assert.Equal(Stage5Setup.LoadedBgTiles, stage.Chr["stage5-bg"].TileCount);
        Assert.Equal("chr/stage5-obj-fixed.png", stage.Chr["obj-fixed"].File);
        Assert.Equal(Stage5Setup.Ground(memory).Select(b => (int)b), pack.Ground("stage5", stage)!.Tiles);
        Assert.Empty(pack.Ground("stage5", stage)!.Loads ?? []);
        Assert.Equal([11, 12, 24, 44, 47, 48, 50, 82, 87, 101, 103, 111, 116], stage.TileLoads!.Where(l => l.Argument < 0x100).Select(l => l.Argument));
        Assert.Equal(10, stage.TileLoads!.Count(l => l.Argument >= 0x100));   // the ten sub-command 7 copies
        Assert.DoesNotContain(manifest.Skipped, s => s.Item.StartsWith("stage5 tile load"));
        Assert.Equal("scroll.json", stage.Scroll);
        var scroll = pack.Scroll("stage5", stage)!;
        var rom5 = StageScrollData.Stage5(rom);
        Assert.Equal(rom5.TriggerDistance, scroll.TriggerDistance);
        Assert.Equal(rom5.Haze, scroll.Haze);
        Assert.Equal(rom5.Backdrop, scroll.Backdrop);
        Assert.Equal(scroll.Layers[0].Curve, scroll.Layers[1].Curve);   // both channels read $7E:F000
        Assert.Equal((5, 5, 5, 48), (scroll.Lava!.Pulse.Count, scroll.Lava.Forward.Count, scroll.Lava.Reverse.Count, scroll.Lava.FlatLines));
        var sprites = pack.Sprites("stage5", stage);
        Assert.Equal(["obj-stream-0AECBB", "obj-stream-0CEC88"], sprites.ShipFrames.Select(f => f.Sheet).Distinct().Order());
        Assert.Equal([(128, 8), (144, 8), (136, 8), (152, 8), (160, 32), (226, 30)], sprites.StageUploads.Select(u => (u.Tile, u.Count)));
        Assert.Equal(290, pack.ReadJson<ScriptFile>("stages/stage5/script.json").Records.Count);   // the two guard records included
    }

    /// <summary>Stage 6 (M5 step 12ag): a side view whose space-part layers (12 pages of 8 columns x 16 rows) come back from the pack as
    /// RomTools reads them, with its palette, ground table, BG3, script and sprite page.</summary>
    [SkippableFact]
    public void Stage6RoundTrips()
    {
        var rom = TestFiles.Rom();
        var manifest = BasePackConverter.Convert(rom, _a);
        var pack = Pack.Load(_a);
        var stage = pack.Stage("stage6");
        Assert.Equal((5, StageFile.Side), (stage.Index, stage.View));
        var memory = Stage6Setup.LoadMemory(rom);
        var (bg1, bg2) = StageMaps.Stage6(memory.Wram7E);
        var (bb1, bb2) = StageMaps.Stage6Base(Stage6Setup.LoadBaseMemory(rom).Wram7E);
        Assert.Equal([(96, 16), (96, 16), (216, 8), (24, 8)], stage.Layers.Select(l => (l.WidthInMetatiles, l.RowCount)));
        foreach (var (info, layer) in stage.Layers.Zip(new[] { bg1, bg2, bb1, bb2 }))
        {
            Assert.Equal(StageLayerInfo.Right, info.Direction);
            var grid = pack.Layer("stage6", info);
            for (int y = 0; y < grid.HeightInTiles; y += 3)
                for (int x = 0; x < grid.WidthInTiles; x++)
                    Assert.True(layer.EntryAt(x, y).Value == grid.EntryAt(x, y), $"{info.Name} ({x},{y})");
        }
        Assert.Equal(Stage6Setup.RunTimeColours, pack.ReadJson<PaletteFile>(stage.Palette).RunTimeColours);
        Assert.Equal(Stage6Setup.LoadedBgTiles, stage.Chr["stage6-bg"].TileCount);
        Assert.Equal("chr/stage6-obj-fixed.png", stage.Chr["obj-fixed"].File);
        Assert.Equal(Stage6Setup.Ground(memory).Select(b => (int)b), pack.Ground("stage6", stage)!.Tiles);
        var bg3 = pack.Bg3("stage6", stage)!;
        Assert.Equal(("stage6-bg3", 4, 32, 32), (bg3.Chr, bg3.FirstRow, bg3.Columns, bg3.Rows));
        Assert.Equal(Stage6Setup.Bg3Map(rom).Select(e => (int)e), bg3.Entries);
        Assert.Equal([52, 53, 54, 55, 58, 63, 64, 67, 69, 70, 74, 75, 78, 91], stage.TileLoads!.Select(l => l.Argument).Where(a => a < 0x100).Order());   // 75 = $4B, the final boss's (M5 step 12am)
        Assert.Equal("scroll.json", stage.Scroll);
        var phases = pack.SideScroll("stage6", stage)!.Phases!;
        var tables = StageScrollData.Stage6(rom);
        Assert.Equal((3840, 128, 384, 3904, 48, 256, 128, 4695, 12288), (phases.BaseStart, phases.BaseBg1Speed, phases.BaseBg2Speed, phases.BaseTrigger, phases.BaseBg2SpeedAfter, phases.MainOffSpeed, phases.MainOnSpeed, phases.Bg2StopPosition, phases.Bg2Creep));
        Assert.Equal(tables.Scroll.TriggerDistance, pack.SideScroll("stage6", stage)!.TriggerDistance);
        var sprites = pack.Sprites("stage6", stage);
        Assert.Equal(["obj-stream-0AE29D", "obj-stream-0AF65A"], sprites.ShipFrames.Select(f => f.Sheet).Distinct().Order());
        Assert.Equal([(128, 8), (144, 8), (136, 8), (152, 8), (160, 32), (226, 30)], sprites.StageUploads.Select(u => (u.Tile, u.Count)));   // 136-191: what stage 5 left (M5 step 12an)
        Assert.Equal(11, stage.TileLoads!.Count(l => l.Argument >= 0x100));   // the sub-command 7 copies, $3B (a tilemap) left out (M5 step 12an)
        Assert.Equal(363, pack.ReadJson<ScriptFile>("stages/stage6/script.json").Records.Count);   // the two guard records included
    }

    /// <summary>scroll.json (M2) read back through the pack equals what RomTools reads from the ROM.</summary>
    [SkippableFact]
    public void ScrollDataRoundTrips()
    {
        var rom = TestFiles.Rom();
        BasePackConverter.Convert(rom, _a);
        var pack = Pack.Load(_a);
        var scroll = pack.Scroll("stage1", pack.Stage("stage1"));
        Assert.NotNull(scroll);
        var data = StageScrollData.Stage1(rom);
        Assert.Equal(["bg1", "bg2"], scroll.Layers.Select(l => l.Name));
        Assert.Equal(data.CurveBg1, scroll.Layers[0].Curve);
        Assert.Equal(data.CurveBg2, scroll.Layers[1].Curve);
        Assert.Equal((0x0800, 0x00C0, 0x0800), (scroll.Layers[0].StartSpeed, scroll.Layers[0].SpeedAfterTrigger, scroll.Layers[1].SpeedAfterTrigger));
        Assert.Equal(data.Haze, scroll.Haze);
        Assert.Equal(data.Backdrop, scroll.Backdrop);
        Assert.Equal(11, scroll.Brightness);
    }
}
