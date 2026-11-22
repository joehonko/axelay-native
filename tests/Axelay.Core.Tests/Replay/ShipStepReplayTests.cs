using Axelay.Core.Player;
using Axelay.Core.Stage;

namespace Axelay.Core.Tests.Replay;

/// <summary>
/// The ship and the horizontal scroll against captures/ship-* (tools/mesen/log-ship.lua): every logic step, the ship record
/// ($1000-$1011, $1016), recoil and blink timers, tilt, frame ($60), glow ($1014), lost slot ($0364), weapon slots, lives,
/// the scroll accumulator ($58-$5B), $1E20/$1E24/$0602, and the BG1/BG2 horizontal scroll registers two frames later.
/// Stand-ins for code that comes in M4: the hit byte and the knock-back velocity are copied from the capture on the step the
/// enemy collision set them, and the other stand-ins of <see cref="ShipReplay"/>; lives are held at 3 as the capture script does. Not compared: +12/+14 (weapon code, step 5).
/// Skips without the capture.
/// </summary>
public class ShipStepReplayTests(Xunit.Abstractions.ITestOutputHelper output)
{
    [SkippableTheory]
    [InlineData("ship")]
    [InlineData("stage")]
    [InlineData("easy1")]
    [InlineData("hard1")]
    [InlineData("beyond1")]
    [InlineData("death")]
    [InlineData("continue")]
    public void ShipFollowsTheCapture(string which)
    {
        var (loaded, reason) = ReplayCaptures.Get(which);
        Skip.If(loaded == null, reason);
        var capture = loaded!;
        bool stage = which != "ship";
        var replay = new ShipReplay(capture);
        var run = replay.Run;
        var ship = run.Ship;
        int earlyBg1 = 0;
        (int Register, bool Boss, string Failure)? pendingBg1 = null;

        var failures = new List<string>();
        int registers = 0;
        var seen = new HashSet<string>();
        for (int i = 0; i < capture.Steps.Count; i++)
        {
            var s = capture.Steps[i];
            replay.Step(i);

            string slots = string.Join(" ", Enumerable.Range(0, 5).Select(k => s.Word(0x0330 + 2 * k).ToString("X2")));
            var expect = (Rec: $"{s.Byte(0x1000):X2} {s.Byte(0x1002):X2} {s.Byte(0x1005):X2} {s.Word(0x1006):X4} {s.Word(0x1008):X4} " +
                               $"{s.Word(0x100A):X4} {s.Word(0x100C):X4} {s.Word(0x100E):X4} {s.Byte(0x1010):X2} {s.Byte(0x1011):X2} {s.Word(0x1016):X4}",
                Timers: $"{s.Word(0x0322):X4} {s.Word(0x0324):X4} {s.Word(0x032A):X4} {s.Word(0x60):X4} {s.Word(0x1014):X4} {s.Word(0x0364):X4} {s.Word(0x0328):X4} {s.Word(0x0326) & 2:X1}",
                Slots: slots, Lives: stage && capture.HoldsLives ? 0 : s.Word(0x5E),   // log-stage holds lives (unless AXELAY_LIVES=free) with a write that can land inside a two-frame step
                Scroll: $"{s.Word(0x58) | (uint)s.Word(0x5A) << 16:X8} {s.Word(0x1E20):X4} {s.Word(0x1E24):X4} {s.Word(0x0602):X4}");
            var got = (Rec: $"{ship.Type:X2} {(byte)ship.State:X2} {ship.Hit:X2} {ship.X:X4} {ship.Y:X4} " +
                            $"{ship.Vx:X4} {ship.Vy:X4} {ship.Slot:X4} {ship.ExplosionStep:X2} {ship.ExplosionRound:X2} {ship.Anim:X4}",
                Timers: $"{ship.RecoilTimer:X4} {ship.BlinkTimer:X4} {ship.Tilt:X4} {ship.Frame:X4} {ship.Glow:X4} {ship.LostSlot:X4} {ship.StageEnd:X4} {(ship.StageCleared ? 2 : 0):X1}",
                Slots: string.Join(" ", Enumerable.Range(0, 5).Select(k => run.Weapons.Slots[k].ToString("X2"))), Lives: stage && capture.HoldsLives ? (ushort)0 : ship.Lives,
                Scroll: $"{run.HScroll.Accumulator:X8} {run.HScroll.Pixels:X4} {run.HScroll.Half:X4} {run.HScroll.Quarter:X4}");
            if (expect != got && failures.Count < 12) failures.Add($"step {i} (frame {s.Frame}):\n  original {expect}\n  port     {got}");
            seen.Add($"{ship.State}/{ship.RecoilTimer != 0}");

            // the picture after this step shows its scroll values two video frames later (ship-findings.md section 5)
            var (bg1Now, _) = run.HorizontalScrolls;
            // during the mid-boss (requests $13/$14) BG1 shows $0602, on some frames already the next step's: the split-line
            // interrupt that writes it races the next step's boss code (Hypothesis; a display detail, M4 7d). Decided a step later.
            if (pendingBg1 is { } p)
            {
                if (p.Boss && p.Register == (bg1Now & 0x3FF)) earlyBg1++;
                else if (failures.Count < 12) failures.Add(p.Failure);
                pendingBg1 = null;
            }
            if (capture.Frames.TryGetValue(s.Frame + 2, out var f))
            {
                registers++;
                var (bg1, bg2) = run.HorizontalScrolls;
                if ((bg2 & 0x3FF) != f.Bg2HScroll && failures.Count < 12)
                    failures.Add($"step {i} (frame {s.Frame}): registers at frame {f.Frame} BG2 {f.Bg2HScroll}, port {bg2 & 0x3FF}");
                if ((bg1 & 0x3FF) != f.Bg1HScroll)
                    pendingBg1 = (f.Bg1HScroll, run.Script.PaletteRequest is 0x13 or 0x14,
                        $"step {i} (frame {s.Frame}): registers at frame {f.Frame} BG1 {f.Bg1HScroll}, port {bg1 & 0x3FF}");
            }

        }
        Assert.True(failures.Count == 0, $"{failures.Count}+ mismatches over {capture.Steps.Count} steps:\n" + string.Join("\n", failures));
        Assert.True(registers > (which == "death" ? 2000 : which == "continue" ? 1500 : 3700), $"only {registers} register frames");
        output.WriteLine($"BG1 a step early (mid-boss) on {earlyBg1} of {registers} register frames");
        Assert.True(replay.ShipHits >= (which is "death" or "continue" ? 3 : 8), $"only {replay.ShipHits} hits");
        Assert.True(seen.SetEquals(["Entering/False", "Flying/False", "Flying/True", "Destroyed/False"]) || stage && seen.Contains("Destroyed/False"),
            string.Join(", ", seen));
    }
}
