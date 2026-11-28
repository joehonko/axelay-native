using Microsoft.Xna.Framework.Input;

namespace Axelay.Game;

/// <summary>
/// Which window keys the host itself handles (M9 step 7). Enter is only the pad's Start (through <see cref="Controls"/>), so the
/// game's own pause decides what happens, the music included (it keeps playing, as in the original). Alt+Enter is the fullscreen
/// key, not Start. The developer keys (P freeze, N one step while frozen, F5 restart, F2 reference picture, F12 save the reference
/// picture) work only with <c>--dev</c>.
/// </summary>
public static class HostKeys
{
    /// <summary>The keys that act only with <c>--dev</c>.</summary>
    public static readonly Keys[] DevKeys = [Keys.P, Keys.N, Keys.F5, Keys.F2, Keys.F12];

    /// <summary>True when <paramref name="key"/> went down since <paramref name="before"/> and the host may act on it.</summary>
    public static bool Pressed(Keys key, KeyboardState now, KeyboardState before, bool dev) =>
        (dev || Array.IndexOf(DevKeys, key) < 0) && now.IsKeyDown(key) && !before.IsKeyDown(key);

    /// <summary>The keys the game reads as its pad: with Alt held, Enter is left out (Alt+Enter is fullscreen). <paramref name="holdEnter"/>:
    /// Enter went down as Alt+Enter and is still held, so it stays out when Alt is let go first (else that would press Start, M14).</summary>
    public static KeyboardState GameKeys(KeyboardState keys, bool holdEnter = false) =>
        holdEnter || keys.IsKeyDown(Keys.LeftAlt) || keys.IsKeyDown(Keys.RightAlt)
            ? new KeyboardState(keys.GetPressedKeys().Where(k => k != Keys.Enter).ToArray())
            : keys;

    /// <summary>Whether Enter stays held back from the game after this update: set by an Alt+Enter, kept while Enter is down.</summary>
    public static bool HoldEnter(bool holding, bool altEnter, KeyboardState keys) =>
        (holding || altEnter) && keys.IsKeyDown(Keys.Enter);
}
