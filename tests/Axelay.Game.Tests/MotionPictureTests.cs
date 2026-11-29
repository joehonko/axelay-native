using Axelay.Assets.Pack;
using Axelay.Core.Player;
using Axelay.Core.Stage;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Axelay.Game.Tests;

/// <summary>M16 step 4: the blended view in the renderers. On a top-view stage (1), a side-view stage (2, its boss's mode 7 too) and
/// stage 4, while they play: offsets that are all zero (explicit zero tables and sprite offsets, as a fraction of 1 gives) draw
/// exactly the picture without offsets, at the reference size and a non-whole native size; real offsets (the step before at
/// fraction 0.5) change it, and taking them away again gives the plain picture back (nothing is left behind: switching needs no
/// restart). Real offsets stay within the jump limits. Needs the base pack and a graphics device; skips without either.</summary>
[Collection("Graphics device")]   // one game window at a time (GpuSpriteLayerTests)
public class MotionPictureTests
{
    private static string? PackFolder()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
        {
            var p = Path.Combine(d.FullName, "assets", "base");
            if (File.Exists(Path.Combine(p, "manifest.json"))) return p;
        }
        return null;
    }

    private sealed class Host : Microsoft.Xna.Framework.Game
    {
        public Host() { _ = new GraphicsDeviceManager(this); }
    }

    private static ViewMotion Zeros(StageFrameView v) => new()
    {
        Bg1VLines = new float[224], Bg2HLines = new float[224], Wave = new float[33], Stars = new float[64], Ripple = new float[32], Columns = new float[32],
        Sprites = v.Sprites == null ? null : new Vector2[v.Sprites.Count],
    };

    [SkippableTheory]
    [InlineData("stage1", 0)]
    [InlineData("stage2", 0)]
    [InlineData("stage2", 1)]   // run ahead to the boss: mode 7
    [InlineData("stage4", 0)]
    public void ZeroOffsetsDrawTodaysPicture(string stage, int boss)
    {
        var folder = PackFolder();
        Skip.If(folder == null, "base pack not found: assets/base");
        var pack = Pack.Load(folder!);
        Host host;
        try
        {
            host = new Host();
            ((IGraphicsDeviceManager)host.Services.GetService(typeof(IGraphicsDeviceManager))!).CreateDevice();
        }
        catch (Exception e) when (e is not Xunit.SkipException)
        {
            Skip.If(true, $"no graphics device: {e.Message}");
            return;
        }
        using var _ = host;
        var device = host.GraphicsDevice;
        var s = new StageSession(pack, stage, skipToBoss: boss == 1);
        IStageRenderer? renderer = null;
        IStageRenderer Make() => s.Run.Water != null
            ? new FloodedViewRenderer(device, s, Path.Combine(AppContext.BaseDirectory, "Flooded.mgfxo"))
            : s.SideView ? new SideViewRenderer(device, s, Path.Combine(AppContext.BaseDirectory, "SideView.mgfxo"))
            : new StageRenderer(device, s, Path.Combine(AppContext.BaseDirectory, "Stage.mgfxo"));

        Color[] Picture(StageFrameView view, ViewMotion? motion, int w, int h)
        {
            renderer!.Update(view, motion);
            using var target = renderer.RenderNative(w, h);
            var data = new Color[w * h];
            target.GetData(data);
            return data;
        }

        int compared = 0, moved = 0, spritesMoved = 0;
        StageFrameView? previous = null;
        for (int step = 0; step < 1500; step++)
        {
            var pad = (step & 1) == 0 ? Pad.B : Pad.None;
            pad |= (step / 60 % 4) switch { 0 => Pad.Up, 1 => Pad.Left, 2 => Pad.Down, _ => Pad.Right };
            s.Step(pad);
            if (!s.ShowsStage) { previous = null; continue; }
            var view = s.View();
            renderer ??= Make();
            if (step % 150 == 149 && previous is { } prev)
            {
                foreach (var (w, h) in new[] { (256, 224), (1366, 1195) })
                {
                    var plain = Picture(view, null, w, h);
                    Assert.Equal(plain, Picture(view, Zeros(view), w, h));
                    Assert.Equal(plain, Picture(view, ViewMotion.Build(null, prev, view, 1), w, h));
                    var motion = ViewMotion.Build(null, prev, view, 0.5);
                    Assert.InRange(Math.Abs(motion.Bg1.X), 0, ViewMotion.LayerJump);
                    Assert.All(motion.Sprites ?? [], o => Assert.True(Math.Abs(o.X) <= ViewMotion.SpriteJump && Math.Abs(o.Y) <= ViewMotion.SpriteJump));
                    if (!motion.IsZero && w > 256)
                    {
                        if (!Picture(view, motion, w, h).SequenceEqual(plain)) moved++;
                        Assert.Equal(plain, Picture(view, null, w, h));   // back to the plain picture
                    }
                    spritesMoved += motion.Sprites?.Count(o => o != Vector2.Zero) ?? 0;
                    compared++;
                }
            }
            previous = view;
        }
        renderer?.Dispose();
        Assert.True(compared >= 6, $"{stage}: only {compared} pictures compared");
        Assert.True(moved > 0, $"{stage}: the offsets never moved the picture");
        Assert.True(spritesMoved > 0, $"{stage}: no sprite was matched between steps");
    }
}
