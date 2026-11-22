using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Axelay.Game;

/// <summary>Shows a <see cref="MenuPicture"/>'s 256x224 texels in the window, scaled up with hard edges (the menu screens' tile art;
/// M6 step 4), and renders the reference picture for F12 and the picture checks.</summary>
public sealed class MenuRenderer(GraphicsDevice device) : IDisposable
{
    private readonly Texture2D _texture = new(device, MenuPicture.Width, MenuPicture.Height);
    private readonly SpriteBatch _batch = new(device);
    private Texture2D? _white;

    public void Update(Color[] texels) => _texture.SetData(texels);

    public void Draw(Rectangle area)
    {
        _batch.Begin(samplerState: SamplerState.PointClamp);
        _batch.Draw(_texture, area, Color.White);
        _batch.End();
    }

    /// <summary>Covers <paramref name="area"/> with <paramref name="colour"/> (premultiplied alpha): the continue screen's white fade over the
    /// stage's picture (sub-state 3).</summary>
    public void Cover(Rectangle area, Color colour)
    {
        if (_white == null) { _white = new Texture2D(device, 1, 1); _white.SetData([Color.White]); }
        _batch.Begin(blendState: BlendState.AlphaBlend);
        _batch.Draw(_white, area, colour);
        _batch.End();
    }

    public RenderTarget2D RenderReference()
    {
        var target = new RenderTarget2D(device, MenuPicture.Width, MenuPicture.Height);
        device.SetRenderTarget(target);
        device.Clear(Color.Black);
        Draw(new Rectangle(0, 0, MenuPicture.Width, MenuPicture.Height));
        device.SetRenderTarget(null);
        return target;
    }

    public void Dispose()
    {
        _texture.Dispose();
        _white?.Dispose();
        _batch.Dispose();
    }
}
