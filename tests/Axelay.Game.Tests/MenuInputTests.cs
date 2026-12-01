using Axelay.Core.Player;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace Axelay.Game.Tests;

/// <summary>The options menu by pad (M17 step 3): opening with Select and Start, commands from keys and pad, the cursor with Quit's
/// confirmation, and the presses held back from the game after the menu closes.</summary>
public class MenuInputTests
{
    private static GamePadState PadWith(params Buttons[] b) =>
        new(new GamePadThumbSticks(), new GamePadTriggers(), new GamePadButtons(b.Aggregate((Buttons)0, (x, y) => x | y)), new GamePadDPad());

    private static GamePadState DPad(bool up = false, bool down = false, bool left = false, bool right = false)
    {
        static ButtonState S(bool on) => on ? ButtonState.Pressed : ButtonState.Released;
        return new(new GamePadThumbSticks(), new GamePadTriggers(), new GamePadButtons(0), new GamePadDPad(S(up), S(down), S(left), S(right)));
    }

    private static GamePadState Stick(float x, float y) =>
        new(new GamePadThumbSticks(new Vector2(x, y), Vector2.Zero), new GamePadTriggers(), new GamePadButtons(0), new GamePadDPad());

    private static readonly GamePadState None = PadWith();
    private static readonly KeyboardState NoKeys = new();

    private static List<MenuCommand> PadCommands(GamePadState now, GamePadState before) => MenuInput.Commands(NoKeys, NoKeys, now, before);

    [Fact]
    public void SelectAndStartTogetherOpenInEitherOrder()
    {
        Assert.True(MenuInput.Opens(PadWith(Buttons.Back, Buttons.Start), None));
        Assert.True(MenuInput.Opens(PadWith(Buttons.Back, Buttons.Start), PadWith(Buttons.Back)));
        Assert.True(MenuInput.Opens(PadWith(Buttons.Back, Buttons.Start), PadWith(Buttons.Start)));
    }

    [Fact]
    public void StartOrSelectAloneOrHeldOnDoNotOpen()
    {
        Assert.False(MenuInput.Opens(PadWith(Buttons.Start), None));   // Start alone stays the game's pause
        Assert.False(MenuInput.Opens(PadWith(Buttons.Back), None));
        Assert.False(MenuInput.Opens(PadWith(Buttons.Back, Buttons.Start), PadWith(Buttons.Back, Buttons.Start)));   // held: once
        Assert.False(MenuInput.Opens(default, default));   // no pad
    }

    [Fact]
    public void PadButtonsGiveTheMenuCommands()
    {
        Assert.Equal([MenuCommand.Choose], PadCommands(PadWith(Buttons.A), None));
        Assert.Equal([MenuCommand.Back], PadCommands(PadWith(Buttons.B), None));
        Assert.Equal([MenuCommand.Back], PadCommands(PadWith(Buttons.Back), None));
        Assert.Equal([MenuCommand.Back], PadCommands(PadWith(Buttons.Start), None));   // so the opening pair never changes a setting
        Assert.Empty(PadCommands(PadWith(Buttons.A), PadWith(Buttons.A)));   // held, not pressed again
        Assert.Empty(PadCommands(PadWith(Buttons.X, Buttons.Y, Buttons.LeftShoulder), None));
    }

    [Fact]
    public void DPadAndStickMoveOncePerPress()
    {
        Assert.Equal([MenuCommand.Up], PadCommands(DPad(up: true), None));
        Assert.Equal([MenuCommand.Down], PadCommands(DPad(down: true), None));
        Assert.Equal([MenuCommand.Left], PadCommands(DPad(left: true), None));
        Assert.Equal([MenuCommand.Right], PadCommands(DPad(right: true), None));
        Assert.Empty(PadCommands(DPad(down: true), DPad(down: true)));
        Assert.Equal([MenuCommand.Down], PadCommands(Stick(0, -0.9f), Stick(0, -0.2f)));
        Assert.Empty(PadCommands(Stick(0, -0.9f), Stick(0, -0.8f)));
        Assert.Empty(PadCommands(Stick(0.3f, 0), None));   // inside the dead zone
    }

    [Fact]
    public void KeysGiveTheSameCommandsAsBefore()
    {
        List<MenuCommand> Keys(params Keys[] k) => MenuInput.Commands(new KeyboardState(k), NoKeys, default, default);
        Assert.Equal([MenuCommand.Back], Keys(Microsoft.Xna.Framework.Input.Keys.Escape));
        Assert.Equal([MenuCommand.Back], Keys(Microsoft.Xna.Framework.Input.Keys.F1));
        Assert.Equal([MenuCommand.Up], Keys(Microsoft.Xna.Framework.Input.Keys.Up));
        Assert.Equal([MenuCommand.Left], Keys(Microsoft.Xna.Framework.Input.Keys.Left));
        Assert.Equal([MenuCommand.Choose], Keys(Microsoft.Xna.Framework.Input.Keys.Enter));
        Assert.Equal([MenuCommand.Choose], Keys(Microsoft.Xna.Framework.Input.Keys.Space));
        Assert.Empty(MenuInput.Commands(new KeyboardState(Microsoft.Xna.Framework.Input.Keys.Enter), new KeyboardState(Microsoft.Xna.Framework.Input.Keys.Enter), default, default));
    }

    [Fact]
    public void RebindSkipsOnANewDirectionOnly()
    {
        Assert.True(MenuInput.DirectionPressed(DPad(left: true), None));
        Assert.False(MenuInput.DirectionPressed(DPad(left: true), DPad(left: true)));
        Assert.False(MenuInput.DirectionPressed(PadWith(Buttons.A), None));
        Assert.False(MenuInput.DirectionPressed(default, default));
    }

    private static int IndexOf(MenuItemId id) => OptionsMenu.Items.ToList().FindIndex(i => i.Id == id);

    private static MenuState At(MenuItemId id)
    {
        var state = new MenuState();
        while (OptionsMenu.Items[state.Item].Id != id) state.Apply(MenuCommand.Down);
        return state;
    }

    [Fact]
    public void ChooseChangesTheItemAndLeftRightStep()
    {
        var state = new MenuState();
        Assert.Equal(new MenuAction(MenuActionKind.Change, MenuItemId.Fullscreen, 1), state.Apply(MenuCommand.Choose));
        state.Apply(MenuCommand.Down);
        Assert.Equal(new MenuAction(MenuActionKind.Change, MenuItemId.WindowScale, -1), state.Apply(MenuCommand.Left));
        Assert.Equal(new MenuAction(MenuActionKind.Change, MenuItemId.WindowScale, 1), state.Apply(MenuCommand.Right));
        Assert.Equal(new MenuAction(MenuActionKind.Close), state.Apply(MenuCommand.Back));
        Assert.Equal(new MenuAction(MenuActionKind.Close), At(MenuItemId.Close).Apply(MenuCommand.Choose));
    }

    [Fact]
    public void QuitNeedsTwoChoosesInARow()
    {
        var state = At(MenuItemId.Quit);
        Assert.Equal(MenuActionKind.None, state.Apply(MenuCommand.Choose).Kind);
        Assert.True(state.QuitArmed);
        Assert.Equal(MenuActionKind.Quit, state.Apply(MenuCommand.Choose).Kind);

        state = At(MenuItemId.Quit);
        state.Apply(MenuCommand.Choose);
        state.Apply(MenuCommand.Up);   // moving away disarms
        Assert.False(state.QuitArmed);
        state.Apply(MenuCommand.Down);
        Assert.Equal(MenuActionKind.None, state.Apply(MenuCommand.Choose).Kind);

        state = At(MenuItemId.Quit);
        Assert.Equal(MenuActionKind.None, state.Apply(MenuCommand.Right).Kind);   // Left/Right never quit
        Assert.Equal(MenuActionKind.None, state.Apply(MenuCommand.Left).Kind);
        Assert.False(state.QuitArmed);
    }

    [Fact]
    public void QuitIsOneUpFromTheFirstItem()
    {
        var state = new MenuState();
        state.Apply(MenuCommand.Up);
        Assert.Equal(IndexOf(MenuItemId.Quit), state.Item);
        Assert.Equal(OptionsMenu.Items.Count - 1, state.Item);
    }

    [Fact]
    public void QuitLineAndHintNameThePadButtons()
    {
        var s = new Settings();
        Assert.Equal("Quit", OptionsMenu.Line(MenuItemId.Quit, s, new MenuContext(true, true)));
        Assert.Equal("Quit: Enter again to quit", OptionsMenu.Line(MenuItemId.Quit, s, new MenuContext(true, true, QuitArmed: true)));
        Assert.Equal("Quit: A again to quit", OptionsMenu.Line(MenuItemId.Quit, s, new MenuContext(true, true, HasPad: true, QuitArmed: true)));
        Assert.Equal("Rebind controls: A", OptionsMenu.Line(MenuItemId.RebindControls, s, new MenuContext(true, true, HasPad: true)));
        Assert.Equal(OptionsMenu.PadHint, OptionsMenu.Rows(s, new MenuContext(true, true, HasPad: true), 0)[^1].Text);
        Assert.Equal(OptionsMenu.Hint, OptionsMenu.Rows(s, new MenuContext(true, true), 0)[^1].Text);
        Assert.True(OptionsMenu.PadHint.Length <= OptionsMenu.Hint.Length);
    }

    [Fact]
    public void HeldPressesStayOutUntilLetGo()
    {
        var hold = new PadHold();
        hold.Hold(Pad.Start | Pad.B);   // the presses that closed the menu
        Assert.Equal(Pad.Up, hold.Apply(Pad.Start | Pad.B | Pad.Up));
        Assert.Equal(Pad.None, hold.Apply(Pad.B));   // Start let go, B still held
        Assert.Equal(Pad.Start, hold.Apply(Pad.Start));   // Start pressed again: the game's
        Assert.Equal(Pad.B, hold.Apply(Pad.B));   // B was let go in between
    }

    [Fact]
    public void NothingHeldLeavesThePadWordUnchanged()
    {
        var hold = new PadHold();
        foreach (Pad word in new[] { Pad.None, Pad.Start, Pad.Select | Pad.Start, Pad.B | Pad.Left | Pad.Up })
            Assert.Equal(word, hold.Apply(word));
    }
}
