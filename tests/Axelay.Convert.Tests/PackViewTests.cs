using Axelay.Assets.Pack;
using Axelay.PackView;
using Axelay.RomTools;

namespace Axelay.Convert.Tests;

/// <summary>Step 9: the pack, read without RomTools, reproduces the stage 1 snapshot's tilemaps, and the viewer draws it.</summary>
public sealed class PackViewTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "axelay-view-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    /// <summary>Every aligned 4-row block row (32 columns) of the snapshot's BG1/BG2 tilemaps, looked up among the pack's map
    /// rows. The counts are the measured result (2026-10-11): the misses fit the research (9 of 256 BG1 blocks of this
    /// snapshot are no table entry: rows caught while being rewritten, stage-data-findings section 2).</summary>
    [SkippableFact]
    public void SnapshotTilemapsAreFoundInThePack()
    {
        BasePackConverter.Convert(TestFiles.Rom(), _dir);
        var vram = File.ReadAllBytes(TestFiles.Capture(TestFiles.SnapshotPrefix + "-vram.bin"));
        var pack = Pack.Load(_dir);
        var stage = pack.Stage("stage1");
        var results = new List<(int, int)>();
        foreach (var (layer, baseWord, width) in new[] { (stage.Layers[0], 0x0000, 64), (stage.Layers[1], 0x1000, 32) })
        {
            var grid = pack.Layer("stage1", layer);
            var known = new HashSet<string>();
            for (int r = 0; r < grid.RowCount; r++)
                for (int half = 0; half < grid.WidthInMetatiles / 8; half++)
                    known.Add(string.Join(",", Enumerable.Range(0, 32 * 4).Select(i => grid.EntryAt(half * 32 + i % 32, r * 4 + i / 32))));
            int matched = 0, total = 0;
            for (int by = 0; by < 64; by += 4)
                for (int half = 0; half < width / 32; half++)
                {
                    var key = Enumerable.Range(0, 32 * 4).Select(i =>
                    {
                        int x = half * 32 + i % 32, y = by + i / 32, screen = x / 32 + (y / 32) * (width / 32);
                        int a = (baseWord + screen * 1024 + (y % 32) * 32 + x % 32) * 2;
                        return vram[a] | vram[a + 1] << 8;
                    }).ToList();
                    if (key.All(v => v == key[0])) continue;
                    total++;
                    if (known.Contains(string.Join(",", key))) matched++;
                }
            results.Add((matched, total));
        }
        Assert.Equal([(28, 30), (15, 16)], results);
    }

    [SkippableFact]
    public void ViewerDrawsThePack()
    {
        BasePackConverter.Convert(TestFiles.Rom(), _dir);
        var pack = Pack.Load(_dir);
        var stage = pack.Stage("stage1");
        var bg1 = Previews.Layer(pack, "stage1", stage.Layers[0]);
        Assert.Equal((512, 304 * 32), (bg1.Width, bg1.Height));
        var frames = Previews.Frames(pack);
        Assert.True(frames.Width > 0);
        Assert.DoesNotContain(typeof(Previews).Assembly.GetReferencedAssemblies(), a => a.Name == "Axelay.RomTools");
    }

    /// <summary>M5 step 2: a PackView screen of stage 2 against the screenshot at frame 18,000 (open space: BG2's colony, the
    /// stars), at the capture's scroll (BG1 map x = h-scroll - 385, BG2 = half of it; tools/analysis/stage2-shots.cs). Pixels
    /// compared after Mesen's brightness (5-bit value x 11 / 15, rounded down); the rest are the HUD, sprites and stars that
    /// scroll per line in the original. Measured 2026-10-25: 95.5 %.</summary>
    [SkippableFact]
    public void Stage2ScreenMatchesTheScreenshot()
    {
        BasePackConverter.Convert(TestFiles.Rom(), _dir);
        var shot = Axelay.Assets.Png.PngCodec.Load(TestFiles.Capture("stage2-20261025/shot-18000.png"));
        var screen = Previews.Screen(Pack.Load(_dir), "stage2", 113, 0, 57, 0);
        Assert.Equal((256, 224), (screen.Width, screen.Height));
        static int Dim(int c8) { int v = (c8 >> 3) * 11 / 15; return v << 3 | v >> 2; }
        int same = 0;
        for (int y = 0; y < 224; y++)
            for (int x = 0; x < 256; x++)
            {
                int a = screen.ColorAt(x, y), b = shot.ColorAt(x, y);
                if (Enumerable.Range(0, 3).All(k => Math.Abs(Dim(a >> 8 * k & 255) - (b >> 8 * k & 255)) <= 2)) same++;
            }
        Assert.True(same >= 0.95 * 256 * 224, $"{same} of {256 * 224} pixels match");
    }
}
