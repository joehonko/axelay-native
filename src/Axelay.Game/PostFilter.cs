using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Axelay.Game;

/// <summary>The display filters (M9 step 3), cycled with F7. Off is the plain picture, drawn exactly as before.</summary>
public enum DisplayFilter { Off, SharpBilinear, Scanlines, ShadowMask, Bloom, Grade, Crt, CrtLight, CrtHeavy }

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
        DisplayFilter.Crt => "CRT (all of them)",
        DisplayFilter.CrtLight => "CRT v2 light",
        _ => "CRT v2 heavy",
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
    private readonly Effect _crt2;
    private readonly SpriteBatch _batch;
    private readonly RenderTarget2D _target;

    public PostFilter(GraphicsDevice device, string shaderPath, int width, int height)
    {
        _device = device;
        _effect = new Effect(device, File.ReadAllBytes(shaderPath));
        _crt2 = new Effect(device, File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(shaderPath) ?? "", "Crt2.mgfxo")));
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
        if (filter is DisplayFilter.CrtLight or DisplayFilter.CrtHeavy)
        {
            bool heavy = filter == DisplayFilter.CrtHeavy;
            Texture2D frame = heavy ? Persist() : _target;
            _persisting = heavy;
            var glow = Halation(frame);
            _device.SetRenderTarget(null);
            _device.Clear(Color.Black);
            _crt2.CurrentTechnique = _crt2.Techniques["Crt2"];
            _crt2.Parameters["HalTex"].SetValue(glow);
            _device.SamplerStates[1] = SamplerState.LinearClamp;
            _crt2.Parameters["HalAmount"].SetValue(heavy ? HeavyGlow : LightGlow);
            _flickerPhase = 1f - _flickerPhase;
            _crt2.Parameters["Flicker"].SetValue(heavy ? _flickerPhase : -1f);
            _crt2.Parameters["Heavy"].SetValue(heavy ? 1f : 0f);
            _crt2.Parameters["SrcSize"].SetValue(new Vector2(width, height));
            _crt2.Parameters["OutSize"].SetValue(new Vector2(area.Width, area.Height));
            _batch.Begin(SpriteSortMode.Immediate, BlendState.Opaque, SamplerState.LinearClamp, effect: _crt2);
            _batch.Draw(frame, area, Color.White);
            _batch.End();
            return;
        }
        _persisting = false;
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

    // The halation chain (M11 step 2): the bright part of the frame at 1/8 of the 4x target (128 x 112), blurred across and down.
    private RenderTarget2D? _glowA, _glowB;

    private void Pass(Texture2D src, RenderTarget2D dst, string technique, Vector2 texel, Vector2 dir)
    {
        _device.SetRenderTarget(dst);
        _crt2.CurrentTechnique = _crt2.Techniques[technique];
        _crt2.Parameters["TexelSize"].SetValue(texel);
        _crt2.Parameters["BlurDir"].SetValue(dir);
        _batch.Begin(SpriteSortMode.Immediate, BlendState.Opaque, SamplerState.LinearClamp, effect: _crt2);
        _batch.Draw(src, new Rectangle(0, 0, dst.Width, dst.Height), Color.White);
        _batch.End();
    }

    // Phosphor decay (M11 step 3, heavy only): two full-size targets in turn; each draw keeps the brighter of the new frame and
    // what is left of the last one. What is left depends on the time since the last draw, so it looks the same at any frame rate.
    // Starts from black whenever the heavy filter was not on for the previous draw.
    public const float DecayPerSixtieth = 0.45f;
    /// <summary>How much of the blurred glow is added back (M19: heavy is clearly stronger than light).</summary>
    public const float LightGlow = 0.18f, HeavyGlow = 0.50f;
    private float _flickerPhase;   // heavy: which rows (even or odd) are a touch dimmer this draw; flips each draw
    private RenderTarget2D? _histA, _histB;
    private bool _persisting;
    private readonly System.Diagnostics.Stopwatch _clock = new();

    private Texture2D Persist()
    {
        _histA ??= new RenderTarget2D(_device, _target.Width, _target.Height);
        _histB ??= new RenderTarget2D(_device, _target.Width, _target.Height);
        double dt = _clock.IsRunning ? _clock.Elapsed.TotalSeconds : 1.0;
        _clock.Restart();
        float decay = _persisting ? DecayAfter(dt) : 0f;
        (_histA, _histB) = (_histB, _histA);   // B is now the last frame
        _crt2.Parameters["HalTex"].SetValue(_histB);
        _crt2.Parameters["Decay"].SetValue(decay);
        _device.SamplerStates[1] = SamplerState.PointClamp;
        Pass(_target, _histA, "Persist", Vector2.Zero, Vector2.Zero);
        return _histA;
    }

    /// <summary>What is left of the last frame after <paramref name="seconds"/> (0 after a tenth of a second or more).</summary>
    public static float DecayAfter(double seconds) =>
        seconds <= 0 ? 1f : seconds >= 0.1 ? 0f : (float)Math.Pow(DecayPerSixtieth, seconds * 60.0988);

    private Texture2D Halation(Texture2D source)
    {
        int w = _target.Width / 8, h = _target.Height / 8;
        _glowA ??= new RenderTarget2D(_device, w, h);
        _glowB ??= new RenderTarget2D(_device, w, h);
        var texel = new Vector2(1f / w, 1f / h);
        _device.Textures[1] = null;   // the last final pass left the glow target bound there; never draw into a bound texture
        Pass(source, _glowA, "Bright", texel, Vector2.Zero);
        Pass(_glowA, _glowB, "Blur", texel, Vector2.UnitX);
        Pass(_glowB, _glowA, "Blur", texel, Vector2.UnitY);
        return _glowA;
    }

    public void Dispose()
    {
        _histA?.Dispose();
        _histB?.Dispose();
        _glowA?.Dispose();
        _glowB?.Dispose();
        _target.Dispose();
        _batch.Dispose();
        _effect.Dispose();
        _crt2.Dispose();
    }
}
