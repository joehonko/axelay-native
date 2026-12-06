using Axelay.Assets.Pack;
using Axelay.Core.Player;
using Axelay.Core.Stage;

namespace Axelay.Game.Tests;

/// <summary>M18 probe (skipped unless AXELAY_BOSS7_PROBE names an output file): runs to stage 2's boss and logs, per step, the
/// mode-7 values and whether smooth motion gives it offsets, to see where the blending drops out.</summary>
public class Mode7BossProbe
{
    [SkippableFact]
    public void Log()
    {
        var output = Environment.GetEnvironmentVariable("AXELAY_BOSS7_PROBE");
        Skip.If(string.IsNullOrEmpty(output), "probe: set AXELAY_BOSS7_PROBE to an output file");
        string? folder = null;
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null && folder == null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, "assets", "base", "manifest.json"))) folder = Path.Combine(d.FullName, "assets", "base");
        Skip.If(folder == null, "no pack");
        var s = new StageSession(Pack.Load(folder!), "stage2", skipToBoss: true);
        var views = new List<StageFrameView>();
        var log = new List<string>();
        for (int step = 0; step < 1500; step++)
        {
            s.Step((step & 1) == 0 ? Pad.B : Pad.None);
            if (!s.ShowsStage) { views.Clear(); continue; }
            var v = s.View();
            views.Add(v);
            if (views.Count > 3) views.RemoveAt(0);
            var m = v.Side?.Mode7;
            if (m == null) continue;
            var mo = views.Count == 3 ? ViewMotion.Build(views[0], views[1], views[2], 0.5) : null;
            var mx = m.Matrix;
            log.Add($"{step} split {m.Split} A {mx.A} B {mx.B} C {mx.C} D {mx.D} c {m.CentreX},{m.CentreY} s {m.ScrollX},{m.ScrollY} motionZero {(mo == null ? "none" : mo.Mode7.IsZero.ToString())}");
        }
        File.WriteAllLines(output!, log);
    }
}
