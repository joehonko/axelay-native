using Axelay.Game;
using Microsoft.Xna.Framework.Input;

namespace Axelay.Game.Tests;

/// <summary>M17 step 2: the first-run screen in the window (<see cref="FirstRunSetup"/>), with the search and the build faked.</summary>
public class FirstRunSetupTests
{
    private static SetupPresses[] Steps(params (double Now, Keys[] Keys, GamePadState Pad)[] steps)
    {
        var input = new SetupInput();
        return [.. steps.Select(s => input.Step(new KeyboardState(s.Keys), s.Pad, s.Now))];
    }

    private static GamePadState PadWith(params Buttons[] buttons) => new(default, default, new GamePadButtons(buttons.Aggregate((Buttons)0, (x, y) => x | y)), default);

    [Fact]
    public void AButtonHeldWhileTheScreenOpensConfirmsNothing()
    {
        GamePadState none = default, idle = PadWith(), a = PadWith(Buttons.A);
        // held from the start, reported only after a moment, or a pad seen later with A down
        Assert.All(Steps((5, [Keys.Enter], none), (6, [Keys.Enter], none), (7, [], none)), p => Assert.False(p.Confirm));
        Assert.All(Steps((5, [], none), (5.1, [Keys.Enter], none), (7, [Keys.Enter], none)), p => Assert.False(p.Confirm));
        Assert.All(Steps((5, [], none), (7, [], a), (8, [], a), (9, [], idle)), p => Assert.False(p.Confirm));
        // a press meant for the screen
        Assert.Equal([false, false, true, false], Steps((5, [Keys.Enter], none), (6, [], none), (7, [Keys.Enter], none), (8, [Keys.Enter], none)).Select(p => p.Confirm));
        Assert.Equal([false, false, true], Steps((5, [], none), (6, [], idle), (7, [], a)).Select(p => p.Confirm));
        Assert.True(Steps((5, [], none), (5.1, [Keys.Escape], none))[1].Quit);
        Assert.Equal(new SetupPresses(true, false, false), Steps((5, [], none), (6, [Keys.LeftAlt], none), (7, [Keys.LeftAlt, Keys.Enter], none))[2]);
    }

    private static readonly string[] Folders = ["/home/p/Games", "/home/p/Axelay", "/home/p/.config/Axelay"];

    private sealed class Fake
    {
        public string? Rom;
        public List<string> Rejected = [];
        public Exception? Fail;
        public int Searches, Builds;
        public TaskCompletionSource? Gate;   // set: the build waits until it is completed

        public FirstRunSetup Setup(string? damage = null) => new(Folders,
            _ => { Searches++; return new RomSearchResult(Rom, Rejected); },
            (rom, log) =>
            {
                Builds++;
                log("Building the asset pack from your ROM (once)...");
                Gate?.Task.Wait();
                if (Fail != null) throw Fail;
                log("Pack ready");
            },
            action => Gate == null ? RunNow(action) : Task.Run(action), damage);

        private static Task RunNow(Action action)
        {
            try { action(); return Task.CompletedTask; }
            catch (Exception e) { return Task.FromException(e); }
        }
    }

    private static string Screen(FirstRunSetup s, double now = 0, bool pad = false) => string.Join("\n", s.Rows(now, pad).Select(r => r.Text));

    [Fact]
    public void NoRomShowsTheFoldersAndTheButtons()
    {
        var fake = new Fake();
        var s = fake.Setup();
        s.CheckAgain(0);
        Assert.Equal(FirstRunSetup.Phase.NeedRom, s.State);
        var text = Screen(s);
        foreach (var folder in Folders) Assert.Contains(folder, text);   // in their own letter case
        Assert.Contains("Enter: check again", text);
        Assert.Contains("Esc: quit", text);
        Assert.Contains("A: check again", Screen(s, pad: true));
        Assert.Contains("B: quit", Screen(s, pad: true));
        Assert.Equal(0, fake.Builds);
    }

    [Fact]
    public void AWrongRomIsNamed()
    {
        var fake = new Fake { Rejected = ["/home/p/Axelay/Axelay (Japan).sfc"] };
        var s = fake.Setup();
        s.CheckAgain(0);
        Assert.Contains("Axelay (Japan).sfc", Screen(s));
        Assert.Contains("Not the supported version", Screen(s));
    }

    [Fact]
    public void CheckAgainFindsTheRomBuildsAndStartsAfterTheResultIsShown()
    {
        var fake = new Fake();
        var s = fake.Setup();
        s.CheckAgain(0);
        fake.Rom = "/home/p/Axelay/axelay.sfc";
        s.CheckAgain(5);
        Assert.Equal(2, fake.Searches);
        Assert.Equal(FirstRunSetup.Phase.Building, s.State);
        s.Poll(6);
        Assert.Equal(FirstRunSetup.Phase.Ready, s.State);
        var text = Screen(s, 6);
        Assert.Contains("/home/p/Axelay/axelay.sfc", text);
        Assert.Contains("Pack ready", text);
        Assert.False(s.Finished(6 + FirstRunSetup.ReadySeconds / 2));
        Assert.True(s.Finished(6 + FirstRunSetup.ReadySeconds));
        s.CheckAgain(7);   // nothing more to do once ready
        Assert.Equal(1, fake.Builds);
    }

    [Fact]
    public void TheBuildShowsItsProgressWhileItRuns()
    {
        var fake = new Fake { Rom = "/r/axelay.sfc", Gate = new TaskCompletionSource() };
        var s = fake.Setup();
        s.CheckAgain(10);
        SpinWait.SpinUntil(() => Screen(s, 13).Contains("Building the asset pack"), 5000);
        s.Poll(13);
        Assert.Equal(FirstRunSetup.Phase.Building, s.State);
        var text = Screen(s, 13);
        Assert.Contains("Building the asset pack", text);
        Assert.Contains("3 s", text);
        Assert.DoesNotContain("quit", text);   // no quitting halfway through a build
        s.CheckAgain(14);   // ignored while building
        fake.Gate.SetResult();
        SpinWait.SpinUntil(() => { s.Poll(15); return s.State != FirstRunSetup.Phase.Building; }, 5000);
        Assert.Equal(FirstRunSetup.Phase.Ready, s.State);
        Assert.Equal(1, fake.Builds);
    }

    [Fact]
    public void AFailedBuildShowsWhyAndCanBeTriedAgain()
    {
        var fake = new Fake { Rom = "/r/axelay.sfc", Fail = new Axelay.Convert.PackSetupException("The boot ROM dump was not found.") };
        var s = fake.Setup();
        s.CheckAgain(0);
        s.Poll(1);
        Assert.Equal(FirstRunSetup.Phase.Failed, s.State);
        Assert.Contains("The boot ROM dump was not found.", Screen(s));
        Assert.Contains("check again", Screen(s));
        Assert.False(s.Finished(100));
        fake.Fail = null;
        s.CheckAgain(2);
        s.Poll(3);
        Assert.Equal(FirstRunSetup.Phase.Ready, s.State);
        Assert.Equal(2, fake.Builds);
    }

    [Fact]
    public void ADamagedPackIsBuiltAgainOnlyWhenAsked()
    {
        var fake = new Fake { Rom = "/r/axelay.sfc" };
        var s = fake.Setup("stages/stage3/stage.json is missing.");
        s.Begin(0);
        s.Poll(1);
        Assert.Equal(FirstRunSetup.Phase.Damaged, s.State);
        Assert.Equal((0, 0), (fake.Searches, fake.Builds));   // the old pack is not touched yet
        Assert.Contains("stages/stage3/stage.json is missing.", Screen(s));
        Assert.Contains("Enter: build again", Screen(s));
        Assert.Contains("A: build again", Screen(s, pad: true));
        Assert.Contains("B: quit", Screen(s, pad: true));
        Assert.DoesNotContain("FIRST RUN", Screen(s));
        foreach (var row in s.Rows(0, false))
        {
            Assert.True(row.Text.Length <= FirstRunSetup.Columns, row.Text);
            Assert.All(row.Text, ch => Assert.True(ToastOverlay.CanDrawKeepingCase(ch), $"'{ch}' in {row.Text}"));
        }
        s.CheckAgain(2);
        s.Poll(3);
        Assert.Equal(FirstRunSetup.Phase.Ready, s.State);
        Assert.Equal(1, fake.Builds);
    }

    [Fact]
    public void ADamagedPackWithoutARomSaysWhereToPutIt()
    {
        var s = new Fake().Setup("manifest.json is empty.");
        s.Begin(0);
        s.CheckAgain(1);
        Assert.Equal(FirstRunSetup.Phase.NeedRom, s.State);
        foreach (var folder in Folders) Assert.Contains(folder, Screen(s));
    }

    [Fact]
    public void AFirstRunLooksForTheRomAtOnce()
    {
        var fake = new Fake { Rom = "/r/axelay.sfc" };
        fake.Setup().Begin(0);
        Assert.Equal(1, fake.Builds);
    }

    [Fact]
    public void EveryRowFitsTheScreenAndEveryCharacterHasAGlyph()
    {
        var fake = new Fake { Rejected = ["E:\\Users\\someone with a long name\\CloudDrive\\Documents\\Axelay\\Axelay (Europe) [!].sfc"] };
        var s = new FirstRunSetup(["E:\\Users\\someone with a long name\\CloudDrive - Personal\\Documents\\Axelay_Games\\~roms", "/home/deck/Axelay"],
            _ => new RomSearchResult(null, fake.Rejected), (_, _) => { });
        s.CheckAgain(0);
        foreach (var row in s.Rows(0, pad: false))
        {
            Assert.True(row.Text.Length <= FirstRunSetup.Columns, row.Text);
            Assert.All(row.Text, ch => Assert.True(ToastOverlay.CanDrawKeepingCase(ch), $"'{ch}' in {row.Text}"));
        }
    }

    [Theory]
    [InlineData("short line", 20, new[] { "short line" })]
    [InlineData("one two three four", 9, new[] { "one two", "three", "four" })]
    [InlineData("  /a/very/long/path/name", 10, new[] { "  /a/very/", "  long/pat", "  h/name" })]
    public void WrapSplitsAtSpacesAndInsideLongWords(string text, int width, string[] lines) =>
        Assert.Equal(lines, FirstRunSetup.Wrap(text, width));
}
