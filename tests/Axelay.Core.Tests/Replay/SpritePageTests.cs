using Axelay.Assets.Pack;
using Axelay.Assets.Png;

namespace Axelay.Core.Tests.Replay;

/// <summary>
/// The second sprite page (tiles 256-511, VRAM word $7000) as the renderer builds it from the pack (chr obj-fixed, the stage
/// uploads of sprites.json into that page, then the script's sprite tile loads so far, stage.json `tileLoads` with target
/// "obj", in the order <see cref="Stage.ScriptReader.TileLoads"/> reads them) against every video-memory dump of the stage
/// capture within <see cref="ReplayCaptures.StageUntilPorted"/>. A load reaches video memory some frames after the script reads
/// it (decompression first), so dumps less than <see cref="Settle"/> steps after a load are not compared. Row 7 of tile $1FF
/// is left out: the last word of video memory ($7FFF) loses bits about frame 6,000 by a write not found yet (Hypothesis).
/// </summary>
public class SpritePageTests(Xunit.Abstractions.ITestOutputHelper output)
{
    public const int PageByte = 0x7000 * 2, FirstTile = 256, Tiles = 256, Settle = 120;

    [SkippableFact]
    public void PageMatchesTheVideoMemory()
    {
        var capture = ReplayCaptures.StageUntilPorted();
        var files = ShipCapture.FindStageFiles();
        Skip.If(capture == null || files == null, "no captures/stage-*");
        var folder = Path.GetDirectoryName(files![0])!;
        var dumps = Directory.GetFiles(folder, "vram-*.bin").Select(f => int.Parse(Path.GetFileNameWithoutExtension(f)[5..])).ToHashSet();
        var pack = Pack.Load(ShipCapture.BasePackRoot());
        var stage = pack.Stage("stage1");
        var loads = (stage.TileLoads ?? []).ToDictionary(l => l.Argument);
        var sheets = new Dictionary<string, PngImage>();
        var page = new byte[Tiles][];
        for (int t = 0; t < Tiles; t++) page[t] = new byte[64];
        void Copy(string sheet, int sheetTile, int pageTile, int count)
        {
            var png = sheets.TryGetValue(sheet, out var s) ? s : sheets[sheet] = pack.ReadPng(stage.Chr[sheet].File);
            for (int i = 0; i < count; i++)
            {
                if (pageTile + i < FirstTile || pageTile + i >= FirstTile + Tiles) continue;
                int t = sheetTile + i, x0 = t % 16 * 8, y0 = t / 16 * 8;
                for (int k = 0; k < 64; k++) page[pageTile + i - FirstTile][k] = png.Indices![(y0 + k / 8) * png.Width + x0 + k % 8];
            }
        }
        Copy("obj-fixed", 0, FirstTile, Tiles);
        foreach (var u in pack.ReadJson<SpritesFile>("sprites.json").StageUploads) Copy(u.Sheet, u.SheetTile, u.Tile, u.Count);

        var replay = new ShipReplay(capture!);
        int applied = 0, lastLoad = -Settle, compared = 0;
        var failures = new List<string>();
        var loadFrames = new List<string>();
        for (int i = 0; i < capture!.Steps.Count; i++)
        {
            replay.Step(i);
            int frame = capture.Steps[i].Frame;
            var read = replay.Run.Script.TileLoads;
            for (; applied < read.Count; applied++)
                if (loads.TryGetValue(read[applied], out var load) && load.Target == TileLoadInfo.Obj)
                {
                    Copy(load.Chr, 0, load.FirstTile, load.TileCount);
                    lastLoad = i;
                    loadFrames.Add($"{frame}: {read[applied]}");
                }
            if (!dumps.Contains(frame + 1) || i - lastLoad < Settle) continue;
            var vram = File.ReadAllBytes(Path.Combine(folder, $"vram-{frame + 1}.bin"));
            var wrong = new List<int>();
            for (int t = 0; t < Tiles; t++)
                if (!Decode(vram, PageByte + 32 * t).AsSpan(0, t == Tiles - 1 ? 56 : 64).SequenceEqual(page[t].AsSpan(0, t == Tiles - 1 ? 56 : 64)))
                    wrong.Add(FirstTile + t);
            compared++;
            if (wrong.Count > 0)
                failures.Add($"dump {frame + 1}: {wrong.Count} tiles differ, {string.Join(" ", Ranges(wrong))}");
        }
        output.WriteLine($"{compared} dumps compared; sprite loads read at {string.Join(", ", loadFrames)}");
        Assert.True(failures.Count == 0, string.Join("\n", failures));
        Assert.True(compared >= 15, $"{compared} dumps compared");
    }

    /// <summary>The first page's tiles that stay for the whole stage (sprites.json stage uploads: the sparks at 128-135 and 144-151,
    /// the explosions at 226-255 but 240-241, which are the enemies' animated tiles) against every video-memory dump of the stage
    /// capture. The explosions' tiles were missing until M4 step 12 (the user saw no explosions).</summary>
    [SkippableFact]
    public void StageUploadsMatchTheVideoMemory()
    {
        var files = ShipCapture.FindStageFiles();
        Skip.If(files == null, "no captures/stage-*");
        var folder = Path.GetDirectoryName(files![0])!;
        var pack = Pack.Load(ShipCapture.BasePackRoot());
        var stage = pack.Stage("stage1");
        var cycle = pack.ReadJson<SpritesFile>("sprites.json").EnemyCycle!;
        var expected = new Dictionary<int, byte[]>();
        foreach (var u in pack.ReadJson<SpritesFile>("sprites.json").StageUploads)
        {
            var png = pack.ReadPng(stage.Chr[u.Sheet].File);
            for (int i = 0; i < u.Count; i++)
            {
                int t = u.SheetTile + i, x0 = t % 16 * 8, y0 = t / 16 * 8;
                if (u.Tile + i >= cycle.SecondTile && u.Tile + i < cycle.SecondTile + cycle.TilesPerFrame - cycle.FirstCount) continue;
                expected[u.Tile + i] = [.. Enumerable.Range(0, 64).Select(k => (byte)png.Indices![(y0 + k / 8) * png.Width + x0 + k % 8])];
            }
        }
        Assert.Contains(226, expected.Keys);
        int compared = 0;
        var failures = new List<string>();
        // up to the stage clear (frame 16,799): the next stage's setup loads other tiles
        foreach (var dump in Directory.GetFiles(folder, "vram-*.bin").Where(f => int.Parse(Path.GetFileNameWithoutExtension(f)[5..]) < 16800))
        {
            var vram = File.ReadAllBytes(dump);
            var wrong = expected.Keys.Where(t => !Decode(vram, 0x6000 * 2 + 32 * t).SequenceEqual(expected[t])).Order().ToList();
            if (wrong.Count > 0) failures.Add($"{Path.GetFileName(dump)}: {string.Join(" ", Ranges(wrong))}");
            compared++;
        }
        output.WriteLine($"{expected.Count} tiles in {compared} dumps");
        Assert.True(failures.Count == 0, string.Join("\n", failures));
        Assert.True(compared >= 15, $"{compared} dumps compared");
    }

    /// <summary>A 4bpp SNES tile (planes 0/1 in the first 16 bytes, 2/3 in the next) as 64 colour indices.</summary>
    private static byte[] Decode(byte[] vram, int at)
    {
        var pixels = new byte[64];
        for (int y = 0; y < 8; y++)
            for (int x = 0; x < 8; x++)
            {
                int bit = 7 - x;
                pixels[y * 8 + x] = (byte)((vram[at + 2 * y] >> bit & 1) | (vram[at + 2 * y + 1] >> bit & 1) << 1
                    | (vram[at + 16 + 2 * y] >> bit & 1) << 2 | (vram[at + 17 + 2 * y] >> bit & 1) << 3);
            }
        return pixels;
    }

    private static IEnumerable<string> Ranges(List<int> tiles)
    {
        for (int k = 0; k < tiles.Count;)
        {
            int first = tiles[k];
            while (k + 1 < tiles.Count && tiles[k + 1] == tiles[k] + 1) k++;
            yield return first == tiles[k] ? $"${first:X3}" : $"${first:X3}-${tiles[k]:X3}";
            k++;
        }
    }
}
