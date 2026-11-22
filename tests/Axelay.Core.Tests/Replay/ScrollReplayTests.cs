using Axelay.Assets.Pack;
using Axelay.Core.Stage;

namespace Axelay.Core.Tests.Replay;

/// <summary>
/// Stage 1 scrolling replayed against the headless capture captures/scroll-20261011 (tools/mesen/log-scroll.lua, M2
/// research): StageScroll and ScriptReader, fed from the base pack, step as often as the game's step counter $0036 advanced,
/// and must reproduce the positions, accumulators, speeds and per-line tables. Skips without the capture.
/// </summary>
public class ScrollReplayTests
{
    private const string CaptureFile = "captures/scroll-20261011/scroll-20261011-205332.csv";

    /// <summary>First frame with a logic step after the save-state load (the stage load runs until then).</summary>
    private const int FirstStepFrame = 59;

    private sealed record Row(int Frame, int Steps, ushort[] Words);

    private static string RepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "Axelay.slnx"))) return dir.FullName;
        throw new InvalidOperationException("repository root not found");
    }

    private static (StageScroll Scroll, ScriptReader Reader, ScrollFile Data) NewStage(string root)
    {
        var pack = Pack.Load(ShipCapture.BasePackRoot());
        var stage = pack.Stage("stage1");
        var data = pack.Scroll("stage1", stage)!;
        var setup = new ScrollSetup(data.Layers[0].StartSpeed, data.Layers[0].SpeedAfterTrigger, data.Layers[1].SpeedAfterTrigger,
            data.TriggerDistance, data.Ramps.Select(r => new SpeedRamp(r.Target, r.Step)).ToList(), data.Brightness, data.FadeStepsPerLevel);
        var records = pack.ReadJson<ScriptFile>($"stages/stage1/{stage.Script}").Records
            .Select(r => new ScriptRecord(r.Position, r.LevelFlags, r.Kind == "command", r.Type, r.Argument)).ToList();
        return (new StageScroll(setup), new ScriptReader(records), data);
    }

    [SkippableFact]
    public void Stage1ScrollFollowsTheCapture()
    {
        var root = RepoRoot();
        var path = Path.Combine(root, CaptureFile);
        Skip.IfNot(File.Exists(path), $"capture not found: {CaptureFile}");
        var lines = File.ReadAllLines(path).Skip(1).Select(l => l.Split(',')).ToList();
        var rows = lines.Where(r => r[0] == "s")
            .Select(r => new Row(int.Parse(r[1]), Convert.ToInt32(r[2], 16), r[7].Split(' ').Select(w => Convert.ToUInt16(w, 16)).ToArray()))
            .ToDictionary(r => r.Frame);
        var tables = lines.Where(r => r[0] == "t").ToDictionary(r => int.Parse(r[1]), r => (Convert.FromHexString(r[2]), Convert.FromHexString(r[3])));

        var (scroll, reader, data) = NewStage(root);
        ushort W(Row r, int address) => r.Words[(address - 0x800) / 2];
        var failures = new List<string>();
        int compared = 0, tablesCompared = 0, midStep = 0;
        var brightness = new List<int>();
        int last = rows.Keys.Max();
        for (int f = FirstStepFrame; f < last; f++)
        {
            var row = rows[f];
            int steps = (ushort)(row.Steps - rows[f - 1].Steps);
            for (int i = 0; i < steps; i++) { scroll.Step(); reader.Step(scroll); }
            // brightness ($1E00) from captures/scroll-20261011/haze (same save state, same start): 0 until frame 96, 1 at 97,
            // one more every 8 frames, 11 from frame 177
            if (f == 96 || f == 97 || f == 176 || f == 177)
                brightness.Add(scroll.Brightness);

            // In slowdown the game's step spans two video frames; a sample taken right after the counter advanced may catch
            // the step half done. Compare only samples where the step is known to be complete.
            bool nextAdvances = (ushort)(rows[f + 1].Steps - row.Steps) != 0;
            if (steps != 0 && !nextAdvances) { midStep++; continue; }

            compared++;
            var expect = (W(row, 0x80C), W(row, 0x80E), W(row, 0x810), W(row, 0x816),
                (uint)(W(row, 0x812) | W(row, 0x814) << 16), (uint)(W(row, 0x818) | W(row, 0x81A) << 16));
            var got = (scroll.Bg1.StagePosition, scroll.Bg2.StagePosition, scroll.Bg1.Speed, scroll.Bg2.Speed, scroll.Bg1.Accumulator, scroll.Bg2.Accumulator);
            if (expect != got && failures.Count < 10) failures.Add($"frame {f}: original {expect}, port {got}");
            if (expect != got) continue;

            if (scroll.TablesBuilt && tables.TryGetValue(f, out var t))
            {
                tablesCompared++;
                for (int layer = 0; layer < 2; layer++)
                {
                    var bytes = layer == 0 ? t.Item1 : t.Item2;
                    var l = layer == 0 ? scroll.Bg1 : scroll.Bg2;
                    for (int line = data.SkyLines; line < 224; line++)
                    {
                        int o = line < 128 ? 4 + 2 * (line - 32) : 0xC5 + 2 * (line - 128);
                        int original = bytes[o] | bytes[o + 1] << 8;
                        int port = StageScroll.VerticalScroll(data.Layers[layer].Curve, data.SkyLines, data.SkyScroll, l.TablePosition, line);
                        if (original != port) { if (failures.Count < 10) failures.Add($"frame {f} BG{layer + 1} line {line}: table {original}, port {port}"); break; }
                    }
                }
            }
        }
        Assert.True(failures.Count == 0, $"{failures.Count}+ mismatches ({compared} frames compared, {midStep} mid-step samples skipped):\n" + string.Join("\n", failures));
        Assert.True(compared > 3000, $"only {compared} frames compared");
        Assert.True(tablesCompared > 40, $"only {tablesCompared} table copies compared");
        Assert.Equal([0, 1, 10, 11], brightness);
    }
}
