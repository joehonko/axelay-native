namespace Axelay.RomTools.Tests;

/// <summary>
/// The stage 1 layers decoded from the ROM against the 46 tilemap copies of the headless capture captures/mappos-20261011
/// (tools/mesen/log-map-position.lua). Every non-flat aligned block row of a copy (8 metatiles = 32 columns) is looked up
/// among the layer's rows. The counts are the research result (docs/stage-data-findings.md section 6): the misses are rows
/// caught mid-update and a few BG1 rows near the boss.
/// </summary>
public class StageMapsTests
{
    private const string Dir = "mappos-20261011";
    private const string Stamp = "20261011-154041";

    [Theory]
    [InlineData(0x00CC, 0xCC, false, false)]
    [InlineData(0x80CC, 0xCC, true, false)]
    [InlineData(0x40CC, 0xCC, false, true)]
    [InlineData(0xF9FF, 0x1FF, true, true)]   // bits 11-13 are not part of the number
    public void CellFieldsAreDecoded(int word, int metatile, bool mirror, bool flip)
    {
        var cell = new MapCell((ushort)word);
        Assert.Equal(metatile, cell.Metatile);
        Assert.Equal(mirror, cell.MirrorX);
        Assert.Equal(flip, cell.FlipY);
    }

    [Fact]
    public void MirrorAndFlipTurnTheBlockAndToggleTheEntryFlips()
    {
        var wram = new byte[0x10000];
        for (int i = 0; i < 16; i++) { wram[0x1000 + i * 2] = (byte)i; }   // metatile 0 at $1000: entries 0..15
        var layer = new StageLayer { Name = "t", WidthInMetatiles = 1, TableStart = 0x1000, Rows = [[new MapCell(0)]], Wram = wram };
        var mirrored = layer.Expand(new MapCell(0x8000));
        Assert.Equal(3, mirrored[0].Tile);
        Assert.True(mirrored[0].FlipX);
        var flipped = layer.Expand(new MapCell(0x4000));
        Assert.Equal(12, flipped[0].Tile);
        Assert.True(flipped[0].FlipY);
        var both = layer.Expand(new MapCell(0xC000));
        Assert.Equal(15, both[0].Tile);
        Assert.True(both[0].FlipX && both[0].FlipY);
    }

    [SkippableFact]
    public void Bg1MatchesTheCapturedTilemaps() => Assert.Equal((827, 904), Match(isBg1: true));

    [SkippableFact]
    public void Bg2MatchesTheCapturedTilemaps() => Assert.Equal((674, 680), Match(isBg1: false));

    private static (int Matched, int Total) Match(bool isBg1)
    {
        var rom = TestFiles.Rom();
        var dir = TestFiles.Capture(Dir);
        var (bg1, bg2) = StageMaps.Stage1(Stage1Setup.LoadMemory(rom).Wram7E);
        var layer = isBg1 ? bg1 : bg2;
        int baseWord = isBg1 ? 0x0000 : 0x1000, width = isBg1 ? 64 : 32;

        // every (half-)row of the layer as 8 expanded metatiles, for lookup
        var known = new HashSet<string>();
        foreach (var row in layer.Rows)
            for (int half = 0; half < row.Length / 8; half++)
                known.Add(string.Join(",", Enumerable.Range(0, 8).SelectMany(c => layer.Expand(row[half * 8 + c]).Select(e => e.Value))));

        int matched = 0, total = 0;
        for (int n = 1; ; n++)
        {
            var path = Path.Combine(dir, $"vram-{Stamp}-{n}.bin");
            if (!File.Exists(path)) break;
            var vram = File.ReadAllBytes(path);
            ushort Entry(int x, int y)
            {
                int screen = x / 32 + (y / 32) * (width / 32);
                int a = (baseWord + screen * 1024 + (y % 32) * 32 + x % 32) * 2;
                return (ushort)(vram[a] | vram[a + 1] << 8);
            }
            for (int by = 0; by < 64; by += 4)
                for (int half = 0; half < width / 32; half++)
                {
                    var blocks = Enumerable.Range(0, 8).Select(c => Enumerable.Range(0, 16).Select(i => Entry(half * 32 + c * 4 + i % 4, by + i / 4)).ToArray()).ToArray();
                    if (blocks.All(b => b.All(v => v == blocks[0][0]))) continue;   // one flat value: ambiguous, not counted
                    total++;
                    if (known.Contains(string.Join(",", blocks.SelectMany(b => b)))) matched++;
                }
        }
        return (matched, total);
    }
}
