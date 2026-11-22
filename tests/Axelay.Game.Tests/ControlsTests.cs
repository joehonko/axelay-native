using Axelay.Core.Player;
using Microsoft.Xna.Framework.Input;

namespace Axelay.Game.Tests;

public class ControlsTests
{
    private static readonly (Keys Key, Pad Button)[] OldKeys =
    [
        (Keys.Up, Pad.Up), (Keys.Down, Pad.Down), (Keys.Left, Pad.Left), (Keys.Right, Pad.Right),
        (Keys.X, Pad.B), (Keys.Z, Pad.A), (Keys.C, Pad.Y), (Keys.D, Pad.X),
        (Keys.A, Pad.L), (Keys.S, Pad.R), (Keys.Enter, Pad.Start), (Keys.RightShift, Pad.Select),
    ];

    private static readonly (Buttons Button, Pad Expected)[] OldPad =
    [
        (Buttons.A, Pad.B), (Buttons.B, Pad.A), (Buttons.X, Pad.Y), (Buttons.Y, Pad.X),
        (Buttons.LeftShoulder, Pad.L), (Buttons.RightShoulder, Pad.R), (Buttons.Start, Pad.Start), (Buttons.Back, Pad.Select),
    ];

    private static GamePadState PadWith(params Buttons[] b) =>
        new(new GamePadThumbSticks(), new GamePadTriggers(), new GamePadButtons(b.Aggregate((Buttons)0, (x, y) => x | y)), new GamePadDPad());

    [Fact]
    public void DefaultMapReproducesTheOldKeys()
    {
        foreach (var (key, button) in OldKeys)
        {
            Assert.Equal(button, Controls.Read(new KeyboardState(key), default));
            Assert.Equal(button, Controls.Read(new KeyboardState(key), default, ControlMap.Default()));
        }
        Assert.Equal(Pad.None, Controls.Read(new KeyboardState(Keys.Q), default));
    }

    [Fact]
    public void DefaultMapReproducesTheOldGamepad()
    {
        foreach (var (b, expected) in OldPad)
            Assert.Equal(expected, Controls.Read(new KeyboardState(), PadWith(b)));
    }

    [Fact]
    public void OppositeDirectionsAreStillBothSet()
    {
        Assert.Equal(Pad.Left | Pad.Right, Controls.Read(new KeyboardState(Keys.Left, Keys.Right), default));
    }

    [Fact]
    public void CustomMapMovesAKey()
    {
        var map = ControlMap.Default();
        Assert.True(map.Bind(Pad.B, Keys.Space));
        Assert.Equal(Pad.B, Controls.Read(new KeyboardState(Keys.Space), default, map));
        Assert.Equal(Pad.None, Controls.Read(new KeyboardState(Keys.X), default, map));   // X is no longer fire (swap: it goes to nobody)
    }

    [Fact]
    public void KeyOnASecondButtonSwaps()
    {
        var map = ControlMap.Default();
        map.Bind(Pad.B, Keys.Z);   // Z was A's key; A takes B's old key X
        Assert.Equal(Keys.Z, map.KeyFor(Pad.B));
        Assert.Equal(Keys.X, map.KeyFor(Pad.A));
    }

    [Fact]
    public void HostKeysCannotBeBound()
    {
        var map = ControlMap.Default();
        foreach (var k in new[] { Keys.Escape, Keys.P, Keys.F5, Keys.F3, Keys.None })
            Assert.False(map.Bind(Pad.B, k));
        Assert.True(map.IsDefault);
    }

    [Fact]
    public void CustomGamepadMap()
    {
        var map = ControlMap.Default();
        Assert.True(map.Bind(Pad.B, Buttons.RightTrigger));
        Assert.False(map.Bind(Pad.Up, Buttons.A));   // directions stay on the D-pad
        Assert.Equal(Pad.B, Controls.Read(new KeyboardState(), PadWith(Buttons.RightTrigger), map));
        Assert.Equal(Pad.None, Controls.Read(new KeyboardState(), PadWith(Buttons.A), map));
    }

    [Fact]
    public void SettingsRoundTripAndDefaultsStayEmpty()
    {
        Assert.Empty(ControlMap.Default().ToSettings(new Settings()).KeyMap);
        var map = ControlMap.Default();
        map.Bind(Pad.Start, Keys.Space);
        map.Bind(Pad.R, Buttons.RightTrigger);
        var saved = map.ToSettings(new Settings());
        var again = ControlMap.FromSettings(saved);
        Assert.Equal(Keys.Space, again.KeyFor(Pad.Start));
        Assert.Equal(Buttons.RightTrigger, again.PadButtonFor(Pad.R));
        Assert.Equal(Keys.X, again.KeyFor(Pad.B));
    }

    [Fact]
    public void BrokenSettingsFallBackToDefaults()
    {
        var s = new Settings { KeyMap = new() { ["B"] = "Nonsense", ["A"] = "Escape", ["Q"] = "X" }, PadMap = new() { ["B"] = "99999" } };
        Assert.True(ControlMap.FromSettings(s).IsDefault);
    }
}
