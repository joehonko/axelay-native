using Axelay.Game;

namespace Axelay.Game.Tests;

public class SettingsTests
{
    private static string TempFile() => Path.Combine(Path.GetTempPath(), "axelay-settings-test-" + Guid.NewGuid().ToString("N"), "settings.json");

    [Fact]
    public void MissingFileGivesDefaults()
    {
        Assert.Equal(NoMaps(new Settings()), NoMaps(Settings.Load(TempFile())));
        Assert.Empty(Settings.Load(TempFile()).KeyMap);
    }

    // records compare dictionaries by reference: compare the maps separately
    private static Settings NoMaps(Settings s) => s with { KeyMap = null!, PadMap = null! };

    [Fact]
    public void DefaultsAreTheWindowAsItWas()
    {
        var s = new Settings();
        Assert.False(s.Fullscreen);
        Assert.Equal(3, s.WindowScale);
        Assert.True(s.Vsync);
        Assert.True(s.SmoothBend);
        Assert.False(s.SmoothMotion);   // M16: off by default (the user's choice)
        Assert.False(s.Mute);
        Assert.Equal(1f, s.Volume);
    }

    [Fact]
    public void FilterDefaultsToOffAndSurvivesTheFile()
    {
        Assert.Equal(DisplayFilter.Off, new Settings().Filter);
        var path = TempFile();
        Assert.True((new Settings() with { Filter = DisplayFilter.Crt }).Save(path));
        Assert.Equal(DisplayFilter.Crt, Settings.Load(path).Filter);
        Assert.Equal(DisplayFilter.Off, (new Settings() with { Filter = (DisplayFilter)99 }).Sanitised().Filter);
    }

    [Fact]
    public void OneValueThatCannotBeReadLeavesTheOthers()
    {
        // a file from a newer version, or a slip of a hand edit
        var path = TempFile();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, """{ "WindowScale": 5, "Volume": 0.4, "Fullscreen": true, "Filter": "FutureFilter", "GameMode": "New", "Vsync": "yes", "KeyMap": { "A": "Q" } }""");
        var s = Settings.Load(path);
        Assert.Equal((5, 0.4f, true), (s.WindowScale, s.Volume, s.Fullscreen));
        Assert.Equal((DisplayFilter.Off, Axelay.Core.Flow.GameMode.New, true), (s.Filter, s.GameMode, s.Vsync));
        Assert.Equal("Q", s.KeyMap["A"]);
    }

    [Fact]
    public void ABrokenFileGivesDefaultsAndIsKept()
    {
        var path = TempFile();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        const string broken = """{ "WindowScale": 5 "Volume": 0.4 }""";   // a comma missing
        File.WriteAllText(path, broken);
        Assert.Equal(3, Settings.Load(path).WindowScale);
        Assert.Equal(broken, File.ReadAllText(path + ".bad"));
    }

    [Fact]
    public void FilterCyclesThroughAllAndBack()
    {
        var f = DisplayFilter.Off;
        for (int i = 0; i < Enum.GetValues<DisplayFilter>().Length; i++) f = DisplayFilters.Next(f);
        Assert.Equal(DisplayFilter.Off, f);
        Assert.Equal(DisplayFilter.CrtHeavy, DisplayFilters.Next(DisplayFilter.Off, -1));
        Assert.Equal(DisplayFilter.CrtLight, DisplayFilters.Next(DisplayFilter.Crt));
    }

    [Fact]
    public void CrtV2FiltersKeepTheOldNumbersAndSurviveTheFile()
    {
        // saved settings from before M11 hold the old filters by name or number: the new ones go after them
        Assert.Equal(6, (int)DisplayFilter.Crt);
        Assert.Equal("CRT v2 light", DisplayFilters.Label(DisplayFilter.CrtLight));
        Assert.Equal("CRT v2 heavy", DisplayFilters.Label(DisplayFilter.CrtHeavy));
        var path = TempFile();
        Assert.True((new Settings() with { Filter = DisplayFilter.CrtHeavy }).Save(path));
        Assert.Equal(DisplayFilter.CrtHeavy, Settings.Load(path).Filter);
    }

    [Fact]
    public void HeavyCrtGlowIsClearlyStrongerThanLight()
    {
        Assert.Equal(0.18f, PostFilter.LightGlow);   // light stays as M11 made it
        Assert.True(PostFilter.HeavyGlow >= 2f * PostFilter.LightGlow);
    }

    [Fact]
    public void PhosphorDecayDependsOnTimeNotDraws()
    {
        Assert.Equal(PostFilter.DecayPerSixtieth, PostFilter.DecayAfter(1 / 60.0988), 3);
        // two draws of half a step each leave the same as one draw of a whole step
        float half = PostFilter.DecayAfter(0.5 / 60.0988);
        Assert.Equal(PostFilter.DecayAfter(1 / 60.0988), half * half, 3);
        Assert.Equal(1f, PostFilter.DecayAfter(0));
        Assert.Equal(0f, PostFilter.DecayAfter(0.1));
    }

    [Fact]
    public void RoundTrip()
    {
        var path = TempFile();
        var s = new Settings
        {
            Fullscreen = true, WindowScale = 5, IntegerScale = true, Vsync = false, SmoothBend = false, SmoothMotion = true, Mute = true, Volume = 0.25f,
            KeyMap = new() { ["B"] = "X" }, PadMap = new() { ["B"] = "A" },
        };
        Assert.True(s.Save(path));
        var back = Settings.Load(path);
        Assert.Equal(NoMaps(s), NoMaps(back));
        Assert.Equal("X", back.KeyMap["B"]);
        Assert.Equal("A", back.PadMap["B"]);
        Directory.Delete(Path.GetDirectoryName(path)!, true);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json at all {{{")]
    [InlineData("null")]
    [InlineData("[1,2,3]")]
    [InlineData("{\"WindowScale\": \"big\"}")]
    [InlineData("\0\0\0\0")]
    public void GarbageGivesDefaults(string text)
    {
        var path = TempFile();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        Assert.Equal(NoMaps(new Settings()), NoMaps(Settings.Load(path)));
        Directory.Delete(Path.GetDirectoryName(path)!, true);
    }

    [Fact]
    public void OutOfRangeValuesAreClamped()
    {
        var path = TempFile();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "{\"WindowScale\": 99, \"Volume\": 7, \"KeyMap\": null}");
        var s = Settings.Load(path);
        Assert.Equal(Settings.MaxScale, s.WindowScale);
        Assert.Equal(1f, s.Volume);
        Assert.NotNull(s.KeyMap);
        Directory.Delete(Path.GetDirectoryName(path)!, true);
    }

    [Fact]
    public void AnUnknownGameModeIsClassic()
    {
        var path = TempFile();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "{\"GameMode\": 7}");   // a number is read as the enum's value, whatever it is
        Assert.Equal(Axelay.Core.Flow.GameMode.Classic, Settings.Load(path).GameMode);
        File.WriteAllText(path, "{\"GameMode\": \"New\"}");
        Assert.Equal(Axelay.Core.Flow.GameMode.New, Settings.Load(path).GameMode);
        Directory.Delete(Path.GetDirectoryName(path)!, true);
    }

    [Fact]
    public void SaveToAnUnwritablePlaceDoesNotThrow()
    {
        var blocker = Path.GetTempFileName();   // a file where a folder is needed
        Assert.False(new Settings().Save(Path.Combine(blocker, "sub", "settings.json")));
        File.Delete(blocker);
    }
}
