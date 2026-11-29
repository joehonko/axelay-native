using Axelay.Assets.Pack;
using Axelay.Core.Objects;
using Axelay.Core.Player;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Axelay.Game.Tests;

/// <summary>M16 step 3: the sprite layer drawn on the graphics card (<see cref="GpuSpriteLayer"/>) at 256x224 with no offsets
/// equals the processor's <see cref="SpriteLayer.Paint"/> pixel for pixel: on every stage while it plays (top view 1, 3, 5,
/// side view 2, 6, stage 4) and on hand-made entries for the edge rules (X past 255 and left of the screen, rows wrapping at
/// 256, flips, large sprites, tile numbers wrapping in the page, the first sprite winning over later ones). Needs the base
/// pack and a graphics device (a hidden window); skips without either.</summary>
[Collection("Graphics device")]   // one game window at a time: two at once crash the test host (M16 step 4)
public class GpuSpriteLayerTests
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

    [SkippableFact]
    public void TheGpuLayerEqualsTheCpuLayerOnEveryStageAndTheEdgeRules()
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
        string shader = Path.Combine(AppContext.BaseDirectory, "Sprites.mgfxo");
        var got = new Color[SpriteLayer.Width * SpriteLayer.Lines];

        int Compare(SpriteLayer cpu, GpuSpriteLayer gpu, string what)
        {
            var target = (RenderTarget2D)gpu.Render(SpriteLayer.Width, SpriteLayer.Lines);
            device.SetRenderTarget(null);
            target.GetData(got);
            int shown = 0;
            for (int i = 0; i < got.Length; i++)
            {
                if (got[i] != cpu.Texels[i])
                    Assert.Fail($"{what}: pixel ({i % SpriteLayer.Width}, {i / SpriteLayer.Width}) GPU {got[i]} CPU {cpu.Texels[i]}");
                if (got[i].A != 0) shown++;
            }
            return shown;
        }

        // every stage while it plays: fire on every other step, the ship moving up and down and side to side
        long totalShown = 0;
        for (int n = 1; n <= 6; n++)
        {
            var s = new StageSession(pack, $"stage{n}");
            string name = $"stage{n}";
            SpriteLayer? cpu = null;
            GpuSpriteLayer? gpu = null;
            int checkedViews = 0;
            for (int step = 0; step < 2400 && s.Name == name; step++)
            {
                var pad = (step & 1) == 0 ? Pad.B : Pad.None;
                pad |= (step / 90 % 4) switch { 0 => Pad.Up, 1 => Pad.Left, 2 => Pad.Down, _ => Pad.Right };
                s.Step(pad);
                if (step % 23 != 0 || !s.ShowsStage) continue;
                if (cpu == null || gpu == null)
                {
                    var loadout = SpriteLayer.LoadoutOf(s.Run.Weapons.Slots);
                    cpu = new SpriteLayer(pack, s.Stage, loadout);
                    gpu = new GpuSpriteLayer(device, new SpriteLayer(pack, s.Stage, loadout), shader);
                }
                var view = s.View();
                cpu.Paint(view.Sprites, view.ShipFrame, view.EnemyTileFrame, view.TileLoads);
                gpu.Update(view.Sprites, view.ShipFrame, view.EnemyTileFrame, view.TileLoads);
                totalShown += Compare(cpu, gpu, $"{name} step {step}");
                checkedViews++;
            }
            gpu?.Dispose();
            Assert.True(checkedViews > 20, $"{name}: only {checkedViews} views checked");
        }
        Assert.True(totalShown > 100_000, $"few sprite pixels shown: {totalShown}");

        // the edge rules on hand-made entries (stage 1's page)
        {
            var s = new StageSession(pack, "stage1");
            for (int i = 0; i < 1000 && !s.ShowsStage; i++) s.Step((i & 1) == 0 ? Pad.B : Pad.None);   // through the weapon select
            var loadout = SpriteLayer.LoadoutOf(s.Run.Weapons.Slots);
            var cpu = new SpriteLayer(pack, s.Stage, loadout);
            using var gpu = new GpuSpriteLayer(device, new SpriteLayer(pack, s.Stage, loadout), shader);
            var rng = new Random(16);
            for (int round = 0; round < 40; round++)
            {
                var entries = new List<OamEntry>
                {
                    new(250, 100, 0x3100 | 0x8F, true),             // X past the right edge, the tile column wrapping in the page
                    new(500, 60, 0x3E00 | 0x40, true),              // X 500 = 12 pixels left of the screen
                    new(260, 60, 0x2000 | 0x41, false),             // X 260: fully off screen to the left
                    new(40, 220, 0xF000 | 0xF2, true),              // rows 220-235: the last four show, the rest are below the picture
                    new(80, 250, 0x7000 | 0x13, true),              // rows 250-265: wrap to picture rows 0-9
                    new(120, 255, 0xB000 | 0x1FF, true),            // tile 511 large: the row wraps past the page's end
                    new(30, 30, 0x4000 | 0x44, true), new(34, 34, 0x8000 | 0x44, true),   // flips, the first wins where they overlap
                    new(34, 30, 0xC000 | 0x0A, false), new(30, 34, 0x0000 | 0x0A, false),
                };
                for (int i = 0; i < 100; i++)
                    entries.Add(new OamEntry(rng.Next(512), rng.Next(256), (ushort)rng.Next(0x10000), rng.Next(2) == 1));
                cpu.Paint(entries, 1 + round % 6, round % 4);
                gpu.Update(entries, 1 + round % 6, round % 4);
                Compare(cpu, gpu, $"hand-made round {round}");
            }
        }
    }
}
