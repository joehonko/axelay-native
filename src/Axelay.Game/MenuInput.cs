using Axelay.Core.Player;
using Microsoft.Xna.Framework.Input;

namespace Axelay.Game;

/// <summary>What one key or pad press asks of the open options menu.</summary>
public enum MenuCommand { Up, Down, Left, Right, Choose, Back }

/// <summary>
/// Keyboard and pad presses to menu commands (M17 step 3: the menu must work with a pad alone, for the Steam Deck's Game Mode).
/// Keyboard: arrows, Enter/Space choose, Esc/F1 close. Pad (physical buttons, not the rebindable map, so the menu can always be
/// reached): D-pad or left stick move and change, A chooses, B, Back or Start close. Back and Start together open the menu (Start
/// alone stays the game's pause; Back alone stays the game's Select), as on the first-run screen A goes forward and B/Back back.
/// Start closes rather than chooses so the opening pair, pressed in either order, never changes a setting.
/// </summary>
public static class MenuInput
{
    private const float StickThreshold = 0.5f;

    /// <summary>Back and Start are both down and one of them went down just now: open the menu.</summary>
    public static bool Opens(GamePadState now, GamePadState before) =>
        now.IsConnected && now.IsButtonDown(Buttons.Back) && now.IsButtonDown(Buttons.Start)
        && (!before.IsButtonDown(Buttons.Back) || !before.IsButtonDown(Buttons.Start));

    /// <summary>The commands pressed since the last update, keyboard first.</summary>
    public static List<MenuCommand> Commands(KeyboardState keys, KeyboardState keysBefore, GamePadState pad, GamePadState padBefore)
    {
        var list = new List<MenuCommand>();
        bool Key(Keys k) => keys.IsKeyDown(k) && !keysBefore.IsKeyDown(k);
        if (Key(Keys.Escape) || Key(Keys.F1)) list.Add(MenuCommand.Back);
        if (Key(Keys.Up)) list.Add(MenuCommand.Up);
        if (Key(Keys.Down)) list.Add(MenuCommand.Down);
        if (Key(Keys.Right)) list.Add(MenuCommand.Right);
        else if (Key(Keys.Left)) list.Add(MenuCommand.Left);
        if (Key(Keys.Enter) || Key(Keys.Space)) list.Add(MenuCommand.Choose);
        if (!pad.IsConnected) return list;
        bool Button(Buttons b) => pad.IsButtonDown(b) && !padBefore.IsButtonDown(b);
        if (Button(Buttons.B) || Button(Buttons.Back) || Button(Buttons.Start)) list.Add(MenuCommand.Back);
        var now = Direction(pad);
        var was = Direction(padBefore);
        foreach (var (bit, command) in new[] { (Pad.Up, MenuCommand.Up), (Pad.Down, MenuCommand.Down), (Pad.Right, MenuCommand.Right), (Pad.Left, MenuCommand.Left) })
            if ((now & bit) != 0 && (was & bit) == 0) list.Add(command);
        if (Button(Buttons.A)) list.Add(MenuCommand.Choose);
        return list;
    }

    /// <summary>A D-pad or left-stick direction went down just now (rebind mode: skip this prompt).</summary>
    public static bool DirectionPressed(GamePadState pad, GamePadState padBefore) =>
        pad.IsConnected && (Direction(pad) & ~Direction(padBefore)) != Pad.None;

    /// <summary>The directions the D-pad or left stick hold (as <see cref="Controls"/> reads them).</summary>
    public static Pad Direction(GamePadState pad)
    {
        if (!pad.IsConnected) return Pad.None;
        var p = Pad.None;
        var stick = pad.ThumbSticks.Left;
        if (pad.DPad.Up == ButtonState.Pressed || stick.Y > StickThreshold) p |= Pad.Up;
        if (pad.DPad.Down == ButtonState.Pressed || stick.Y < -StickThreshold) p |= Pad.Down;
        if (pad.DPad.Left == ButtonState.Pressed || stick.X < -StickThreshold) p |= Pad.Left;
        if (pad.DPad.Right == ButtonState.Pressed || stick.X > StickThreshold) p |= Pad.Right;
        return p;
    }
}

/// <summary>What a frame's presses ask of the first-run screen.</summary>
public readonly record struct SetupPresses(bool Fullscreen, bool Confirm, bool Quit);

/// <summary>
/// Keyboard and pad presses on the first-run screen. A key or button that is already down when the screen opens (or when the pad is
/// first seen) is not a press, and nothing is confirmed in the first half second, while held keys are still being reported: confirming
/// can replace a damaged pack, so it must be meant for this screen.
/// </summary>
public sealed class SetupInput
{
    public const double SettleSeconds = 0.5;

    private KeyboardState _keys;
    private GamePadState _pad;
    private double _openedAt = -1;

    public SetupPresses Step(KeyboardState keys, GamePadState pad, double now)
    {
        var (keysBefore, padBefore) = (_keys, _pad);
        (_keys, _pad) = (keys, pad);
        if (_openedAt < 0) { _openedAt = now; return default; }
        bool Key(Keys k) => keys.IsKeyDown(k) && !keysBefore.IsKeyDown(k);
        bool Button(Buttons b) => padBefore.IsConnected && pad.IsButtonDown(b) && !padBefore.IsButtonDown(b);
        bool alt = keys.IsKeyDown(Keys.LeftAlt) || keys.IsKeyDown(Keys.RightAlt);
        bool fullscreen = Key(Keys.F11) || alt && Key(Keys.Enter);
        bool confirm = !fullscreen && now - _openedAt >= SettleSeconds && (Key(Keys.Enter) || Key(Keys.Space) || Button(Buttons.A) || Button(Buttons.Start));
        return new(fullscreen, confirm, Key(Keys.Escape) || Button(Buttons.B) || Button(Buttons.Back));
    }
}

/// <summary>What the host does after a menu command.</summary>
public enum MenuActionKind { None, Change, Close, Quit }

public readonly record struct MenuAction(MenuActionKind Kind, MenuItemId Item = default, int Step = 0);

/// <summary>
/// The open menu's cursor and the Quit item's confirmation: Quit needs two presses of choose in a row (the first arms it, moving
/// away or closing disarms it), so a stray press never ends a game. Left/Right never quit.
/// </summary>
public sealed class MenuState
{
    public int Item { get; private set; }
    public bool QuitArmed { get; private set; }

    public void Reset() { Item = 0; QuitArmed = false; }

    public MenuAction Apply(MenuCommand command)
    {
        var id = OptionsMenu.Items[Item].Id;
        switch (command)
        {
            case MenuCommand.Up or MenuCommand.Down:
                Item = OptionsMenu.Move(Item, command == MenuCommand.Up ? -1 : 1);
                QuitArmed = false;
                return new(MenuActionKind.None);
            case MenuCommand.Back:
                QuitArmed = false;
                return new(MenuActionKind.Close);
            case MenuCommand.Choose when id == MenuItemId.Quit:
                if (QuitArmed) return new(MenuActionKind.Quit);
                QuitArmed = true;
                return new(MenuActionKind.None);
            case MenuCommand.Left or MenuCommand.Right when id == MenuItemId.Quit:
                return new(MenuActionKind.None);
            default:
                if (id == MenuItemId.Close) return new(MenuActionKind.Close);
                return new(MenuActionKind.Change, id, command == MenuCommand.Left ? -1 : 1);
        }
    }
}

/// <summary>
/// Pad buttons held back from the game after the menu or rebinding closes, until they are let go: the press that closed the menu
/// (Enter, A, Start) must not reach the game as a fresh Start or fire. Nothing else in the pad word changes.
/// </summary>
public struct PadHold
{
    private Pad _held;

    public void Hold(Pad word) => _held |= word;

    /// <summary>The word the game reads: held buttons left out; a held button that is let go is free again.</summary>
    public Pad Apply(Pad word)
    {
        _held &= word;
        return word & ~_held;
    }
}
