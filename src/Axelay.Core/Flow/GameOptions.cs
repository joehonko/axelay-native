using Axelay.Core.Player;

namespace Axelay.Core.Flow;

/// <summary>
/// The settings the set-up screen changes ($1E50-$1E5E; docs/flow-findings.md section 8): the four button lines (a code each: 0 A, 1 B,
/// 2 X, 3 Y, 4 R, 5 L; $1E50 SHOT, $1E52 MISSILE, $1E54 and $1E56 ARM CHANGE), TRIGGER SPEED ($1E58, 0-4: the auto-fire setting a
/// new game copies to $1E38), LEVEL ($1E5A, 0-2 easy, normal, hard: the continues, 7 - 2 x level, and the difficulty $1E3A), SOUND
/// ($1E5C, 0 stereo, 1 mono) and BRIGHTNESS ($1E5E, 0-4: the screens fade in to 2 x brightness + 7). Power-on values: buttons 1, 0, 4, 5,
/// values 2, 1, 1, 2 (Verified, the set-up dump).
/// </summary>
public sealed class GameOptions
{
    /// <summary>The pad bit of each button code ($01:857A).</summary>
    public static readonly IReadOnlyList<Pad> ButtonCodes = [Pad.A, Pad.B, Pad.X, Pad.Y, Pad.R, Pad.L];

    /// <summary>How many values each line has ($01:8568): lines 0-3 six buttons, TRIGGER SPEED 5, LEVEL 3, SOUND 2, BRIGHTNESS 5, (8 EXIT
    /// has none), line 9 (the sound test, $0E02) $78.</summary>
    public static readonly IReadOnlyList<int> LineValues = [6, 6, 6, 6, 5, 3, 2, 5, 0, 0x78];

    /// <summary>$1E50-$1E5E as eight words.</summary>
    public int[] Values { get; } = [1, 0, 4, 5, 2, 1, 1, 2];

    public int TriggerSpeed { get => Values[4]; set => Values[4] = value; }
    public int Level { get => Values[5]; set => Values[5] = value; }
    public int Sound { get => Values[6]; set => Values[6] = value; }
    public int Brightness { get => Values[7]; set => Values[7] = value; }

    /// <summary>The buttons as play takes them ($00:D66B: $0E74-$0E7A from the four codes).</summary>
    public ButtonMap Map => new(ButtonCodes[Values[0]], ButtonCodes[Values[1]], ButtonCodes[Values[2]], ButtonCodes[Values[3]]);

    /// <summary>The brightness the screens fade in to ($00:9D93, $05:9A66): 2 x BRIGHTNESS + 7.</summary>
    public int ScreenBrightness => 2 * Brightness + 7;

    public static GameOptions From(FlowSettings settings)
    {
        var o = new GameOptions { Level = settings.Level, Brightness = settings.Brightness };
        if (settings.Map is { } map)
        {
            Pad[] pads = [map.Fire, map.SecondFire, map.NextWeapon, map.PreviousWeapon];
            for (int i = 0; i < 4; i++) o.Values[i] = Math.Max(0, ButtonCodes.ToList().IndexOf(pads[i]));
        }
        return o;
    }
}
