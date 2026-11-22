using Axelay.Core.Flow;
using Axelay.Core.Objects;
using Axelay.Core.Player;
using Axelay.Core.Stage;

namespace Axelay.Core.Tests.Replay;

/// <summary>
/// M6 step 7: the intro story from power-on against captures/intro-20261117/poweron (log-flow.lua with AXELAY_INTRO_ROWS: the s rows and per
/// step the x rows, the shown palette (c), the target (t) and the sprite buffer (b) when they change). Skips without the capture.
/// </summary>
public partial class FlowReplayTests
{
    /// <summary>The intro's tables from the base pack.</summary>
    public static IntroTables IntroTables()
    {
        var f = BasePack().Intro()!;
        IReadOnlyList<ushort> U(IEnumerable<int> c) => [.. c.Select(x => (ushort)x)];
        return new IntroTables(
            [.. f.Scenes.Select(s => new IntroScene(s.Name, [.. s.PaletteLoads.Select(l => new IntroColours(l.Into == "live", l.FirstColour, U(l.Colours)))],
                s.Mode, s.Main, s.Sub, s.Math))],
            U(f.StartTarget), [.. f.CityLights.Select(U)], U(f.PlanetBlue), U(f.PlanetRed), U(f.PlanetDark), U(f.CloudFade),
            [.. f.CloudColours.Select(U)], [.. f.CloudScript.Select(e => (e[0], e[1]))],
            f.Frames.ToDictionary(p => Convert.ToInt32(p.Key[4..], 16),
                p => (IReadOnlyList<SpritePiece>)[.. p.Value.Select(x => new SpritePiece((sbyte)x[0], (sbyte)x[1], (ushort)x[2]))]),
            ContinueTables());
    }

    private const string IntroRun = "intro-20261117/poweron/flow.csv";

    /// <summary>poweron: from the first step through the logo and the whole intro (34 sub-states, 5,751 steps over 5,951 frames) to the title's first step:
    /// mode, sub-state, $36, $D6, $56, $0E00-$0E10, $1E00, the scrolls $1E20-$1E26, $0E0A-$0E0E, the shown palette and the target (all 256
    /// colours) and the sprite buffer, every step.</summary>
    [SkippableFact]
    public void PowerOnRunsTheIntro()
    {
        var file = Path.Combine(ShipCapture.RepoRoot(), "captures", IntroRun);
        Skip.IfNot(File.Exists(file), $"no captures/{IntroRun} (M6 step 7, captures/intro-20261117/run.sh)");
        var lines = File.ReadLines(file).Select(l => l.TrimEnd().Split(',')).ToList();
        var rows = lines.Where(f => f[0] == "s").Select(f =>
        {
            ushort H(int i) => Convert.ToUInt16(f[i], 16);
            return new FlowRow(int.Parse(f[1]), H(2), H(3), H(4), H(5), H(6), (Pad)H(7), H(9), H(10), H(11), H(12), H(13))
            { More = [.. Enumerable.Range(15, 28).Select(i => (int)H(i))] };
        }).ToList();
        // per frame: the x row, and the c/t/b rows (state at that step's entry, logged only when changed)
        var x = lines.Where(f => f[0] == "x").ToDictionary(f => int.Parse(f[1]), f => f.Skip(2).Select(v => Convert.ToInt32(v, 16)).ToArray());
        var changes = lines.Where(f => f[0] is "c" or "t" or "b").Select(f => (Kind: f[0], Frame: int.Parse(f[1]), Data: f.Skip(2).ToArray())).ToList();

        var first = rows[0];
        var flow = new GameFlow(MakeRun, WeaponTables(), ContinueTables(), sound: SoundCapture.Tables(), at: new FlowState((FlowMode)first.Mode, first.Sub, first.Step, first.Clock,
            first.Random, first.Timer ?? 0, first.Slot ?? 0, first.Fade ?? 0), progress: new GameProgress(first.Continues!.Value, first.Stage!.Value),
            title: TitleTables(), demos: DemoTables(), logoPalette: LogoPalette(), logoLoads: LogoLoads(), intro: IntroTables());
        for (int i = 0; i < 8; i++) flow.Options.Values[i] = first.More![17 + i];

        int ci = 0;
        string[]? shown = null, target = null, sprites = null;
        int introSteps = 0;
        var (failures, steps, seen) = Replay(flow, rows, until: (int)FlowMode.Title, more: (r, f, check) =>
        {
            while (ci < changes.Count && changes[ci].Frame <= r.Frame)
            {
                var c = changes[ci++];
                if (c.Kind == "c") shown = c.Data; else if (c.Kind == "t") target = c.Data; else sprites = c.Data;
            }
            if (r.Mode != (int)FlowMode.Intro || f.Mode != FlowMode.Intro || r.Sub == 0) return;   // sub-state 0: the state the logo left
            introSteps++;
            var intro = f.IntroLogic!;
            var view = f.Intro!;
            var m = r.More!;
            var k = intro.Counters;
            check("$0E04", m[0], k.E04);
            check("$0E06", m[1], k.E06);
            check("$0E08", m[2], k.E08);
            check("$1E00", m[3], f.Brightness);
            check("$1E20", m[4], view.Bg1H);
            check("$1E22", m[5], view.Bg1V);
            check("$1E24", m[6], view.Bg2H);
            check("$1E26", m[7], view.Bg2V);
            var xr = x[r.Frame];
            check("$0E0A", xr[0], k.E0A);
            check("$0E0C", xr[1], k.E0C);
            check("$0E0E", xr[2], 4 * k.E0E);
            CheckColours("shown colour", shown, view.Palette, check);
            CheckColours("target colour", target, intro.Target, check);
            CheckSprites(sprites, view.Sprites, check);
        }, soundRun: "poweron");
        Assert.True(failures.Count == 0, $"{failures.Count} differences in {steps} steps:\n{string.Join("\n", failures)}");
        Assert.Equal(34, seen.Count(s => s.Item1 == (int)FlowMode.Intro));
        Assert.Equal(FlowMode.Title, flow.Mode);
        Assert.True(introSteps >= 5750, $"only {introSteps} intro steps");
    }

    private static void CheckColours(string what, string[]? row, IReadOnlyList<ushort> port, Action<string, int?, int> check)
    {
        if (row == null) return;
        var hex = row[0];
        for (int i = 0; i < 256; i++)
        {
            int c = Convert.ToInt32(hex.Substring(4 * i + 2, 2) + hex.Substring(4 * i, 2), 16);
            if (c != port[i]) { check($"{what} {i}", c, port[i]); return; }
        }
    }

    // b row: 128 sprites of 4 bytes (X, Y, tile, attributes), then the high table (2 bits each: X bit 8, large)
    private static void CheckSprites(string[]? row, IReadOnlyList<OamEntry> port, Action<string, int?, int> check)
    {
        if (row == null) return;
        string low = row[0], high = row[1];
        int Byte(string s, int i) => Convert.ToInt32(s.Substring(2 * i, 2), 16);
        for (int i = 0; i < 128; i++)
        {
            int bits = Byte(high, i / 4) >> (2 * (i % 4)) & 3;
            int xx = Byte(low, 4 * i) | (bits & 1) << 8, y = Byte(low, 4 * i + 1), word = Byte(low, 4 * i + 2) | Byte(low, 4 * i + 3) << 8;
            if (i < port.Count)
            {
                var p = port[i];
                if (xx != p.X || y != p.Y || word != p.Word || (bits & 2) != 0 != p.Large)
                {
                    check($"sprite {i} (X, Y, word, large)", xx << 20 | y << 12 | (bits & 2) << 10, p.X << 20 | p.Y << 12 | (p.Large ? 2 : 0) << 10);
                    check($"sprite {i} word", word, p.Word);
                    return;
                }
            }
            else if (bits != 1 && y < 0xE0)
            {
                check($"sprite {i} (shown in the original, not drawn by the port: X, Y)", xx << 8 | y, 0);
                return;
            }
        }
    }
}
