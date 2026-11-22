using Axelay.Assets.Pack;
using Axelay.Core.Flow;
using Axelay.Core.Player;
using Axelay.Core.Sound;
using Axelay.Core.Stage;

namespace Axelay.Game.Tests;

/// <summary>New mode's boss rush (M9 step 5, decision 0006): each stage's run is carried ahead to its bosses, the ship unharmed.</summary>
public class BossRushTests
{
    private static string? PackFolder()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
        {
            var p = Path.Combine(d.FullName, "assets", "base");
            if (File.Exists(Path.Combine(p, "manifest.json"))) return p;
        }
        return null;
    }

    private static StageSession? Rush(int stage)
    {
        var folder = PackFolder();
        if (folder == null) return null;
        var s = new StageSession(Pack.Load(folder), "stage1", powerOn: true);
        s.Flow.SelectedMode = GameMode.New;
        s.Flow.StartAtPlay(stage - 1);
        return s;
    }

    private static bool Present(StageRun run, int type) =>
        run.Enemies.PoolA.Slots.Concat(run.Enemies.PoolB.Slots).Any(r => !r.IsFree && r.Kind == type);

    private static void StepUntil(StageSession s, Func<bool> done, int max)
    {
        for (int i = 0; i < max && !done(); i++) s.Step();
    }

    [SkippableTheory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public void TheRushReachesEachStagesFirstBossUnharmed(int stage)
    {
        var s = Rush(stage);
        Skip.If(s == null, "base pack not found: assets/base");   // no pack: nothing to check (the base pack is committed)
        StepUntil(s, () => s.Flow.Rush.FightsReached > 0, 10);
        Assert.Equal(1, s.Flow.Rush.FightsReached);
        Assert.True(Present(s.Run, BossRush.Targets(stage - 1)[0]));
        Assert.Equal(3, s.Run.Ship.Lives);
        Assert.Equal(GameMode.New, s.Flow.PlayMode);
        Assert.NotEqual(0, s.Run.Ship.BlinkTimer);
        Assert.Equal(StageMode.Play, s.Run.Mode);
    }

    [SkippableTheory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(6)]
    public void AfterTheMidBossTheRushGoesOnToTheEndBoss(int stage)
    {
        var s = Rush(stage);
        Skip.If(s == null, "base pack not found: assets/base");
        StepUntil(s, () => s.Flow.Rush.FightsReached > 0, 10);
        var targets = BossRush.Targets(stage - 1);
        // the mid-boss beaten by holding fire (lives held), then the rush fades out and carries the run on
        for (int i = 0; i < 20000 && s.Flow.Rush.FightsReached < 2; i++) { s.Run.Ship.Lives = 3; s.Step(i % 2 == 0 ? Pad.B : Pad.None); }
        Assert.True(s.Flow.Rush.FightsReached == 2, $"skip {s.Flow.Rush.LastSkip} mode {s.Run.Mode} mid present {Present(s.Run, targets[0])} end present {Present(s.Run, targets[1])}");
        Assert.True(Present(s.Run, targets[1]));
        Assert.Equal(3, s.Run.Ship.Lives);
    }

    [SkippableFact]
    public void ClassicModeDoesNotRush()
    {
        var folder = PackFolder();
        Skip.If(folder == null, "base pack not found: assets/base");
        var s = new StageSession(Pack.Load(folder), "stage1", powerOn: true);
        s.Flow.StartAtPlay(1);
        for (int i = 0; i < 200; i++) s.Step();
        Assert.Equal(0, s.Flow.Rush.FightsReached);
        Assert.False(s.Flow.InBossRush);
    }

    [SkippableFact]
    public void TheRushOffersStageFivesWeaponsOnce()
    {
        var folder = PackFolder();
        Skip.If(folder == null, "base pack not found: assets/base");
        var s = new StageSession(Pack.Load(folder), "stage1", powerOn: true);
        s.Flow.SelectedMode = GameMode.New;
        s.Flow.NewGame();
        StepUntil(s, () => s.Flow.Mode == FlowMode.WeaponSelect && s.Flow.Sub == 4, 400);
        Assert.Equal(FlowMode.WeaponSelect, s.Flow.Mode);
        var view = s.Flow.WeaponSelect;
        Assert.Equal(0, view.Stage);                      // STAGE 1 shown
        Assert.Equal(BossRush.OptionsStage, view.PanelStage);   // stage 5's options: no wind laser
    }

    [SkippableFact]
    public void AfterTheSkipTheBossSongPlaysAsTheFadeInRuns()
    {
        var s = Rush(2);
        Skip.If(s == null, "base pack not found: assets/base");
        StepUntil(s, () => s.Flow.Rush.FightsReached > 0, 10);
        Assert.Equal(0, s.Flow.Rush.Brightness);   // dark right after the skip
        var heard = new List<SoundEvent>();
        var caps = new List<int?>();
        for (int i = 0; i < BossRush.StartAt + 5; i++)
        {
            s.Step();
            heard.AddRange(s.Flow.Sound.Events);
            caps.Add(s.Flow.Rush.Brightness);
            Assert.True(s.View().Brightness <= (s.Flow.Rush.Brightness ?? 15));
        }
        Assert.Contains(caps, c => c is > 0 and < 15);   // a fade, not a cut
        Assert.Null(caps[^1]);                         // and then no cap
        var cue = heard.Where(e => e.Kind != SoundEventKind.Push || e.Value is 0x76 or 0x5F or BossRush.MusicFade or 0x57).ToList();
        Assert.Equal([new(SoundEventKind.Push, BossRush.MusicFade),
            new(SoundEventKind.LoadDeferred, 0x813B), new(SoundEventKind.Push, 0x57)], cue);
        Assert.True(heard.Count < 64, $"{heard.Count} sound events after the skip");
    }

    [SkippableFact]
    public void ABeatenEndBossFadesOutAndGoesOnWithoutTheFanfare()
    {
        var s = Rush(2);
        Skip.If(s == null, "base pack not found: assets/base");
        var heard = new List<SoundEvent>();
        int i = 0;
        for (; i < 30000 && s.Flow.InPlay; i++)
        {
            s.Run.Ship.Lives = 3;
            s.Step(i % 2 == 0 ? Pad.B : Pad.None);
            heard.AddRange(s.Flow.Sound.Events);
        }
        Assert.False(s.Flow.InPlay, "the stage 2 boss was not beaten by holding fire");
        Assert.True(s.Flow.Rush.Brightness == 0, $"step {i} flow {s.Flow.Mode} {s.Flow.Sub} stage {s.Flow.Progress.StageIndex} run {s.Run.Mode} fights {s.Flow.Rush.FightsReached}");
        Assert.Equal(0, s.Flow.Rush.Brightness);
        Assert.DoesNotContain(new SoundEvent(SoundEventKind.Push, 0x75), heard);   // the stage clear's fanfare
        StepUntil(s, () => s.Flow.InPlay, 200);
        Assert.Equal(2, s.Flow.Progress.StageIndex);   // straight on to stage 3, no weapon select
        StepUntil(s, () => s.Flow.Rush.FightsReached > 1, 10);
        Assert.Equal(2, s.Flow.Rush.FightsReached);
    }

    [SkippableFact]
    public void AMidBossKeepsTheMusicPlaying()
    {
        var s = Rush(1);
        Skip.If(s == null, "base pack not found: assets/base");
        StepUntil(s, () => s.Flow.Rush.FightsReached > 0, 10);
        var heard = new List<SoundEvent>();
        for (int i = 0; i < BossRush.StartAt + 5; i++)
        {
            s.Step();
            heard.AddRange(s.Flow.Sound.Events);
        }
        Assert.DoesNotContain(heard, e => e.Kind != SoundEventKind.Push || e.Value is 0x76 or 0x5F or BossRush.MusicFade);
    }

    [SkippableFact]
    public void LostWeaponsStayLostIntoTheNextStageAndTheShipIsSafeBetweenFights()
    {
        var s = Rush(2);
        Skip.If(s == null, "base pack not found: assets/base");
        StepUntil(s, () => s.Flow.Rush.FightsReached > 0, 10);
        s.Run.Weapons.Slots.Lose(1);
        bool safeAfterBoss = true;
        for (int i = 0; i < 30000 && s.Flow.InPlay; i++)
        {
            if (!s.Run.Ship.Leaving) s.Run.Ship.HoldBlink();   // the test's ship is not hit before the boss is beaten
            else if (s.Run.Ship.BlinkTimer == 0) safeAfterBoss = false;
            s.Step(i % 2 == 0 ? Pad.B : Pad.None);
        }
        Assert.False(s.Flow.InPlay, "the stage 2 boss was not beaten by holding fire");
        Assert.True(safeAfterBoss);
        StepUntil(s, () => s.Flow.InPlay, 200);
        Assert.Equal(2, s.Flow.Progress.StageIndex);
        Assert.True(s.Run.Weapons.Slots.IsLost(1));
        Assert.False(s.Run.Weapons.Slots.IsLost(0));
        Assert.Equal(2, s.View().Hud!.Icons[1].State & 2);   // the HUD shows it lost
    }
}
