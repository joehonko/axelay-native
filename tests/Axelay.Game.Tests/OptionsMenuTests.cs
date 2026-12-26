using Axelay.Core.Flow;
using Axelay.Game;

namespace Axelay.Game.Tests;

/// <summary>The F1 options menu's model (M9 step 6): sections, order, descriptions, and each item changing its setting.</summary>
public class OptionsMenuTests
{
    private static readonly MenuContext Ctx = new(HasAudio: true, CanChangeGameMode: true);

    [Fact]
    public void SectionsAndItemOrder()
    {
        Assert.Equal(["Display", "Sound", "Game", "Controls", ""], OptionsMenu.Sections.Select(s => s.Heading));
        Assert.Equal(
            [MenuItemId.Fullscreen, MenuItemId.WindowScale, MenuItemId.IntegerScale, MenuItemId.Vsync, MenuItemId.SmoothBend, MenuItemId.SmoothMotion, MenuItemId.DisplayFilter,
             MenuItemId.Mute, MenuItemId.Volume, MenuItemId.AudioFilter,
             MenuItemId.GameMode,
             MenuItemId.RebindControls, MenuItemId.ResetControls,
             MenuItemId.Close, MenuItemId.Quit],
            OptionsMenu.Items.Select(i => i.Id));
    }

    [Fact]
    public void EveryItemOnceAndInTheEnumOrder()
    {
        Assert.Equal(Enum.GetValues<MenuItemId>(), OptionsMenu.Items.Select(i => i.Id));
    }

    [Fact]
    public void EveryItemHasAShortDrawableDescription()
    {
        foreach (var item in OptionsMenu.Items)
        {
            Assert.InRange(item.Description.Length, 1, 2);
            foreach (var line in item.Description)
            {
                Assert.False(string.IsNullOrWhiteSpace(line), item.Name);
                Assert.True(line.Length <= OptionsMenu.Hint.Length, $"{item.Name}: '{line}' is wider than the panel");
                Assert.All(line, ch => Assert.True(ToastOverlay.CanDraw(ch), $"{item.Name}: '{ch}' has no glyph"));
            }
        }
    }

    [Fact]
    public void EveryShownLineIsDrawable()
    {
        var settings = new[] { new Settings(), new Settings { Fullscreen = true, Mute = true, Volume = 0.3f, Filter = DisplayFilter.Crt, AudioFilter = AudioFilter.Wide, GameMode = GameMode.New } };
        foreach (var s in settings)
            foreach (var c in new[] { Ctx, new MenuContext(false, false), new MenuContext(true, true, HasPad: true, QuitArmed: true) })
                for (int sel = 0; sel < OptionsMenu.Items.Count; sel++)
                    foreach (var row in OptionsMenu.Rows(s, c, sel))
                        Assert.All(row.Text, ch => Assert.True(ToastOverlay.CanDraw(ch), $"'{ch}' in '{row.Text}'"));
    }

    [Fact]
    public void TheWholeMenuFitsEveryWindow()
    {
        var sizes = Enumerable.Range(2, Settings.MaxScale - 1).Select(n => (W: 256 * n, H: 224 * n))
            .Concat([(1280, 720), (1280, 800), (1366, 768), (1600, 900), (1920, 1080), (1920, 1200), (2560, 1440), (2560, 1600), (3440, 1440), (3840, 2160)]);
        foreach (var (w, h) in sizes)
            foreach (var c in new[] { Ctx, new MenuContext(false, false), new MenuContext(true, false, HasPad: true, QuitArmed: true) })
                for (int sel = 0; sel < OptionsMenu.Items.Count; sel++)
                {
                    var rows = OptionsMenu.Rows(new Settings { Fullscreen = true }, c, sel);
                    var fit = MenuLayout.Fit(rows, w, h);
                    Assert.Equal(rows, fit.Rows);
                    Assert.True(MenuLayout.Width(rows) * fit.Scale <= w && MenuLayout.Height(rows) * fit.Scale <= h, $"{w}x{h}");
                }
        Assert.Equal(2, MenuLayout.Fit(OptionsMenu.Rows(new Settings(), Ctx, 0), 768, 672).Scale);   // the default window as before
    }

    [Fact]
    public void AtTheSmallestWindowTheMenuScrollsWithTheChosenItem()
    {
        foreach (var c in new[] { Ctx, new MenuContext(true, false, HasPad: true) })
            for (int sel = 0; sel < OptionsMenu.Items.Count; sel++)
            {
                var all = OptionsMenu.Rows(new Settings(), c, sel);
                var (scale, rows) = MenuLayout.Fit(all, 256, 224);
                Assert.Equal(1, scale);
                Assert.True(MenuLayout.Width(rows) <= 256 && MenuLayout.Height(rows) <= 224, $"{MenuLayout.Width(rows)}x{MenuLayout.Height(rows)}");
                string Text(MenuRowKind kind, IEnumerable<MenuRow> r) =>
                    string.Join(" ", r.Where(x => x.Kind == kind).SelectMany(x => x.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries)));
                foreach (var kind in new[] { MenuRowKind.Selected, MenuRowKind.Description, MenuRowKind.Hint }) Assert.Equal(Text(kind, all), Text(kind, rows));
            }
    }

    [Fact]
    public void PathsWithAccentsAndSymbolsAreDrawable()
    {
        foreach (char ch in @"D:\Users\José Müller\Ça & Señor #1 @ {år} $5; Łódź")
            Assert.True(ToastOverlay.CanDrawKeepingCase(ch), $"'{ch}' has no glyph");
    }

    [Fact]
    public void TheShadersAreBesideTheProgram()
    {
        // also in the folder of a program that uses the game, such as these tests, after a plain build
        foreach (var name in new[] { "Stage", "SideView", "Flooded", "Post", "Crt2", "Sprites" })
            Assert.True(File.Exists(Path.Combine(AppContext.BaseDirectory, name + ".mgfxo")), name + ".mgfxo");
    }

    [Fact]
    public void HeadingsAreShownButNeverChosen()
    {
        for (int sel = 0; sel < OptionsMenu.Items.Count; sel++)
        {
            var rows = OptionsMenu.Rows(new Settings(), Ctx, sel);
            Assert.Equal(["Display", "Sound", "Game", "Controls"], rows.Where(r => r.Kind == MenuRowKind.Heading).Select(r => r.Text));
            var items = rows.Where(r => r.Kind is MenuRowKind.Item or MenuRowKind.Selected).ToList();
            Assert.Equal(OptionsMenu.Items.Count, items.Count);
            Assert.Equal(sel, items.FindIndex(r => r.Kind == MenuRowKind.Selected));
            Assert.Single(rows, r => r.Kind == MenuRowKind.Selected);
            // the description shown is the chosen item's, always two lines so the panel keeps its size
            var shown = rows.Where(r => r.Kind == MenuRowKind.Description).Select(r => r.Text).ToList();
            Assert.Equal(2, shown.Count);
            Assert.Equal(OptionsMenu.Items[sel].Description[0], shown[0].TrimEnd());
        }
    }

    [Fact]
    public void TheSameNumberOfRowsWhateverIsChosen()
    {
        var counts = Enumerable.Range(0, OptionsMenu.Items.Count).Select(i => OptionsMenu.Rows(new Settings(), Ctx, i).Count).Distinct();
        Assert.Single(counts);
    }

    [Fact]
    public void TheSameWidthWhateverIsChosen()
    {
        // the panel is as wide as its longest line; moving between items must not make it grow and shrink (M17 step 5)
        foreach (var c in new[] { Ctx, new MenuContext(true, true, HasPad: true) })
        {
            var widths = Enumerable.Range(0, OptionsMenu.Items.Count)
                .Select(i => OptionsMenu.Rows(new Settings(), c, i).Max(r => r.Text.Length)).Distinct();
            Assert.Single(widths);
        }
    }

    [Fact]
    public void CursorWrapsAroundTheItems()
    {
        int last = OptionsMenu.Items.Count - 1;
        Assert.Equal(last, OptionsMenu.Move(0, -1));
        Assert.Equal(0, OptionsMenu.Move(last, 1));
        Assert.Equal(4, OptionsMenu.Move(3, 1));
    }

    [Fact]
    public void EachItemChangesItsSetting()
    {
        var s = new Settings();
        Assert.True(OptionsMenu.Change(MenuItemId.Fullscreen, s, 1).Fullscreen);
        Assert.Equal(4, OptionsMenu.Change(MenuItemId.WindowScale, s, 1).WindowScale);
        Assert.Equal(2, OptionsMenu.Change(MenuItemId.WindowScale, s, -1).WindowScale);
        Assert.Equal(Settings.MaxScale, OptionsMenu.Change(MenuItemId.WindowScale, s with { WindowScale = Settings.MaxScale }, 1).WindowScale);
        Assert.Equal(Settings.MinScale, OptionsMenu.Change(MenuItemId.WindowScale, s with { WindowScale = Settings.MinScale }, -1).WindowScale);
        Assert.True(OptionsMenu.Change(MenuItemId.IntegerScale, s, 1).IntegerScale);
        Assert.False(OptionsMenu.Change(MenuItemId.Vsync, s, 1).Vsync);
        Assert.False(OptionsMenu.Change(MenuItemId.SmoothBend, s, 1).SmoothBend);
        Assert.True(OptionsMenu.Change(MenuItemId.SmoothMotion, s, 1).SmoothMotion);
        Assert.Equal(DisplayFilter.SharpBilinear, OptionsMenu.Change(MenuItemId.DisplayFilter, s, 1).Filter);
        Assert.Equal(DisplayFilter.CrtHeavy, OptionsMenu.Change(MenuItemId.DisplayFilter, s, -1).Filter);
        Assert.True(OptionsMenu.Change(MenuItemId.Mute, s, 1).Mute);
        Assert.Equal(0.9f, OptionsMenu.Change(MenuItemId.Volume, s, -1).Volume);
        Assert.Equal(1f, OptionsMenu.Change(MenuItemId.Volume, s, 1).Volume);
        Assert.Equal(0f, OptionsMenu.Change(MenuItemId.Volume, s with { Volume = 0f }, -1).Volume);
        Assert.Equal(AudioFilter.Clear, OptionsMenu.Change(MenuItemId.AudioFilter, s, 1).AudioFilter);
        Assert.Equal(AudioFilter.Wide, OptionsMenu.Change(MenuItemId.AudioFilter, s, -1).AudioFilter);
        Assert.Equal(GameMode.New, OptionsMenu.Change(MenuItemId.GameMode, s, 1).GameMode);
        Assert.Equal(GameMode.Classic, OptionsMenu.Change(MenuItemId.GameMode, s with { GameMode = GameMode.New }, 1).GameMode);
    }

    [Fact]
    public void ResetControlsGivesTheDefaultMapsAndLeavesTheRest()
    {
        var s = new Settings { Volume = 0.5f, KeyMap = new() { ["A"] = "Q" } };
        var reset = OptionsMenu.Change(MenuItemId.ResetControls, s, 1);
        var defaults = ControlMap.Default().ToSettings(new Settings());
        Assert.Equal(defaults.KeyMap, reset.KeyMap);
        Assert.Equal(defaults.PadMap, reset.PadMap);
        Assert.Equal(0.5f, reset.Volume);
    }

    [Fact]
    public void RebindAndCloseChangeNoSetting()
    {
        var s = new Settings();
        Assert.Same(s, OptionsMenu.Change(MenuItemId.RebindControls, s, 1));
        Assert.Same(s, OptionsMenu.Change(MenuItemId.Close, s, 1));
    }

    [Fact]
    public void LinesShowNotesOnlyWhenTheyApply()
    {
        Assert.Equal("Window scale: 3x", OptionsMenu.Line(MenuItemId.WindowScale, new Settings(), Ctx));
        Assert.EndsWith("(windowed only)", OptionsMenu.Line(MenuItemId.WindowScale, new Settings { Fullscreen = true }, Ctx));
        Assert.Equal("Game mode: classic", OptionsMenu.Line(MenuItemId.GameMode, new Settings(), Ctx));
        Assert.EndsWith("(title or set-up only)", OptionsMenu.Line(MenuItemId.GameMode, new Settings(), Ctx with { CanChangeGameMode = false }));
        Assert.EndsWith("(no sound device)", OptionsMenu.Line(MenuItemId.Mute, new Settings(), Ctx with { HasAudio = false }));
        Assert.Equal("Volume: 70%", OptionsMenu.Line(MenuItemId.Volume, new Settings { Volume = 0.7f }, Ctx));
    }
}
