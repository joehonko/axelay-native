using Axelay.Core.Player;
using Microsoft.Xna.Framework.Input;

namespace Axelay.Game;

/// <summary>
/// Keyboard and gamepad to the SNES pad word the Core reads each step. The game's own button map then decides what each
/// button does (defaults as in the original: B fire, A second fire, L/R previous/next weapon, Start pause).
/// Which key or gamepad button is on which pad button comes from a <see cref="ControlMap"/> (M8 step 2). Defaults:
/// arrows move, X = B (fire), Z = A (second fire), C = Y, D = X, A = L, S = R, Enter = Start, Right Shift = Select;
/// gamepad (by position, as on a SNES pad): bottom face button = B, right = A, left = Y, top = X, shoulders = L/R,
/// Start, Back = Select; D-pad or left stick always move.
/// </summary>
public static class Controls
{
    private const float StickThreshold = 0.5f;

    public static Pad Read(KeyboardState keys, GamePadState pad, ControlMap? map = null)
    {
        map ??= ControlMap.Default();
        var p = Pad.None;
        foreach (var button in ControlMap.Buttons12)
            if (keys.IsKeyDown(map.KeyFor(button))) p |= button;

        if (pad.IsConnected)
        {
            var stick = pad.ThumbSticks.Left;
            if (pad.DPad.Up == ButtonState.Pressed || stick.Y > StickThreshold) p |= Pad.Up;
            if (pad.DPad.Down == ButtonState.Pressed || stick.Y < -StickThreshold) p |= Pad.Down;
            if (pad.DPad.Left == ButtonState.Pressed || stick.X < -StickThreshold) p |= Pad.Left;
            if (pad.DPad.Right == ButtonState.Pressed || stick.X > StickThreshold) p |= Pad.Right;
            foreach (var button in ControlMap.PadRebindable)
                if (map.PadButtonFor(button) is { } b && pad.IsButtonDown(b)) p |= button;
        }

        // the pad cannot press opposite directions; a keyboard can (the original then moves nowhere, as its table gives 0)
        return p;
    }
}
