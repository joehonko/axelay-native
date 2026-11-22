using Axelay.Assets.Pack;
using Axelay.Core.Stage;

namespace Axelay.Core.Tests.Replay;

/// <summary>
/// The HUD (<see cref="StageHud"/> built into BG3 map rows by the pack's layout, <see cref="HudLayout.Build"/>) against every
/// video-memory dump of the stage capture within <see cref="ReplayCaptures.StageUntilPorted"/>: rows 0-2 of the BG3 map
/// (VRAM word $5800). A dump holds what the queue wrote after the step before its frame (<see cref="DumpLag"/>). Entries of
/// tile 0 are blank whatever their attributes (the stage start writes blanks with and without priority).
/// </summary>
public class HudReplayTests(Xunit.Abstractions.ITestOutputHelper output)
{
    public const int MapByte = 0x5800 * 2, Rows = 3;

    /// <summary>The dump of frame F shows the HUD after the step of frame F - DumpLag.</summary>
    public const int DumpLag = 1;

    public static HudLayout Layout(HudFile hud) => new(hud.Blank,
        [.. hud.Fixed.Select(f => (f.Row, f.Column, f.Entry))],
        new Stage.HudNumber(hud.Score.Row, hud.Score.Column, hud.Score.Digits, hud.Score.DigitBase),
        new Stage.HudNumber(hud.HiScore.Row, hud.HiScore.Column, hud.HiScore.Digits, hud.HiScore.DigitBase),
        (hud.Lives.Row, hud.Lives.Column, hud.Lives.Entry, hud.Lives.Max), (hud.Icons.Row, hud.Icons.Column, hud.Icons.Width),
        [.. hud.Icons.ById.Select(states => (IReadOnlyList<IReadOnlyList<int>>)[.. states.Select(e => (IReadOnlyList<int>)e)])]);

    [SkippableFact]
    public void HudMatchesTheVideoMemory()
    {
        var capture = ReplayCaptures.StageUntilPorted();
        var files = ShipCapture.FindStageFiles();
        Skip.If(capture == null || files == null, "no captures/stage-*");
        var folder = Path.GetDirectoryName(files![0])!;
        var dumps = Directory.GetFiles(folder, "vram-*.bin")
            .Select(f => int.Parse(Path.GetFileNameWithoutExtension(f)[5..])).Where(f => f > capture!.Steps[0].Frame + DumpLag
                && f - DumpLag <= capture.Steps[^1].Frame).Order().ToHashSet();
        Skip.If(dumps.Count == 0, "no video memory dumps within the replay");
        var pack = Pack.Load(ShipCapture.BasePackRoot());
        var layout = Layout(pack.Hud()!);
        var replay = new ShipReplay(capture!);

        var failures = new List<string>();
        int compared = 0;
        var seen = new HashSet<string>();
        var livesChanges = new List<string>();
        for (int i = 0; i < capture!.Steps.Count; i++)
        {
            int livesBefore = replay.Run.Ship.HudLives;
            replay.Step(i);
            if (replay.Run.Ship.HudLives != livesBefore) livesChanges.Add($"{capture.Steps[i].Frame}: {replay.Run.Ship.HudLives}");
            int dumpFrame = capture.Steps[i].Frame + DumpLag;
            if (!dumps.Contains(dumpFrame)) continue;
            var hud = StageHud.From(replay.Run);
            seen.Add($"lives {hud.Lives}, icons {string.Join(" ", hud.Icons)}");
            var map = layout.Build(hud, Rows);
            var vram = File.ReadAllBytes(Path.Combine(folder, $"vram-{dumpFrame}.bin"));
            for (int e = 0; e < map.Length; e++)
            {
                int original = vram[MapByte + 2 * e] | vram[MapByte + 2 * e + 1] << 8;
                bool same = (original & 0x3FF) == 0 && (map[e] & 0x3FF) == 0 || original == map[e];
                if (!same && failures.Count < 20)
                    failures.Add($"dump {dumpFrame} row {e / 32} column {e % 32}: original {original:X4}, port {map[e]:X4} (score {hud.Score:X6}, lives {hud.Lives})");
            }
            compared++;
        }
        output.WriteLine($"{compared} dumps compared; states seen: {string.Join("; ", seen)}");
        output.WriteLine("HUD lives drawn: " + string.Join(", ", livesChanges));
        Assert.True(failures.Count == 0, $"{failures.Count}+ mismatches:\n" + string.Join("\n", failures));
        Assert.True(compared >= 20, $"{compared} dumps compared");
    }

    /// <summary>
    /// Stage 2 (<see cref="ShipCapture.Stage2"/>): the same HUD rows against every dump to the stage clear, at BG3's map ($5800)
    /// until script sub-command $13 moves the HUD into the tilemap at $3800 (<see cref="ArenaSetup.HudMoved"/>, where the port
    /// draws the icons and lives again as $00:DAD3 does), there after. The weapon icons show one step later than on stage 1:
    /// a dump of frame F shows them as the step of frame F - 2 left them (every dump on a blink or selection step disagreed by
    /// that one step; stage2-findings.md section 16).
    /// </summary>
    [SkippableFact]
    public void Stage2HudMatchesTheVideoMemory()
    {
        var capture = ShipCapture.Stage2();
        Skip.If(capture == null, "no captures/stage2-*/stage-6.csv");
        var folder = ShipCapture.Stage2Folder()!;
        var dumps = Directory.GetFiles(folder, "vram-*.bin").Select(f => int.Parse(Path.GetFileNameWithoutExtension(f)[5..])).ToHashSet();
        var pack = Pack.Load(ShipCapture.BasePackRoot());
        var layout = Layout(pack.Hud()!);
        var replay = new ShipReplay(capture!);
        var run = replay.Run;

        var failures = new List<string>();
        var report = new List<string>();
        int compared = 0;
        StageHud? before = null;
        for (int i = capture!.SetupIndex + 1; i < capture!.Steps.Count; i++)
        {
            replay.Step(i);
            int dumpFrame = capture.Steps[i].Frame + DumpLag;
            var now = StageHud.From(run);
            if (dumps.Contains(dumpFrame) && run.Mode == StageMode.Play)
            {
                var map = layout.Build(now with { Icons = before?.Icons ?? now.Icons }, Rows);
                var vram = File.ReadAllBytes(Path.Combine(folder, $"vram-{dumpFrame}.bin"));
                bool moved = run.Picture!.Arena.HasFlag(ArenaSetup.HudMoved);
                int at = moved ? 0x3800 * 2 : MapByte;
                int wrong = 0;
                for (int e = 0; e < map.Length; e++)
                {
                    int original = vram[at + 2 * e] | vram[at + 2 * e + 1] << 8;
                    bool same = (original & 0x3FF) == 0 && (map[e] & 0x3FF) == 0 || original == map[e];
                    if (same) continue;
                    wrong++;
                    if (failures.Count < 20)
                        failures.Add($"dump {dumpFrame} row {e / 32} column {e % 32}: original {original:X4}, port {map[e]:X4}");
                }
                report.Add($"{dumpFrame}{(moved ? " ($3800)" : "")}: {wrong} wrong");
                compared++;
            }
            before = now;
            if (run.Mode == StageMode.StageClear) break;
        }
        output.WriteLine($"{compared} dumps compared: " + string.Join(", ", report));
        Assert.True(failures.Count == 0, $"{failures.Count}+ mismatches:\n" + string.Join("\n", failures));
        Assert.True(compared >= 45, $"{compared} dumps compared");
    }

    /// <summary>Stage 3 (<see cref="ShipCapture.Stage3"/>): the HUD rows against every dump in play to the stage clear (stage3-findings.md
    /// section 15).</summary>
    [SkippableFact]
    public void Stage3HudMatchesTheVideoMemory()
    {
        var capture = ShipCapture.Stage3();
        Skip.If(capture == null, "no captures/stage3-*/stage-16.csv");
        CompareWithDumps(capture!, ShipCapture.Stage3Folder()!, 25);
    }

    /// <summary>Stage 4 (<see cref="ShipCapture.Stage4"/>): the same over every dump in play to the stage clear (stage4-findings.md section 14).</summary>
    [SkippableFact]
    public void Stage4HudMatchesTheVideoMemory()
    {
        var capture = ShipCapture.Stage4();
        Skip.If(capture == null, "no captures/stage4-*/stage-23.csv");
        CompareWithDumps(capture!, ShipCapture.Stage4Folder()!, 25);
    }

    private void CompareWithDumps(ShipCapture capture, string folder, int atLeast)
    {
        var dumps = Directory.GetFiles(folder, "vram-*.bin").Select(f => int.Parse(Path.GetFileNameWithoutExtension(f)[5..])).ToHashSet();
        var pack = Pack.Load(ShipCapture.BasePackRoot());
        var layout = Layout(pack.Hud()!);
        var replay = new ShipReplay(capture);
        var run = replay.Run;

        var failures = new List<string>();
        int compared = 0;
        StageHud? before = null;
        for (int i = capture.SetupIndex + 1; i < capture.Steps.Count; i++)
        {
            replay.Step(i);
            int dumpFrame = capture.Steps[i].Frame + DumpLag;
            var now = StageHud.From(run);
            if (dumps.Contains(dumpFrame) && run.Mode == StageMode.Play)
            {
                var map = layout.Build(now with { Icons = before?.Icons ?? now.Icons }, Rows);   // the icons one step late, as on stage 2
                var vram = File.ReadAllBytes(Path.Combine(folder, $"vram-{dumpFrame}.bin"));
                for (int e = 0; e < map.Length; e++)
                {
                    int original = vram[MapByte + 2 * e] | vram[MapByte + 2 * e + 1] << 8;
                    bool same = (original & 0x3FF) == 0 && (map[e] & 0x3FF) == 0 || original == map[e];
                    if (!same && failures.Count < 20)
                        failures.Add($"dump {dumpFrame} row {e / 32} column {e % 32}: original {original:X4}, port {map[e]:X4}");
                }
                compared++;
            }
            before = now;
            if (run.Mode == StageMode.StageClear) break;
        }
        output.WriteLine($"{compared} dumps compared");
        Assert.True(failures.Count == 0, $"{failures.Count}+ mismatches:\n" + string.Join("\n", failures));
        Assert.True(compared >= atLeast, $"{compared} dumps compared");
    }
}
