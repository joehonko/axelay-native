using Axelay.Core.Player;
using Axelay.Core.Stage;

namespace Axelay.Core.Tests.Replay;

/// <summary>
/// The logic step against captures/ship-* (tools/mesen/log-ship.lua, M3 research): StageRun, fed the pad word each captured
/// step read ($F0), must reproduce the game mode, the pause flag, the game clock, the input word with auto-fire and the
/// palette request on every step.
/// Skips without the capture.
/// </summary>
public class StageRunReplayTests(Xunit.Abstractions.ITestOutputHelper output)
{
    [SkippableTheory]
    [InlineData("ship")]
    [InlineData("stage")]
    [InlineData("easy1")]
    [InlineData("hard1")]
    [InlineData("beyond1")]
    [InlineData("death")]
    [InlineData("continue")]
    public void LogicStepFollowsTheCapture(string which)
    {
        var (loaded, reason) = ReplayCaptures.Get(which);
        Skip.If(loaded == null, reason);
        var capture = loaded!;
        bool stage = which != "ship";
        var replay = new ShipReplay(capture);
        var run = replay.Run;

        var failures = new List<string>();
        int played = 0, paused = 0;
        for (int i = 0; i < capture.Steps.Count; i++)
        {
            var s = capture.Steps[i];
            replay.Step(i);

            var expect = (Mode: s.Word(0x32), Paused: (s.Word(0x4E) & 1) != 0, Clock: s.Word(0xD6), Word: s.Word(0x0E70),
                Held: s.Word(0x0E72), Counter: s.Word(0x0E7C), Palette: s.Word(0xD2));
            var got = (Mode: (ushort)run.Mode, run.Paused, Clock: run.Clock, Word: (ushort)run.Input.Word,
                Held: (ushort)run.Input.Held, Counter: run.Input.AutoFireCounter, Palette: (ushort)run.Script.PaletteRequest);
            if (expect != got && failures.Count < 10) failures.Add($"step {i} (frame {s.Frame}): original {expect}, port {got}");
            // log-stage captures also log the stage position $080C and the centring gate $0358 (the whole stage's script)
            if (s.HasStageRow && (s.Word(0x080C), s.Word(0x0358)) != (run.Scroll.Bg1.StagePosition, (ushort)run.Script.StageRoutine) && failures.Count < 10)
                failures.Add($"step {i} (frame {s.Frame}): position/gate original ${s.Word(0x080C):X4}/{s.Word(0x0358)}, " +
                             $"port ${run.Scroll.Bg1.StagePosition:X4}/{run.Script.StageRoutine}");
            if (run.Mode == StageMode.Play) played++;
            if (run.Paused) paused++;
        }
        // (M7 step 3) the sound requests against captures/pushes-* (the stage capture's sound run), where there is one
        if (replay.Sounds is { } sounds) { output.WriteLine(sounds.Summary()); Assert.True(sounds.Mismatches.Count == 0, sounds.Summary()); }
        Assert.True(failures.Count == 0, $"{failures.Count}+ mismatches over {capture.Steps.Count} steps:\n" + string.Join("\n", failures));
        Assert.True(played > (which == "death" ? 2000 : which == "continue" ? 1500 : 3500), $"only {played} play steps");
        Assert.True(stage || paused > 100, $"only {paused} paused steps");   // the stage capture never pauses
    }
}
