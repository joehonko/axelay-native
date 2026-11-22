using Axelay.Assets.Pack;
using Axelay.Assets.Png;
using Axelay.Core.Flow;
using Axelay.Core.Player;

namespace Axelay.Game;

/// <summary>Picture checks of the menu screens (M6 step 4), composed on the CPU and saved as PNG (compare with tools/analysis/shot-compare.cs).</summary>
public static class MenuShots
{
    /// <summary>The weapon select of <paramref name="stage"/> (0-5) after one step per pad, the last at <paramref name="clock"/>, brightness 11.</summary>
    public static void Weapon(Pack pack, int stage, ushort clock, string output, IEnumerable<string> pads)
    {
        var screen = new WeaponSelectScreen(WeaponSelectData.Tables(pack.WeaponSelection())) { GlowKey = 1 };
        screen.SetUp(stage);
        var list = pads.DefaultIfEmpty("-").ToList();
        for (int i = 0; i < list.Count; i++)
            screen.Step(Parse(list[i]), (ushort)(clock - (list.Count - 1 - i)), new ButtonMap());
        var picture = new WeaponSelectPicture(pack);
        picture.Paint(screen.View(11));
        Save(picture.Picture, output);
    }

    /// <summary>The continue screen at <paramref name="frame"/> of a log-flow.lua run without input (the gameover run): the flow starts at
    /// the run's first step in mode 7 sub-state 4 with its s row (clock, random state, $1E60) and the given scores (BCD), and steps on.</summary>
    public static void Continue(Pack pack, string flowCsv, int frame, uint score, uint hiScore, string output)
    {
        var rows = File.ReadLines(flowCsv).Where(l => l.StartsWith("s,")).Select(l => l.Split(',')).ToList();
        int Hex(string[] r, int i) => System.Convert.ToInt32(r[i], 16);
        var first = rows.First(r => Hex(r, 3) == 7 && Hex(r, 4) == 4);
        var progress = new Axelay.Core.Stage.GameProgress(Hex(first, 9), Hex(first, 10)) { HiScore = hiScore };
        progress.RestoreScore(score);
        var flow = new GameFlow(_ => throw new InvalidOperationException("no play here"), WeaponSelectData.Tables(pack.WeaponSelection()),
            ContinueData.Tables(pack.ContinueCountdown()), at: new FlowState(FlowMode.Continue, 4, (ushort)Hex(first, 2), (ushort)Hex(first, 5),
                (ushort)Hex(first, 6), (ushort)Hex(first, 11), (ushort)Hex(first, 12), (ushort)Hex(first, 13)), progress: progress);
        int steps = rows.Count(r => int.Parse(r[1]) >= int.Parse(first[1]) && int.Parse(r[1]) < frame);
        for (int i = 0; i < steps; i++) flow.Step(Pad.None);
        var picture = new ContinuePicture(pack);
        picture.Paint(flow.ContinueScreen);
        Save(picture.Picture, output);
    }

    /// <summary>The logo, intro (M6 step 7), title or set-up screen at <paramref name="frame"/> of a log-flow.lua run with the step-5 s rows: the flow starts at
    /// the last screen set-up (logo, title or set-up screen at sub-state 0) before the frame with that row's state and settings, and steps on
    /// with the run's pads.</summary>
    public static void Flow(Pack pack, string flowCsv, int frame, string output)
    {
        var rows = File.ReadLines(flowCsv).Where(l => l.StartsWith("s,")).Select(l => l.Split(',')).ToList();
        int Hex(string[] r, int i) => System.Convert.ToInt32(r[i], 16);
        if (rows.LastOrDefault(r => int.Parse(r[1]) <= frame) is { } last && Hex(last, 3) == (int)FlowMode.Ending)
        {
            Ending(pack, flowCsv, rows, frame, output);
            return;
        }
        int at = rows.FindLastIndex(r => int.Parse(r[1]) <= frame && Hex(r, 4) == 0 && Hex(r, 3) is 0 or 1 or 0x0A);
        if (at < 0) throw new InvalidDataException("no logo, title or set-up screen set-up before that frame");
        var first = rows[at];
        var flow = new GameFlow(_ => throw new InvalidOperationException("no play here"), WeaponSelectData.Tables(pack.WeaponSelection()),
            ContinueData.Tables(pack.ContinueCountdown()), at: new FlowState((FlowMode)Hex(first, 3), 0, (ushort)Hex(first, 2), (ushort)Hex(first, 5),
                (ushort)Hex(first, 6), (ushort)Hex(first, 11), (ushort)Hex(first, 12), (ushort)Hex(first, 13)),
            progress: new Axelay.Core.Stage.GameProgress(Hex(first, 9), Hex(first, 10)), lastPad: at > 0 ? (Pad)Hex(rows[at - 1], 7) : Pad.None,
            title: FlowData.Title(pack), demos: FlowData.Demos(pack), logoPalette: FlowData.LogoPalette(pack), logoLoads: FlowData.LogoLoads(pack),
            intro: IntroData.Tables(pack));
        for (int i = 0; i < 8; i++) flow.Options.Values[i] = Hex(first, 32 + i);
        for (int k = at + 1; k < rows.Count && int.Parse(rows[k][1]) <= frame; k++) flow.Step((Pad)Hex(rows[k - 1], 7));
        if (flow.Mode == FlowMode.Intro)
        {
            var intro = new IntroPicture(pack);
            if (flow.StepBlanks) Array.Fill(intro.Texels, Microsoft.Xna.Framework.Color.Black); else intro.Paint(flow.Intro!);
            Save(intro.Texels, output);
            return;
        }
        MenuPicture picture;
        if (flow.Mode == FlowMode.Options) { var p = new SetupPicture(pack); p.Paint(flow.Setup); picture = p.Picture; }
        else if (flow.Mode == FlowMode.Title) { var p = new TitlePicture(pack); p.Paint(flow.Title!, false); picture = p.Picture; }
        else if (flow.Mode == FlowMode.Logo) { var p = new LogoPicture(pack); p.Paint(flow.Logo); picture = p.Picture; }
        else throw new InvalidDataException($"the flow is in {flow.Mode} at that frame ");
        Save(picture, output);
    }

    /// <summary>The ending (M6 step 8) at <paramref name="frame"/> of a log-flow.lua run with AXELAY_ENDING_ROWS (captures/ending-20261117): the
    /// flow starts at stage 6's clear (mode $0B) with LEVEL and the level of the ending's first step, takes the colours the last stage leaves from
    /// the c/t rows after the set-up step (as the replay does) and steps on.</summary>
    private static void Ending(Pack pack, string flowCsv, List<string[]> rows, int frame, string output)
    {
        int Hex(string[] r, int i) => System.Convert.ToInt32(r[i], 16);
        var lines = File.ReadLines(flowCsv).Select(l => l.Split(',')).ToList();
        int at = rows.FindIndex(r => Hex(r, 3) == (int)FlowMode.StageClear);
        var first = rows[at];
        var start = rows.First(r => Hex(r, 3) == (int)FlowMode.Ending);
        var level = lines.First(l => l[0] == "e" && l[1] == start[1]);
        var t = pack.Tables()!;
        var flow = new GameFlow(_ => throw new InvalidOperationException("no play here"), WeaponSelectData.Tables(pack.WeaponSelection()),
            ContinueData.Tables(pack.ContinueCountdown()), at: new FlowState(FlowMode.StageClear, 0, (ushort)Hex(first, 2), (ushort)Hex(first, 5),
                (ushort)Hex(first, 6), (ushort)Hex(first, 11), (ushort)Hex(first, 12), (ushort)Hex(first, 13)),
            progress: new Axelay.Core.Stage.GameProgress(Hex(first, 9), Hex(first, 10)),
            ending: EndingData.Tables(pack, new Axelay.Core.Objects.MotionTables(t.SineE129, t.SineE329, t.SineE529, t.Perspective)));
        for (int i = 0; i < 8; i++) flow.Options.Values[i] = Hex(start, 32 + i);
        flow.Difficulty = System.Convert.ToInt32(level[10], 16);
        bool kept = false;
        for (int k = at + 1; k < rows.Count && int.Parse(rows[k][1]) <= frame; k++)
        {
            flow.Step((Pad)Hex(rows[k - 1], 7));
            if (kept || flow.Mode != FlowMode.Ending || flow.Sub != 1) continue;
            ushort[] Row(string kind) => lines.Last(l => l[0] == kind && int.Parse(l[1]) <= int.Parse(rows[k][1])) is var r
                ? [.. Enumerable.Range(0, 256).Select(i => (ushort)System.Convert.ToInt32(r[2].Substring(4 * i + 2, 2) + r[2].Substring(4 * i, 2), 16))] : [];
            flow.EndingLogic!.KeepColours(Row("c"), Row("t"));
            kept = true;
        }
        var picture = new IntroPicture(pack, ending: true);
        if (flow.StepBlanks || flow.Ending is not { } view) Array.Fill(picture.Texels, Microsoft.Xna.Framework.Color.Black); else picture.Paint(view);
        Save(picture.Texels, output);
    }

    /// <summary>The ending as the window's --ending starts it (a new game's state at stage 6's clear, default settings, level <paramref name="level"/>),
    /// after <paramref name="steps"/> steps without input.</summary>
    public static void EndingSteps(Pack pack, int level, int steps, string output)
    {
        var t = pack.Tables()!;
        var flow = new GameFlow(_ => throw new InvalidOperationException("no play here"), WeaponSelectData.Tables(pack.WeaponSelection()),
            ContinueData.Tables(pack.ContinueCountdown()),
            ending: EndingData.Tables(pack, new Axelay.Core.Objects.MotionTables(t.SineE129, t.SineE329, t.SineE529, t.Perspective)));
        flow.Options.Level = Math.Min(level, 2);
        flow.StartAtEnding();
        flow.Difficulty = level;
        for (int i = 0; i < steps; i++) flow.Step(Pad.None);
        var picture = new IntroPicture(pack, ending: true);
        if (flow.StepBlanks || flow.Ending is not { } view) Array.Fill(picture.Texels, Microsoft.Xna.Framework.Color.Black); else picture.Paint(view);
        Save(picture.Texels, output);
    }

    public static Pad Parse(string pad) =>
        pad == "-" ? Pad.None : pad.Split('+').Aggregate(Pad.None, (p, name) => p | Enum.Parse<Pad>(name, ignoreCase: true));

    public static void Save(MenuPicture picture, string path) => Save(picture.Texels, path);

    public static void Save(Microsoft.Xna.Framework.Color[] texels, string path)
    {
        var argb = texels.Select(c => unchecked((int)0xFF000000) | c.R << 16 | c.G << 8 | c.B).ToArray();
        PngCodec.Save(path, PngImage.CreateArgb(MenuPicture.Width, MenuPicture.Height, argb));
        Console.WriteLine($"picture written to {path}");
    }
}
