using Axelay.Assets.Pack;
using Axelay.Core.Flow;
using Axelay.Core.Objects;
using Axelay.Core.Player;

namespace Axelay.Game;

/// <summary>The title's and the demos' data from the pack as the Core takes them (M6 step 5; null for a pack without them).</summary>
public static class FlowData
{
    public static TitleTables? Title(Pack pack)
    {
        if (pack.TitleFlyIn() is not { } flyIn) return null;
        var palette = pack.ReadJson<PaletteFile>(pack.Screen("title").Palette);
        return new([.. palette.Raw.Select(c => (ushort)c)], [.. flyIn.Sparkles.Select(b => (byte)b)],
            [.. flyIn.Gold.Select(x => new SpritePiece((sbyte)x[0], (sbyte)x[1], (ushort)x[2]))]);
    }

    public static IReadOnlyList<ushort>? LogoPalette(Pack pack) =>
        pack.Logo() == null ? null : [.. pack.ReadJson<PaletteFile>(pack.Screen("logo").Palette).Raw.Select(c => (ushort)c)];

    public static IReadOnlyList<LogoLoad>? LogoLoads(Pack pack) =>
        pack.Logo() is { } l ? [.. l.RowLoads.Select(r => new LogoLoad(r.Number, r.FirstColour, [.. r.Colours.Select(c => (ushort)c)]))] : null;

    public static IReadOnlyList<DemoRecording>? Demos(Pack pack) =>
        pack.Demos() is { } d
            ? [.. d.Demos.Select(r => new DemoRecording(r.Stage, r.RapidFire, r.Difficulty, (ushort)r.Random, (ushort)r.Clock,
                [.. r.Slots.Select(s => (ushort)s)], [.. r.Input.Select(p => ((Pad)p[0], p[1]))]))]
            : null;
}

/// <summary>The intro story's tables from the pack (M6 step 7; null for a pack without them).</summary>
public static class IntroData
{
    public static IntroTables? Tables(Pack pack)
    {
        if (pack.Intro() is not { } f) return null;
        IReadOnlyList<ushort> U(IEnumerable<int> c) => [.. c.Select(x => (ushort)x)];
        return new IntroTables(
            [.. f.Scenes.Select(s => new IntroScene(s.Name, [.. s.PaletteLoads.Select(l => new IntroColours(l.Into == "live", l.FirstColour, U(l.Colours)))],
                s.Mode, s.Main, s.Sub, s.Math))],
            U(f.StartTarget), [.. f.CityLights.Select(U)], U(f.PlanetBlue), U(f.PlanetRed), U(f.PlanetDark), U(f.CloudFade),
            [.. f.CloudColours.Select(U)], [.. f.CloudScript.Select(e => (e[0], e[1]))],
            f.Frames.ToDictionary(p => System.Convert.ToInt32(p.Key[4..], 16),
                p => (IReadOnlyList<SpritePiece>)[.. p.Value.Select(x => new SpritePiece((sbyte)x[0], (sbyte)x[1], (ushort)x[2]))]),
            ContinueData.Tables(pack.ContinueCountdown()));
    }
}

/// <summary>The ending's tables from the pack (M6 step 8; null for a pack without them).</summary>
public static class EndingData
{
    public static EndingTables? Tables(Pack pack, MotionTables motion)
    {
        if (pack.Ending() is not { } f) return null;
        IReadOnlyList<ushort> U(IEnumerable<int> c) => [.. c.Select(x => (ushort)x)];
        IReadOnlyDictionary<int, IReadOnlyList<SpritePiece>> Frames(SortedDictionary<string, List<int[]>> frames) =>
            frames.ToDictionary(p => System.Convert.ToInt32(p.Key[4..], 16),
                p => (IReadOnlyList<SpritePiece>)[.. p.Value.Select(x => new SpritePiece((sbyte)x[0], (sbyte)x[1], (ushort)x[2]))]);
        return new EndingTables(
            [.. f.Scenes.Select(s => new IntroScene(s.Name, [.. s.PaletteLoads.Select(l => new IntroColours(l.Into == "live", l.FirstColour, U(l.Colours)))],
                s.Mode, s.Main, s.Sub, s.Math))],
            U(f.ShipColours), [.. f.PilotText.Select(e => (e[0], e[1]))], [.. f.StaffPages.Select(p => (IReadOnlyList<int>)p)], f.HardText, f.EasyText,
            U(f.StaffColours), U(f.StaffColours2), U(f.StarColours), U(f.EarthColours), f.MatrixAngles, f.MatrixIndices, f.MatrixTable,
            Frames(f.Frames), Frames(f.SmallFrames), motion);
    }

    /// <summary>The motion tables from the pack's tables.json.</summary>
    public static MotionTables Motion(Pack pack)
    {
        var t = pack.Tables()!;
        return new MotionTables(t.SineE129, t.SineE329, t.SineE529, t.Perspective);
    }
}
