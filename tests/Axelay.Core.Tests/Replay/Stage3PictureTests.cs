using Axelay.Assets.Pack;
using Axelay.Core.Stage;

namespace Axelay.Core.Tests.Replay;

/// <summary>
/// Stage 3's BG1 tilemap in the replay against the capture's video-memory dumps: the map rows, the tiles enemy code cleared and the
/// tiles it wrote (<see cref="StageRun.Bg1Written"/>, <see cref="StageRun.Bg1Cleared"/>), stage3-findings.md section 15.
/// </summary>
public class Stage3PictureTests(Xunit.Abstractions.ITestOutputHelper output)
{
    private static (int Column, int Row) Cell(int word) =>
        ((word & 0x1F) + ((word & 0x400) != 0 ? 32 : 0), (word >> 5 & 0x1F) + ((word & 0x800) != 0 ? 32 : 0));

    [SkippableFact]
    public void Bg1TilemapMatchesTheVideoMemory()
    {
        var capture = ShipCapture.Stage3();
        Skip.If(capture == null, "no captures/stage3-*/stage-16.csv");
        var folder = ShipCapture.Stage3Folder()!;
        var dumps = Directory.GetFiles(folder, "vram-*.bin").Select(f => int.Parse(Path.GetFileNameWithoutExtension(f)[5..])).ToHashSet();
        var pack = Pack.Load(ShipCapture.BasePackRoot());
        var bg1 = pack.Layer("stage3", pack.Stage("stage3").Layers[0]);
        var replay = new ShipReplay(capture!);
        var run = replay.Run;
        int total = 0, compared = 0;
        var report = new List<string>();
        for (int i = capture!.SetupIndex + 1; i < capture.Steps.Count; i++)
        {
            replay.Step(i);
            int dumpFrame = capture.Steps[i].Frame + 2;   // the queue reaches the video memory after the next frame
            if (dumps.Contains(dumpFrame) && run.Mode == StageMode.Play && dumpFrame is >= 48600 and <= 50001)   // the machine
            {
                var vram = File.ReadAllBytes(Path.Combine(folder, $"vram-{dumpFrame}.bin"));
                int wrong = 0;
                var first = new List<string>();
                for (int word = 0x400; word < 0x400 + 24 * 32; word++)   // the machine: rows 0-23 of the right-hand screen
                {
                    int original = vram[2 * word] | vram[2 * word + 1] << 8;
                    var (x, y) = Cell(word);
                    if (run.Ground!.MapTileRow(x, y) is not { } row) continue;   // not fetched in the port (older rows there)
                    int port = bg1.EntryAt(x, row) & 0xFFFF;
                    if (run.Bg1Cleared.TryGetValue((x, row), out var keep)) port &= keep;
                    if (run.Bg1Written.TryGetValue((x, row), out var written)) port = written;
                    if (original == port || (original & 0x3FF) == 0 && (port & 0x3FF) == 0) continue;
                    wrong++;
                    if (first.Count < 3) first.Add($"cell {x},{y} (map row {row}): original {original:X4}, port {port:X4}");
                }
                report.Add($"{dumpFrame}: {wrong} wrong{(wrong > 0 ? " " + string.Join("; ", first) : "")}");
                total += wrong;
                compared++;
            }
            if (Environment.GetEnvironmentVariable("AXELAY_FETCHLOG") != null && dumps.Contains(capture.Steps[i].Frame + 2) && capture.Steps[i].Frame > 47000)
            {
                var v = File.ReadAllBytes(Path.Combine(folder, $"vram-{capture.Steps[i].Frame + 2}.bin"));
                var s = new List<string>();
                for (int slot = 0; slot < 16; slot++)
                {
                    int found = -1;
                    for (int mr = 0; mr + 3 < bg1.HeightInTiles && found < 0; mr += 4)
                    {
                        bool all = true; int nz = 0;
                        for (int c = 0; c < 32 && all; c++)
                        {
                            int w = (slot * 4 < 32 ? 0 : 0x800) + (slot * 4 & 31) * 32 + c;
                            int e = v[2 * w] | v[2 * w + 1] << 8;
                            if ((e & 0x3FF) != 0) nz++;
                            if ((bg1.EntryAt(c, mr) & 0xFFFF) != e && !((e & 0x3FF) == 0 && (bg1.EntryAt(c, mr) & 0x3FF) == 0)) all = false;
                        }
                        if (all && nz > 0) found = mr;
                    }
                    s.Add(found.ToString());
                }
                output.WriteLine($"F{capture.Steps[i].Frame + 2} fetched {run.Scroll.Bg1Fetched} newest(col0) {(run.Scroll.Bg1Fetched - 1) >> 4} pos {run.Scroll.Bg1.Position:X4} stage {run.Scroll.Bg1.StagePosition:X4}: " + string.Join(" ", s));
            }
            if (run.Mode == StageMode.StageClear) break;
        }
        output.WriteLine(string.Join("\n", report));
        Assert.True(compared >= 3, $"{compared} dumps");
        Assert.True(total == 0, $"{total} cells wrong:\n" + string.Join("\n", report));
    }
}
