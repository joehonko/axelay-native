using Axelay.Core.Objects;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Axelay.Game;

/// <summary>
/// The sprite layer drawn on the graphics card at the picture's size (M16 step 3, decision 0008): the same per-pixel values
/// as <see cref="SpriteLayer"/> (r = CGRAM index, g = priority x 85, a = opaque) with the same rules (the first sprite in
/// buffer order wins a pixel, the first row on picture row Y, Y wrapping at 256 lines, X 9 bits, flips, large size), but
/// each sprite is a quad, so a sprite can sit at a fraction of an original pixel (<see cref="Render"/>'s offsets, zero until
/// step 4). The tiles (the page with the ship's and enemies' streamed frames and the script's loads) come from a
/// <see cref="SpriteLayer"/>, uploaded when they change.
/// </summary>
public sealed class GpuSpriteLayer : IDisposable
{
    private readonly GraphicsDevice _device;
    private readonly SpriteLayer _tiles;
    private readonly Effect _effect;
    private readonly SpriteBatch _batch;
    private readonly Texture2D _page, _dummy;
    private readonly Color[] _pageTexels = new Color[128 * 256];
    private RenderTarget2D? _target;
    private int _pageVersion = -1;
    private IReadOnlyList<OamEntry>? _sprites;

    public GpuSpriteLayer(GraphicsDevice device, SpriteLayer tiles, string shaderPath)
    {
        _device = device;
        _tiles = tiles;
        _effect = new Effect(device, File.ReadAllBytes(shaderPath));
        _batch = new SpriteBatch(device);
        _page = new Texture2D(device, 128, 256);
        _dummy = new Texture2D(device, 16, 16);
        _effect.Parameters["PageTex"].SetValue(_page);
    }

    /// <summary>The sprites to draw and the tiles they use (as <see cref="SpriteLayer.Paint"/>).</summary>
    public void Update(IReadOnlyList<OamEntry>? sprites, int shipFrame, int enemyFrame = 0, IReadOnlyList<int>? tileLoads = null)
    {
        _tiles.LoadTiles(shipFrame, enemyFrame, tileLoads);
        if (_tiles.TileVersion != _pageVersion)
        {
            _tiles.CopyPage(_pageTexels);
            TextureUpload.Set(_page, _pageTexels);
            _pageVersion = _tiles.TileVersion;
        }
        _sprites = sprites;
    }

    /// <summary>Per-sprite position offsets in original pixels, one per sprite of the last <see cref="Update"/> (null: none);
    /// <see cref="Prepare"/> uses them. Step 4 fills them from the blended view.</summary>
    public IReadOnlyList<Vector2>? Offsets { get; set; }

    /// <summary>Draws the layer at <paramref name="width"/> x <paramref name="height"/> with <see cref="Offsets"/>, then sets the
    /// caller's render target again and clears it to black (switching targets may discard its contents; the renderers draw
    /// their whole area after this).</summary>
    public Texture2D Prepare(int width, int height)
    {
        var previous = _device.GetRenderTargets();
        var layer = Render(width, height, Offsets);
        _device.SetRenderTargets(previous);
        _device.Clear(Color.Black);
        return layer;
    }

    /// <summary>Draws the sprites into a <paramref name="width"/> x <paramref name="height"/> layer covering the 256x224 picture;
    /// <paramref name="offsets"/> (original pixels, one per sprite, may be null) move single sprites. Leaves the layer as the
    /// device's render target: the caller sets its own target again.</summary>
    public Texture2D Render(int width, int height, IReadOnlyList<Vector2>? offsets = null)
    {
        if (_target == null || _target.Width != width || _target.Height != height)
        {
            _target?.Dispose();
            _target = new RenderTarget2D(_device, width, height);
        }
        _device.SetRenderTarget(_target);
        _device.Clear(Color.Transparent);
        if (_sprites is not { Count: > 0 } sprites) return _target;
        _effect.Parameters["PageTex"].SetValue(_page);
        _batch.Begin(SpriteSortMode.Deferred, BlendState.Opaque, SamplerState.PointClamp, DepthStencilState.None, RasterizerState.CullNone,
            _effect, Matrix.CreateScale(width / (float)SpriteLayer.Width, height / (float)SpriteLayer.Lines, 1));
        for (int i = sprites.Count - 1; i >= 0; i--)   // the first in buffer order is drawn last and wins
        {
            var s = sprites[i];
            int size = s.Large ? 16 : 8;
            int t = s.Tile;
            var fields = new Color(t & 0x0F, t >> 4 & 0x1F, s.Palette + 8 * s.Priority + (s.Large ? 32 : 0), 255);
            var flips = (s.FlipX ? SpriteEffects.FlipHorizontally : 0) | (s.FlipY ? SpriteEffects.FlipVertically : 0);
            var offset = offsets != null && i < offsets.Count ? offsets[i] : Vector2.Zero;
            float x = (s.X >= 256 ? s.X - 512 : s.X) + offset.X, y = (s.Y & 0xFF) + offset.Y;
            var source = new Rectangle(0, 0, size, size);
            _batch.Draw(_dummy, new Vector2(x, y), source, fields, 0, Vector2.Zero, 1, flips, 0);
            if ((s.Y & 0xFF) + size > 256)   // rows past line 255 wrap to the top, as the hardware does
                _batch.Draw(_dummy, new Vector2(x, y - 256), source, fields, 0, Vector2.Zero, 1, flips, 0);
        }
        _batch.End();
        return _target;
    }

    public void Dispose()
    {
        _target?.Dispose();
        _page.Dispose();
        _dummy.Dispose();
        _batch.Dispose();
        _effect.Dispose();
    }
}
