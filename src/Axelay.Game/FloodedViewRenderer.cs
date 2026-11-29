using Axelay.Assets.Pack;
using Axelay.Core.Stage;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Axelay.Game;

/// <summary>
/// Draws stage 4 (M5 step 12s; docs/stage4-findings.md sections 3, 9 and 14) with one pixel shader (Shaders/Flooded.fx): a side view whose
/// layers are split as the console's: BG3 (the HUD, the water) on the main screen, BG1, BG2 and the sprites on the sub screen, the two added.
/// BG1 comes from <see cref="WaterPicture.Bg1Tilemap"/> (the fetch, the walls, the enemy pictures, the boss's body); BG2 wavers below the water line;
/// BG3's surface rows hold the animation's frame. The CPU fills one table entry per line; the shader takes one sample per original pixel at any size.
/// </summary>
public sealed class FloodedViewRenderer : IStageRenderer
{
    public const int Width = 256, Lines = 224;
    private const int ChrWidth = 16 * 8, ChrHeight = 64 * 8, Bg3Rows = 64;

    /// <summary>BG2's map repeats every 128 pixels (4 metatile columns; stage4-findings.md section 8).</summary>
    private const int Bg2Repeat = 128;

    private readonly GraphicsDevice _device;
    private readonly StageSession _session;
    private readonly SideScrollFile _scroll;
    private readonly Effect _effect;
    private readonly SpriteBatch _batch;
    private readonly Texture2D _bg1Map, _bg2Map, _chr, _palette, _bg3Map, _bg3Chr, _white, _lineScroll;
    private readonly Vector4[] _rows = new Vector4[Lines];
    private readonly Color[] _bg1Texels = new Color[64 * 64], _bg3Texels = new Color[32 * Bg3Rows];
    private readonly Bg3File _bg3;
    private readonly SpriteLayer _sprites;
    private readonly GpuSpriteLayer _spriteGpu;
    private readonly HudLayer? _hud;
    private readonly Texture2D? _hudTex;
    private readonly RenderTarget2D _reference;
    private readonly Color[] _paletteColours, _loadedColours, _chrBase, _chrTexels;
    private readonly Dictionary<int, TileLoadInfo> _loads;
    private readonly Dictionary<string, Axelay.Assets.Png.PngImage> _loadSheets = [];
    private IReadOnlyList<int>? _loadsShown;
    private int _loadsApplied;
    private IReadOnlyDictionary<int, ushort>? _colours;
    private int? _glow;
    private ushort[]? _bg1Shown;
    private int _surfaceShown = -1;

    public FloodedViewRenderer(GraphicsDevice device, StageSession session, string shaderPath)
    {
        _device = device;
        _session = session;
        _scroll = session.SideScroll ?? throw new InvalidOperationException($"{session.Name} is not a side-view stage");
        _effect = new Effect(device, File.ReadAllBytes(shaderPath));
        _batch = new SpriteBatch(device);
        var pack = session.Pack;
        var stage = session.Stage;
        _bg3 = pack.Bg3(session.Name, stage) ?? throw new InvalidDataException($"{session.Name} has no bg3.json");

        _bg1Map = new Texture2D(device, 64, 64);
        var bg2 = session.Layers[1];
        _bg2Map = new Texture2D(device, bg2.WidthInTiles, bg2.HeightInTiles);
        _bg2Map.SetData(StageRenderer.MapTexels(bg2));

        var sheet = pack.ReadPng(stage.Chr[stage.Layers[0].Chr].File);
        _chrBase = new Color[ChrWidth * ChrHeight];
        for (int i = 0; i < sheet.Indices!.Length && i < _chrBase.Length; i++) _chrBase[i] = new Color((int)sheet.Indices[i], 0, 0, 255);
        _chrTexels = (Color[])_chrBase.Clone();
        _chr = new Texture2D(device, ChrWidth, ChrHeight);
        _chr.SetData(_chrTexels);
        _loads = (stage.TileLoads ?? []).ToDictionary(l => l.Argument);

        for (int row = 0; row < _bg3.Rows; row++)
            for (int column = 0; column < _bg3.Columns; column++)
                _bg3Texels[(row + _bg3.FirstRow) * 32 + column] = Entry(_bg3.Entries[row * _bg3.Columns + column]);
        _bg3Map = new Texture2D(device, 32, Bg3Rows);
        var bg3Sheet = pack.ReadPng(stage.Chr[_bg3.Chr].File);
        _bg3Chr = new Texture2D(device, bg3Sheet.Width, bg3Sheet.Height);
        _bg3Chr.SetData(bg3Sheet.Indices!.Select(i => new Color((int)i, 0, 0, 255)).ToArray());

        _loadedColours = pack.ReadJson<PaletteFile>(stage.Palette).Raw.Select(StageRenderer.Bgr555).ToArray();
        _paletteColours = (Color[])_loadedColours.Clone();
        _palette = new Texture2D(device, _paletteColours.Length, 1);
        _palette.SetData(_paletteColours);
        _white = new Texture2D(device, 1, 1);
        _white.SetData([Color.White]);
        _lineScroll = new Texture2D(device, Lines, 1, false, SurfaceFormat.Vector4);
        _reference = new RenderTarget2D(device, Width, Lines);
        _sprites = new SpriteLayer(pack, stage, SpriteLayer.LoadoutOf(session.Run.Weapons.Slots));
        _spriteGpu = new GpuSpriteLayer(device, _sprites, Path.Combine(Path.GetDirectoryName(shaderPath) ?? "", "Sprites.mgfxo"));
        if (session.HudLayout != null && pack.Hud() is { } hudFile)
        {
            _hud = new HudLayer(pack, hudFile, session.HudLayout);
            _hudTex = new Texture2D(device, HudLayer.Width, HudLayer.Lines);
            _effect.Parameters["HudTex"].SetValue(_hudTex);
        }

        var p = _effect.Parameters;
        p["Bg1MapTex"].SetValue(_bg1Map);
        p["Bg2MapTex"].SetValue(_bg2Map);
        p["ChrTex"].SetValue(_chr);
        p["PaletteTex"].SetValue(_palette);
        p["Bg3MapTex"].SetValue(_bg3Map);
        p["Bg3ChrTex"].SetValue(_bg3Chr);
        p["LineScrollTex"].SetValue(_lineScroll);
        p["Bg2MapSize"].SetValue(new Vector2(_bg2Map.Width, _bg2Map.Height));
        p["Bg2Repeat"].SetValue((float)Bg2Repeat);
        p["ChrSize"].SetValue(new Vector2(ChrWidth, ChrHeight));
        p["Bg3ChrSize"].SetValue(new Vector2(_bg3Chr.Width, _bg3Chr.Height));
        p["Bg3FirstTile"].SetValue((float)_bg3.FirstTile);
    }

    private static Color Entry(int e) => new(e & 0xFF, e >> 8 & 0xFF, 0, 255);

    /// <summary>Fills the line table and the textures from a frame view: screen line L shows a layer's line V + 1 + L; BG1's tilemap x is its
    /// horizontal scroll (the tilemap is a ring of 512 pixels), BG2's map x = scroll + scroll.json `mapXOffset` - 512 (per line: the ripple).</summary>
    public void Update(StageFrameView view, ViewMotion? motion = null)
    {
        var mo = motion ?? ViewMotion.None;
        var frame = view.Side ?? throw new InvalidOperationException("a side-view picture needs the frame view's Side");
        var water = frame.Water ?? throw new InvalidOperationException("stage 4's picture needs the frame view's Water");
        int Mod(int v, int m) => (v % m + m) % m;
        for (int line = 0; line < Lines; line++)
        {
            int bg1H = water.Bg1Wave is var (even, odd) ? ((line & 1) == 0 ? even : odd) : frame.Bg1HScroll;
            int bg2H = water.Ripple is { } ripple && line >= water.WaterLine ? ripple[Mod(line - water.WaterLine, Stage4Water.RippleLines)] : frame.Bg2HScroll;
            bool bg1 = line >= water.Bg1FirstLine && line < water.Bg1EndLine;
            _rows[line] = new Vector4(Mod(bg1H, 512), Mod(frame.Bg1VScroll + 1 + line, 512), Mod(bg2H + _scroll.MapXOffset - 512, Bg2Repeat),
                (bg1 ? 1 : 0) | (line >= WaterPicture.FirstLine ? 2 : 0));
            // M16: the blend offsets (0 when not blending)
            bool rippleLine = water.Ripple != null && line >= water.WaterLine;
            _rows[line].X += water.Bg1Wave != null ? (mo.Wave is { Length: 2 } w ? w[line & 1] : 0) : mo.Bg1.X;
            _rows[line].Y += mo.Bg1.Y;
            _rows[line].Z += rippleLine ? (mo.Ripple is { } r && r.Length == Stage4Water.RippleLines ? r[Mod(line - water.WaterLine, Stage4Water.RippleLines)] : 0) : mo.Bg2.X;
        }
        TextureUpload.Set(_lineScroll, _rows);
        if (water.Bg1Tilemap is { } map && !ReferenceEquals(map, _bg1Shown))
        {
            for (int i = 0; i < map.Length; i++) _bg1Texels[i] = Entry(map[i]);
            _bg1Map.SetData(_bg1Texels);
            _bg1Shown = map;
        }
        if (water.SurfaceFrame != _surfaceShown && _bg3.Animation is { } a)
        {
            for (int i = 0; i < a.Rows * _bg3.Columns; i++) _bg3Texels[a.FirstRow * 32 + i] = Entry(a.Frames[water.SurfaceFrame][i]);
            _surfaceShown = water.SurfaceFrame;
            _bg3Map.SetData(_bg3Texels);
        }
        var p = _effect.Parameters;
        p["Bg2V"].SetValue(Mod(frame.Bg2VScroll + 1, 512) + mo.Bg2.Y);
        p["Bg3V"].SetValue(Mod(water.Bg1V + 1, 512) + mo.Bg3Y);
        ApplyTileLoads(view.TileLoads);
        _spriteGpu.Update(view.Sprites, view.ShipFrame, view.EnemyTileFrame, view.TileLoads);
        _spriteGpu.Offsets = mo.Sprites;
        if (view.Colours != _colours || (view.GlowColour != _glow && view.GlowColour is not null))
        {
            Array.Copy(_loadedColours, _paletteColours, _loadedColours.Length);
            if (view.Colours != null) foreach (var (index, colour) in view.Colours) _paletteColours[index] = StageRenderer.Bgr555(colour);
            if ((view.GlowColour ?? _glow) is { } glow) _paletteColours[Axelay.Core.Player.Ship.GlowColourIndex] = StageRenderer.Bgr555(glow);
            TextureUpload.Set(_palette, _paletteColours);
            _colours = view.Colours;
            _glow = view.GlowColour ?? _glow;
        }
        p["Brightness"].SetValue(view.Brightness / 15f);
        bool hud = _hud != null && view.Hud != null;
        if (hud)
        {
            _hud!.Paint(view.Hud!, _paletteColours);
            TextureUpload.Set(_hudTex!, _hud.Texels);
        }
        p["HudShown"].SetValue(hud ? 1f : 0f);
    }

    public void Draw(Rectangle area, bool reference)
    {
        if (reference)
        {
            var target = _device.GetRenderTargets();
            RenderReference();
            _device.SetRenderTargets(target);
            _batch.Begin(samplerState: SamplerState.PointClamp);
            _batch.Draw(_reference, area, Color.White);
            _batch.End();
            return;
        }
        Compose(area);
    }

    public RenderTarget2D RenderReference()
    {
        _device.SetRenderTarget(_reference);
        Compose(new Rectangle(0, 0, Width, Lines));
        _device.SetRenderTarget(null);
        return _reference;
    }

    public RenderTarget2D RenderNative(int width, int height)
    {
        var target = new RenderTarget2D(_device, width, height);
        _device.SetRenderTarget(target);
        _device.Clear(Color.Black);
        Compose(new Rectangle(0, 0, width, height));
        _device.SetRenderTarget(null);
        return target;
    }

    private void Compose(Rectangle area)
    {
        _effect.Parameters["SpriteTex"].SetValue(_spriteGpu.Prepare(area.Width, area.Height));
        _batch.Begin(SpriteSortMode.Immediate, BlendState.Opaque, SamplerState.PointClamp, effect: _effect);
        _batch.Draw(_white, area, Color.White);
        _batch.End();
    }

    /// <summary>The script's BG tile loads so far, applied in order; a shorter or different list (a restart) starts again.</summary>
    private void ApplyTileLoads(IReadOnlyList<int>? loads)
    {
        loads ??= [];
        if (!ReferenceEquals(loads, _loadsShown) || loads.Count < _loadsApplied)
        {
            if (_loadsApplied > 0) Array.Copy(_chrBase, _chrTexels, _chrBase.Length);
            _loadsShown = loads;
            _loadsApplied = 0;
            if (loads.Count == 0) { _chr.SetData(_chrTexels); return; }
        }
        if (loads.Count == _loadsApplied) return;
        for (; _loadsApplied < loads.Count; _loadsApplied++)
        {
            if (!_loads.TryGetValue(loads[_loadsApplied], out var load) || load.Target != TileLoadInfo.Bg) continue;
            var png = _loadSheets.TryGetValue(load.Chr, out var s) ? s : _loadSheets[load.Chr] = _session.Pack.ReadPng(_session.Stage.Chr[load.Chr].File);
            for (int i = 0; i < load.TileCount; i++)
            {
                int to = load.FirstTile + i;
                for (int y = 0; y < 8; y++)
                    for (int x = 0; x < 8; x++)
                        _chrTexels[(to / 16 * 8 + y) * ChrWidth + to % 16 * 8 + x] =
                            new Color((int)png.Indices![(i / 16 * 8 + y) * png.Width + i % 16 * 8 + x], 0, 0, 255);
            }
        }
        _chr.SetData(_chrTexels);
    }

    public void Dispose()
    {
        foreach (var t in new Texture[] { _bg1Map, _bg2Map, _chr, _palette, _bg3Map, _bg3Chr, _white, _lineScroll, _reference })
            t.Dispose();
        _hudTex?.Dispose();
        _spriteGpu.Dispose();
        _effect.Dispose();
        _batch.Dispose();
    }
}
