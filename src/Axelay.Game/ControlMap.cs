using Axelay.Core.Player;
using Microsoft.Xna.Framework.Input;

namespace Axelay.Game;

/// <summary>
/// Which keyboard key and which gamepad button press each SNES pad button (M8 step 2). The defaults are the mapping
/// <see cref="Controls"/> always had. Directions on a gamepad stay on the D-pad and left stick; the other eight buttons
/// can be rebound. Kept in <see cref="Settings.KeyMap"/> / <see cref="Settings.PadMap"/> as button name to key / button name
/// (empty maps = the defaults; a missing or unknown entry falls back to the default for that button).
/// </summary>
public sealed class ControlMap
{
    /// <summary>The order the rebind prompts go through.</summary>
    public static readonly Pad[] Buttons12 =
        [Pad.Up, Pad.Down, Pad.Left, Pad.Right, Pad.B, Pad.A, Pad.Y, Pad.X, Pad.L, Pad.R, Pad.Start, Pad.Select];

    /// <summary>Keys the host uses for itself (never bound to a button).</summary>
    public static readonly HashSet<Keys> Reserved =
    [
        Keys.Escape, Keys.P, Keys.N, Keys.F1, Keys.F2, Keys.F3, Keys.F4, Keys.F5, Keys.F6, Keys.F7, Keys.F8, Keys.F9, Keys.F10,
        Keys.F11, Keys.F12, Keys.OemPlus, Keys.OemMinus, Keys.Add, Keys.Subtract,   // + and -: the window scale
        Keys.LeftAlt, Keys.RightAlt,
    ];

    private static readonly Dictionary<Pad, Keys> DefaultKeys = new()
    {
        [Pad.Up] = Keys.Up, [Pad.Down] = Keys.Down, [Pad.Left] = Keys.Left, [Pad.Right] = Keys.Right,
        [Pad.B] = Keys.X, [Pad.A] = Keys.Z, [Pad.Y] = Keys.C, [Pad.X] = Keys.D,
        [Pad.L] = Keys.A, [Pad.R] = Keys.S, [Pad.Start] = Keys.Enter, [Pad.Select] = Keys.RightShift,
    };

    // by position, as on a SNES pad
    private static readonly Dictionary<Pad, Buttons> DefaultPad = new()
    {
        [Pad.B] = Microsoft.Xna.Framework.Input.Buttons.A, [Pad.A] = Microsoft.Xna.Framework.Input.Buttons.B,
        [Pad.Y] = Microsoft.Xna.Framework.Input.Buttons.X, [Pad.X] = Microsoft.Xna.Framework.Input.Buttons.Y,
        [Pad.L] = Microsoft.Xna.Framework.Input.Buttons.LeftShoulder, [Pad.R] = Microsoft.Xna.Framework.Input.Buttons.RightShoulder,
        [Pad.Start] = Microsoft.Xna.Framework.Input.Buttons.Start, [Pad.Select] = Microsoft.Xna.Framework.Input.Buttons.Back,
    };

    /// <summary>The gamepad buttons that can be rebound, in prompt order.</summary>
    public static IEnumerable<Pad> PadRebindable => DefaultPad.Keys;

    private readonly Dictionary<Pad, Keys> _keys = new(DefaultKeys);
    private readonly Dictionary<Pad, Buttons> _pad = new(DefaultPad);

    public static ControlMap Default() => new();

    public Keys KeyFor(Pad button) => _keys[button];
    public Buttons? PadButtonFor(Pad button) => _pad.TryGetValue(button, out var b) ? b : null;

    public bool IsDefault => _keys.All(kv => DefaultKeys[kv.Key] == kv.Value) && _pad.All(kv => DefaultPad[kv.Key] == kv.Value);

    /// <summary>Puts a key on a button. A key already on another button goes to that one's old key (a swap, so nothing is left
    /// unbound). False for a key the host keeps for itself.</summary>
    public bool Bind(Pad button, Keys key)
    {
        if (Reserved.Contains(key) || key == Keys.None || !_keys.ContainsKey(button)) return false;
        var old = _keys[button];
        foreach (var other in _keys.Where(kv => kv.Value == key && kv.Key != button).Select(kv => kv.Key).ToList())
            _keys[other] = old;
        _keys[button] = key;
        return true;
    }

    /// <summary>Puts a gamepad button on a button (swaps with the one using it). False for the directions.</summary>
    public bool Bind(Pad button, Buttons padButton)
    {
        if (!_pad.ContainsKey(button)) return false;
        var old = _pad[button];
        foreach (var other in _pad.Where(kv => kv.Value == padButton && kv.Key != button).Select(kv => kv.Key).ToList())
            _pad[other] = old;
        _pad[button] = padButton;
        return true;
    }

    public static ControlMap FromSettings(Settings settings)
    {
        var map = new ControlMap();
        foreach (var button in Buttons12)
        {
            if (settings.KeyMap.TryGetValue(button.ToString(), out var k) && Enum.TryParse<Keys>(k, out var key)
                && Enum.IsDefined(key) && !Reserved.Contains(key) && key != Keys.None)
                map._keys[button] = key;
            if (map._pad.ContainsKey(button) && settings.PadMap.TryGetValue(button.ToString(), out var p)
                && Enum.TryParse<Buttons>(p, out var pb) && Enum.IsDefined(pb) && pb != 0)
                map._pad[button] = pb;
        }
        return map;
    }

    /// <summary>The settings with these maps in (empty when this is the default).</summary>
    public Settings ToSettings(Settings settings) => settings with
    {
        KeyMap = IsDefault ? [] : _keys.ToDictionary(kv => kv.Key.ToString(), kv => kv.Value.ToString()),
        PadMap = IsDefault ? [] : _pad.ToDictionary(kv => kv.Key.ToString(), kv => kv.Value.ToString()),
    };
}
