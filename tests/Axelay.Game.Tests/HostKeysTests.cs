using Axelay.Assets.Pack;
using Axelay.Core.Player;
using Axelay.Core.Sound;
using Axelay.Core.Stage;
using Microsoft.Xna.Framework.Input;

namespace Axelay.Game.Tests;

/// <summary>M9 step 7: Enter is only Start; the developer keys work only with --dev.</summary>
public class HostKeysTests
{
    private static readonly KeyboardState None = new();

    [Fact]
    public void EnterIsTheGamesStart()
    {
        var enter = new KeyboardState(Keys.Enter);
        Assert.Equal(Pad.Start, Controls.Read(HostKeys.GameKeys(enter), default, ControlMap.Default()));
        Assert.DoesNotContain(Keys.Enter, HostKeys.DevKeys);
    }

    [Fact]
    public void AltEnterIsNotStart()
    {
        var altEnter = new KeyboardState(Keys.LeftAlt, Keys.Enter);
        Assert.Equal(Pad.None, Controls.Read(HostKeys.GameKeys(altEnter), default, ControlMap.Default()));
        Assert.True(HostKeys.Pressed(Keys.Enter, altEnter, None, dev: false));   // the host's fullscreen key
    }

    // M14: Alt let go before Enter after Alt+Enter must not press Start
    [Fact]
    public void EnterHeldAfterAltEnterIsNotStart()
    {
        var altEnter = new KeyboardState(Keys.LeftAlt, Keys.Enter);
        var enter = new KeyboardState(Keys.Enter);
        bool hold = HostKeys.HoldEnter(false, altEnter: true, altEnter);
        hold = HostKeys.HoldEnter(hold, altEnter: false, enter);   // Alt released, Enter still down
        Assert.True(hold);
        Assert.Equal(Pad.None, Controls.Read(HostKeys.GameKeys(enter, hold), default, ControlMap.Default()));
        hold = HostKeys.HoldEnter(hold, altEnter: false, None);    // Enter released: Start works again
        Assert.False(hold);
        Assert.Equal(Pad.Start, Controls.Read(HostKeys.GameKeys(enter, hold), default, ControlMap.Default()));
    }

    // M14: the host keys F1 (menu), F6 (game mode) and F7 (filter) cannot be put on a game button
    [Theory]
    [InlineData(Keys.F1)]
    [InlineData(Keys.F6)]
    [InlineData(Keys.F7)]
    [InlineData(Keys.OemPlus)]    // + and -, on the main keys and the number pad: the window scale
    [InlineData(Keys.OemMinus)]
    [InlineData(Keys.Add)]
    [InlineData(Keys.Subtract)]
    public void HostFunctionKeysCannotBeBound(Keys key)
    {
        var map = ControlMap.Default();
        Assert.False(map.Bind(Pad.B, key));
        var fromFile = ControlMap.FromSettings(new Settings { KeyMap = new() { ["B"] = key.ToString() } });
        Assert.Equal(ControlMap.Default().KeyFor(Pad.B), fromFile.KeyFor(Pad.B));
    }

    [Theory]
    [InlineData(Keys.P)]
    [InlineData(Keys.N)]
    [InlineData(Keys.F5)]
    [InlineData(Keys.F2)]
    [InlineData(Keys.F12)]
    public void DevKeysWorkOnlyWithDev(Keys key)
    {
        var down = new KeyboardState(key);
        Assert.False(HostKeys.Pressed(key, down, None, dev: false));
        Assert.True(HostKeys.Pressed(key, down, None, dev: true));
        Assert.False(HostKeys.Pressed(key, down, down, dev: true));   // held, not a new press
        Assert.Equal(Pad.None, Controls.Read(HostKeys.GameKeys(down), default, ControlMap.Default()));   // never a game button
    }

    [Theory]
    [InlineData(Keys.Escape)]
    [InlineData(Keys.F1)]
    [InlineData(Keys.F3)]
    [InlineData(Keys.F7)]
    [InlineData(Keys.F11)]
    public void OtherHostKeysWorkWithoutDev(Keys key) =>
        Assert.True(HostKeys.Pressed(key, new KeyboardState(key), None, dev: false));

    // The original pushes $70 on pause and $71 on unpause ($00:A2C4, $00:A2D2): the driver's cue, and the music holds meanwhile
    [SkippableFact]
    public void PauseAndUnpauseSendTheDriversPauseCommands()
    {
        string? folder = null;
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null && folder == null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, "assets", "base", "manifest.json"))) folder = Path.Combine(d.FullName, "assets", "base");
        Skip.If(folder == null, "base pack not found: assets/base");
        var s = new StageSession(Pack.Load(folder!), "stage2", powerOn: true);
        s.Flow.StartAtPlay(1);
        for (int i = 0; i < 600; i++) s.Step();
        s.TakeSoundEvents();
        bool Pushed(int c) => s.TakeSoundEvents().Any(e => e.Kind == SoundEventKind.Push && e.Value == c);

        s.Step(Pad.Start);
        Assert.True(s.Run.Paused);
        Assert.True(Pushed(StageRun.PauseSound));
        s.Step(); s.Step();
        Assert.False(Pushed(StageRun.PauseSound));   // once, not every paused step
        s.Step(Pad.Start);
        Assert.False(s.Run.Paused);
        Assert.True(Pushed(StageRun.UnpauseSound));
    }
}
