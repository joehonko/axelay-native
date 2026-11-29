using Axelay.Assets.Pack;
using Axelay.Core.Player;
using Axelay.Core.Stage;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Axelay.Game.Tests;

/// <summary>M16 step 5 probe (skipped unless AXELAY_MOTION_PROBE names an output folder): plays a stage firing and moving, and saves
/// the native picture at fraction 0.5 (blended) and without offsets every few steps, to look at the blended sprites by eye.
/// AXELAY_MOTION_STAGE picks the stage (default stage1).</summary>
[Collection("Graphics device")]
public class MotionProbe
{
    private sealed class Host : Microsoft.Xna.Framework.Game
    {
        public Host() { _ = new GraphicsDeviceManager(this); }
    }

    [SkippableFact]
    public void Pictures()
    {
        var output = Environment.GetEnvironmentVariable("AXELAY_MOTION_PROBE");
        Skip.If(string.IsNullOrEmpty(output), "probe: set AXELAY_MOTION_PROBE to an output folder");
        string? folder = null;
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null && folder == null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, "assets", "base", "manifest.json"))) folder = Path.Combine(d.FullName, "assets", "base");
        Skip.If(folder == null, "no pack");
        var pack = Pack.Load(folder!);
        using var host = new Host();
        ((IGraphicsDeviceManager)host.Services.GetService(typeof(IGraphicsDeviceManager))!).CreateDevice();
        var device = host.GraphicsDevice;
        string stage = Environment.GetEnvironmentVariable("AXELAY_MOTION_STAGE") ?? "stage1";
        var s = new StageSession(pack, stage);
        IStageRenderer? renderer = null;
        Directory.CreateDirectory(output!);
        var views = new List<StageFrameView>();
        var log = new List<string>();
        int last = int.TryParse(Environment.GetEnvironmentVariable("AXELAY_MOTION_STEPS"), out var l) ? l : 1300;
        for (int step = 0; step < last; step++)
        {
            var pad = (step & 1) == 0 ? Pad.B : Pad.None;
            pad |= (step / 50 % 4) switch { 0 => Pad.Up, 1 => Pad.Left, 2 => Pad.Down, _ => Pad.Right };
            s.Step(pad);
            if (!s.ShowsStage) { views.Clear(); continue; }
            var view = s.View();
            views.Add(view);
            if (views.Count > 3) views.RemoveAt(0);
            renderer ??= s.Run.Water != null
                ? new FloodedViewRenderer(device, s, Path.Combine(AppContext.BaseDirectory, "Flooded.mgfxo"))
                : s.SideView ? new SideViewRenderer(device, s, Path.Combine(AppContext.BaseDirectory, "SideView.mgfxo"))
                : new StageRenderer(device, s, Path.Combine(AppContext.BaseDirectory, "Stage.mgfxo"));
            int every = int.TryParse(Environment.GetEnvironmentVariable("AXELAY_MOTION_EVERY"), out var e) ? e : 100;
            if (step % every != every - 1 || views.Count < 3) continue;
            var motion = ViewMotion.Build(views[0], views[1], views[2], 0.5);
            foreach (var (name, m) in new[] { ("plain", ViewMotion.None), ("half", motion) })
            {
                renderer.Update(view, m);
                using var target = renderer.RenderNative(1280, 1120);
                using var file = File.Create(Path.Combine(output!, $"{stage}-{step}-{name}.png"));
                target.SaveAsPng(file, 1280, 1120);
            }
            var sprites = view.Sprites ?? [];
            var owners = view.SpriteOwners ?? [];
            for (int i = 0; i < sprites.Count; i++)
                log.Add($"{step} {i} {owners[i]} x {sprites[i].X} y {sprites[i].Y} large {sprites[i].Large} off {(motion.Sprites is { } o ? o[i] : Vector2.Zero)}");
        }
        File.WriteAllLines(Path.Combine(output!, $"{stage}-sprites.txt"), log);
        renderer?.Dispose();
    }
}
