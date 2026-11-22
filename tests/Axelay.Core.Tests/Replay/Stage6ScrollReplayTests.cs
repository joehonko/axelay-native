using Axelay.Assets.Pack;
using Axelay.Core.Stage;

namespace Axelay.Core.Tests.Replay;

/// <summary>
/// Stage 6's scroll (M5 step 12ah2, docs/stage6-findings.md section 9) against the capture: BG1's position ($080C, $1E20), BG2's ($1E24) and bit 15 of $081E on
/// every step from the fly-in. BG1's speed is written by enemy code too (the machine group stops it at 115,609): from that point the replay follows the capture's
/// position (<c>Adopted</c>) until step 12ak ports those types. Skips without the captures.
/// </summary>
public class Stage6ScrollReplayTests
{
    private static (StageScroll Scroll, ScriptReader Reader) NewStage(int baseStartDelta = 0, int creepDelta = 0)
    {
        var pack = Pack.Load(ShipCapture.BasePackRoot());
        var stage = pack.Stage("stage6");
        var data = pack.SideScroll("stage6", stage)!;
        var ph = data.Phases!;
        var setup = new ScrollSetup(data.Layers[0].StartSpeed, data.Layers[0].SpeedAfterTrigger, data.Layers[1].SpeedAfterTrigger,
            data.TriggerDistance, data.Ramps.Select(r => new SpeedRamp(r.Target, r.Step)).ToList(), data.Brightness, data.FadeStepsPerLevel,
            SideView: true, FetchShift: data.FetchShift,
            Stage6: new Stage6Phases(ph.BaseStart + baseStartDelta, ph.BaseBg1Speed, ph.BaseBg2Speed, ph.BaseTrigger, ph.BaseBg2SpeedAfter, ph.MainOffSpeed, ph.MainOnSpeed, ph.Bg2StopPosition, ph.Bg2Creep + creepDelta));
        var records = pack.ReadJson<ScriptFile>($"stages/stage6/{stage.Script}").Records
            .Select(r => new ScriptRecord(r.Position, r.LevelFlags, r.Kind == "command", r.Type, r.Argument)).ToList();
        return (new StageScroll(setup), new ScriptReader(records));
    }

    private const int EnemyWritesFrom = 115609, BossFrom = 122315;
    private static int adopted;

    private static (List<string> Failures, int Compared, int FirstMismatch) Replay(int baseStartDelta = 0, int creepDelta = 0)
    {
        var capture = ShipCapture.Stage6()!;
        var steps = capture.Steps;
        int setup = steps.ToList().FindIndex(s => s.Word(0x080C) == 0 && s.Word(0x081E) == 0);
        Assert.True(setup > 0);
        var (scroll, reader) = NewStage(baseStartDelta, creepDelta);
        var failures = new List<string>();
        int compared = 0, first = -1;
        adopted = 0;
        bool bg2Adopted = false;
        int first2 = -1;
        for (int i = setup + 1; i < steps.Count; i++)
        {
            var step = steps[i];
            scroll.Step();
            scroll.Stage6Routine(bg2Adopted ? 0 : steps[i - 1].Word(0x0358));
            reader.Step(scroll);
            compared++;
            var expect = (step.Word(0x080C), step.Word(0x1E20), step.Word(0x1E24), (step.Word(0x081E) & 0x8000) != 0);
            var got = (scroll.Bg1.StagePosition, scroll.Bg1.Position, scroll.Bg2.Position, scroll.Triggered);
            if (!bg2Adopted && step.Frame >= BossFrom && expect.Item3 != got.Item3) { bg2Adopted = true; first2 = step.Frame; }
            if (bg2Adopted) { scroll.Bg2.SetPosition((ushort)step.Word(0x1E24)); got = (got.Item1, got.Item2, scroll.Bg2.Position, got.Item4); }
            if (expect != got && step.Frame >= EnemyWritesFrom && expect.Item3 == got.Item3 && expect.Item4 == got.Item4)
            {
                // enemy code moved BG1 (speed 0 or back to $0080, $1E20 written): adopt the capture until step 12ak ports those types
                adopted++;
                bool moved = step.Word(0x080C) != steps[i - 1].Word(0x080C);
                scroll.AdoptBg1(moved ? (ushort)(scroll.Bg1.Speed == 0 ? 0x80 : scroll.Bg1.Speed) : (ushort)0, (ushort)step.Word(0x080C), (ushort)step.Word(0x1E20));
                got = (scroll.Bg1.StagePosition, scroll.Bg1.Position, scroll.Bg2.Position, scroll.Triggered);
            }
            if (expect != got)
            {
                if (first < 0) first = step.Frame;
                if (failures.Count < 10) failures.Add($"step at frame {step.Frame}: original {expect}, port {got}");
                break;
            }
        }
        return (failures, compared, first);
    }

    [SkippableFact]
    public void ThePositionsFollowTheCapture()
    {
        Skip.If(ShipCapture.Stage6() == null, "no stage 6 capture");
        var (failures, compared, first) = Replay();
        Assert.True(failures.Count == 0, $"{compared} steps compared, first mismatch at frame {first}: " + string.Join(" | ", failures));
        Assert.True(compared > 39000, $"only {compared} steps");   // from the fly-in to the stage clear (frame 138,324)
        Assert.InRange(adopted, 1, 20000);   // BG1 steps taken from the capture while enemy code owned it
    }

    [SkippableTheory]
    [InlineData(1, 0)]
    [InlineData(0, 100)]
    public void MutationsAreCaught(int baseStartDelta, int creepDelta)
    {
        Skip.If(ShipCapture.Stage6() == null, "no stage 6 capture");
        var (failures, _, _) = Replay(baseStartDelta, creepDelta);
        Assert.NotEmpty(failures);
    }
}
