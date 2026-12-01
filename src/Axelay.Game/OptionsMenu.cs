namespace Axelay.Game;

/// <summary>The items of the F1 options menu, in the order they are shown and chosen.</summary>
public enum MenuItemId
{
    Fullscreen, WindowScale, IntegerScale, Vsync, SmoothBend, SmoothMotion, DisplayFilter,
    Mute, Volume, AudioFilter,
    GameMode,
    RebindControls, ResetControls,
    Close, Quit,
}

/// <summary>One choosable line: its name and a one- or two-line description (what it does, its hotkey, when it applies).</summary>
public sealed record MenuItem(MenuItemId Id, string Name, string[] Description);

/// <summary>A group of items under a heading; an empty heading draws no heading line (the closing item).</summary>
public sealed record MenuSection(string Heading, IReadOnlyList<MenuItem> Items);

/// <summary>What a drawn line is, for its colour; headings and descriptions are never chosen.</summary>
public enum MenuRowKind { Title, Heading, Item, Selected, Description, Hint, Blank }

public readonly record struct MenuRow(string Text, MenuRowKind Kind);

/// <summary>What the values shown depend on besides the settings.</summary>
/// <param name="HasAudio">A sound device is open.</param>
/// <param name="CanChangeGameMode">The title or set-up screen is showing (the only place the game mode changes).</param>
/// <param name="HasPad">A pad is connected: the hint and the Enter items name pad buttons (M17 step 3).</param>
/// <param name="QuitArmed">Quit was chosen once; the next choose quits.</param>
public readonly record struct MenuContext(bool HasAudio, bool CanChangeGameMode, bool HasPad = false, bool QuitArmed = false);

/// <summary>
/// The F1 options menu's model (M9 step 6): sections with headings, the item order, each item's description and value text, and
/// how each item changes the <see cref="Settings"/>. <see cref="GameHost"/> applies the change (window, audio, saving);
/// <see cref="ToastOverlay.DrawMenu"/> draws <see cref="Rows"/>. Text uses only the characters the overlay's font has.
/// </summary>
public static class OptionsMenu
{
    public const string Title = "Options";
    public const string Hint = "Up/Down choose  Left/Right change  F1 or Esc close";
    /// <summary>The hint when a pad is connected (opened with Select and Start together; Start closes too).</summary>
    public const string PadHint = "D-pad move and change  A choose  B close";

    public static readonly IReadOnlyList<MenuSection> Sections =
    [
        new("Display",
        [
            new(MenuItemId.Fullscreen, "Fullscreen", ["Fills the whole screen with the game.", "Hotkey F11 or Alt+Enter."]),
            new(MenuItemId.WindowScale, "Window scale", ["Window size as a multiple of 256x224 (1x-8x).", "Windowed only. Hotkeys + and -."]),
            new(MenuItemId.IntegerScale, "Integer scale", ["Picture only at whole multiples, with black", "borders: all pixels the same size. Hotkey F10."]),
            new(MenuItemId.Vsync, "Vsync", ["Waits for the screen refresh: no tearing.", "Off: steps by the clock. Hotkey F8."]),
            new(MenuItemId.SmoothBend, "Smooth bend", ["On: the horizon bends smoothly at full size.", "Off: as the original lines. Top-view stages, F9."]),
            new(MenuItemId.SmoothMotion, "Smooth motion", ["On: on screens faster than 60 Hz, motion drawn", "between game frames, up to a frame later."]),
            new(MenuItemId.DisplayFilter, "Display filter", ["Picture look: sharp, scanlines, mask, bloom,", "grade, CRT, CRT v2 light or heavy. Hotkey F7."]),
        ]),
        new("Sound",
        [
            new(MenuItemId.Mute, "Mute", ["Turns all sound off or back on."]),
            new(MenuItemId.Volume, "Volume", ["Sound volume, 0 to 100 in steps of 10."]),
            new(MenuItemId.AudioFilter, "Audio filter", ["Off: as the original. Clear: brighter treble.", "Wide: clear plus a wider stereo room."]),
        ]),
        new("Game",
        [
            new(MenuItemId.GameMode, "Game mode", ["Classic: the original game. New: the boss rush.", "Title or set-up screen only. Hotkey F6."]),
        ]),
        new("Controls",
        [
            new(MenuItemId.RebindControls, "Rebind controls", ["Choose, then a key or pad button for each of", "the 12 buttons. D-pad skips, Esc cancels. F3."]),
            new(MenuItemId.ResetControls, "Reset controls", ["Choose: keys and pad back to the defaults.", "Hotkey F4."]),
        ]),
        new("",
        [
            new(MenuItemId.Close, "Close", ["Back to the game. F1, Esc or pad B also close.", "Pad: Select and Start together open the menu."]),
            new(MenuItemId.Quit, "Quit", ["Ends the program: choose it twice to confirm.", "Settings are already saved."]),
        ]),
    ];

    /// <summary>All items in order (headings left out): the menu's cursor moves through these.</summary>
    public static readonly IReadOnlyList<MenuItem> Items = Sections.SelectMany(s => s.Items).ToArray();

    /// <summary>The cursor one item up (-1) or down (+1), wrapping around.</summary>
    public static int Move(int index, int direction) => ((index + direction) % Items.Count + Items.Count) % Items.Count;

    /// <summary>The settings after choosing <paramref name="id"/> with Left (-1) or Right/Enter (+1). Rebind and Close change no setting.</summary>
    public static Settings Change(MenuItemId id, Settings s, int step) => id switch
    {
        MenuItemId.Fullscreen => s with { Fullscreen = !s.Fullscreen },
        MenuItemId.WindowScale => s with { WindowScale = Math.Clamp(s.WindowScale + step, Settings.MinScale, Settings.MaxScale) },
        MenuItemId.IntegerScale => s with { IntegerScale = !s.IntegerScale },
        MenuItemId.Vsync => s with { Vsync = !s.Vsync },
        MenuItemId.SmoothBend => s with { SmoothBend = !s.SmoothBend },
        MenuItemId.SmoothMotion => s with { SmoothMotion = !s.SmoothMotion },
        MenuItemId.DisplayFilter => s with { Filter = DisplayFilters.Next(s.Filter, step) },
        MenuItemId.Mute => s with { Mute = !s.Mute },
        MenuItemId.Volume => s with { Volume = Math.Clamp((float)Math.Round(s.Volume + 0.1f * step, 1), 0f, 1f) },
        MenuItemId.AudioFilter => s with { AudioFilter = AudioFilters.Next(s.AudioFilter, step) },
        MenuItemId.GameMode => s with { GameMode = s.GameMode == Axelay.Core.Flow.GameMode.Classic ? Axelay.Core.Flow.GameMode.New : Axelay.Core.Flow.GameMode.Classic },
        MenuItemId.ResetControls => ControlMap.Default().ToSettings(s),
        _ => s,
    };

    private static string OnOff(bool on) => on ? "on" : "off";

    /// <summary>The item's line as shown: name and current value, with a note when it does not apply right now.</summary>
    public static string Line(MenuItemId id, Settings s, MenuContext c) => id switch
    {
        MenuItemId.Fullscreen => $"Fullscreen: {OnOff(s.Fullscreen)}",
        MenuItemId.WindowScale => $"Window scale: {s.WindowScale}x{(s.Fullscreen ? " (windowed only)" : "")}",
        MenuItemId.IntegerScale => $"Integer scale: {OnOff(s.IntegerScale)}",
        MenuItemId.Vsync => $"Vsync: {OnOff(s.Vsync)}",
        MenuItemId.SmoothBend => $"Smooth bend: {OnOff(s.SmoothBend)}",
        MenuItemId.SmoothMotion => $"Smooth motion: {OnOff(s.SmoothMotion)}",
        MenuItemId.DisplayFilter => $"Display filter: {DisplayFilters.Label(s.Filter)}",
        MenuItemId.Mute => $"Mute: {OnOff(s.Mute)}{(!c.HasAudio && !s.Mute ? " (no sound device)" : "")}",
        MenuItemId.Volume => $"Volume: {(int)Math.Round(s.Volume * 100)}%",
        MenuItemId.AudioFilter => $"Audio filter: {AudioFilters.Label(s.AudioFilter)}",
        MenuItemId.GameMode => $"Game mode: {s.GameMode.ToString().ToLowerInvariant()}{(c.CanChangeGameMode ? "" : " (title or set-up only)")}",
        MenuItemId.RebindControls => $"Rebind controls: {(c.HasPad ? "A" : "Enter")}",
        MenuItemId.ResetControls => $"Reset controls: {(c.HasPad ? "A" : "Enter")}",
        MenuItemId.Quit => c.QuitArmed ? $"Quit: {(c.HasPad ? "A" : "Enter")} again to quit" : "Quit",
        _ => "Close",
    };

    /// <summary>Every line of the panel: title, sections with headings and items (the chosen one marked), the chosen item's
    /// description (always two lines, so the panel keeps its size), then the key hint.</summary>
    public static IReadOnlyList<MenuRow> Rows(Settings s, MenuContext c, int selected)
    {
        var rows = new List<MenuRow> { new(Title, MenuRowKind.Title) };
        int index = 0;
        foreach (var section in Sections)
        {
            rows.Add(new("", MenuRowKind.Blank));
            if (section.Heading.Length > 0) rows.Add(new(section.Heading, MenuRowKind.Heading));
            foreach (var item in section.Items)
            {
                bool chosen = index++ == selected;
                rows.Add(new((chosen ? "  > " : "    ") + Line(item.Id, s, c), chosen ? MenuRowKind.Selected : MenuRowKind.Item));
            }
        }
        rows.Add(new("", MenuRowKind.Blank));
        var description = Items[Math.Clamp(selected, 0, Items.Count - 1)].Description;
        for (int i = 0; i < 2; i++) rows.Add(new(i < description.Length ? description[i] : "", MenuRowKind.Description));
        rows.Add(new("", MenuRowKind.Blank));
        rows.Add(new(c.HasPad ? PadHint : Hint, MenuRowKind.Hint));
        // the panel is as wide as its longest line: pad the first description line to the longest description of any item,
        // so moving between items never changes the width (found on the Linux live-USB check, M17 step 5)
        int first = rows.FindIndex(r => r.Kind == MenuRowKind.Description);
        rows[first] = rows[first] with { Text = rows[first].Text.PadRight(LongestDescription) };
        return rows;
    }

    private static readonly int LongestDescription = Items.Max(i => i.Description.Max(line => line.Length));
}
