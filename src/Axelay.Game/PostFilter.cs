using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Axelay.Game;

/// <summary>The display filters (M9 step 3), cycled with F7. Off is the plain picture, drawn exactly as before.</summary>
public enum DisplayFilter { Off, SharpBilinear, Scanlines, ShadowMask, Bloom, Grade, Crt }

public static class DisplayFilters
{
    public static string Label(DisplayFilter f) => f switch
    {
        DisplayFilter.Off => "off",
        DisplayFilter.SharpBilinear => "sharp bilinear",
        DisplayFilter.Scanlines => "scanlines",
        DisplayFilter.ShadowMask => "shadow mask",
        DisplayFilter.Bloom => "soft bloom",
        DisplayFilter.Grade => "colour grade",
        _ => "CRT (all of them)",
    };

    public static DisplayFilter Next(DisplayFilter f, int step = 1)
    {
        int n = Enum.GetValues<DisplayFilter>().Length;
        return (DisplayFilter)(((int)f + step + n) % n);
    }
}

/// <summary>
/// The filter pass: the scene is drawn into a 4x target (1024 x 896) with <see cref="Begin"/>, then <see cref="End"/> draws that
/// to the window through Post.fx inside the picture's rectangle.
/// </summary>
public sealed class PostFilter : IDisposable
{
    public const int Factor = 4;
    private readonly GraphicsDevice _device;
    private readonly Effect _effect;
    private readonly SpriteBatch _batch;
    private readonly RenderTarget2D _target;

    public PostFilter(GraphicsDevice device, string shaderPath, int width, int height)
    {
        _device = device;
        _effect = new Effect(device, File.ReadAllBytes(shaderPath));
        _batch = new SpriteBatch(device);
        _target = new RenderTarget2D(device, width * Factor, height * Factor);
    }

    public Rectangle TargetArea => new(0, 0, _target.Width, _target.Height);

    public void Begin()
    {
        _device.SetRenderTarget(_target);
        _device.Clear(Color.Black);
    }

    public void End(DisplayFilter filter, Rectangle area, int width, int height)
    {
        _device.SetRenderTarget(null);
        _device.Clear(Color.Black);
        bool all = filter == DisplayFilter.Crt;
        void Set(string name, bool on) => _effect.Parameters[name].SetValue(on ? 1f : 0f);
        Set("UseSharp", all || filter == DisplayFilter.SharpBilinear);
        Set("UseScan", all || filter == DisplayFilter.Scanlines);
        Set("UseMask", all || filter == DisplayFilter.ShadowMask);
        Set("UseBloom", all || filter == DisplayFilter.Bloom);
        Set("UseGrade", all || filter == DisplayFilter.Grade);
        _effect.Parameters["SrcSize"].SetValue(new Vector2(width, height));
        _effect.Parameters["OutSize"].SetValue(new Vector2(area.Width, area.Height));
        _batch.Begin(SpriteSortMode.Immediate, BlendState.Opaque, SamplerState.LinearClamp, effect: _effect);
        _batch.Draw(_target, area, Color.White);
        _batch.End();
    }

    public void Dispose()
    {
        _target.Dispose();
        _batch.Dispose();
        _effect.Dispose();
    }
}
