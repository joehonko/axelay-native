using Axelay.Assets.Pack;
using Axelay.Core.Enemies;
using Axelay.Core.Stage;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Axelay.Game;

/// <summary>
/// Draws a side-view stage (stage 2, M5 step 9d) from the pack and the frame view's <see cref="StageFrameView.Side"/> with one pixel
/// shader (Shaders/SideView.fx), following PackView's SideViewScreen: BG3's stars (per-line scroll), BG2 and BG1 in mode 1 order with
/// BG3's high-priority tiles in front, the gradient on its layer, the mode-2 band (per-column vertical offsets), the boss's mode-7
/// picture below the HUD; the sprites and the HUD painted as stage 1's layers (<see cref="SpriteLayer"/>, <see cref="HudLayer"/>), both composed in
/// the shader (the HUD as BG3's high-priority rows, so the boss's white flash covers it as on the console).
/// The CPU fills one table entry per line; the shader takes one sample per original pixel at any size.
/// The mode-2 band's BG1 comes from the band tilemap at $3800 (<see cref="BandTilemap"/>, the stream's copies and the $A3 shaft).
/// </summary>
public sealed class SideViewRenderer : IStageRenderer
{
    public const int Width = 256, Lines = 224;

    /// <summary>The stage's sheet key of the boss's mode-7 tiles (8 bits per pixel; PackView.SideViewScreen.Mode7Sheet).</summary>
    public const string Mode7Sheet = "boss-mode7";
    private const int ChrWidth = 16 * 8;
    private readonly int ChrHeight = 64 * 8;

    // stage 6 (M5 step 12am): the layers come from the RAM tilemaps (Stage6View), the tile sheet holds video memory words 0-$7FFF (2,048 tiles: the space part's
    // tiles at word $2000, the base part's loads from word $1000)
    private readonly bool _six;
    private readonly int _loadBase;
    private ushort[]? _six1Shown, _six2Shown;
    private readonly Color[] _sixTexels = new Color[64 * 64];

    private readonly GraphicsDevice _device;
    private readonly StageSession _session;
    private readonly SideScrollFile _scroll;
    private readonly Effect _effect;
    private readonly SpriteBatch _batch;
    private readonly Texture2D _bg1Map, _bg2Map, _chr, _palette, _bg3Map, _bg3Chr, _font, _mode7Map, _mode7Chr, _white;
    private readonly Texture2D _lineScroll, _lineMode7, _lineExtra, _columns;
    private readonly Vector4[] _scrollRows = new Vector4[Lines], _mode7Rows = new Vector4[Lines], _extraRows = new Vector4[Lines];
    private readonly Vector4[] _columnTexels = new Vector4[32];
    private readonly Color[] _mode7Texels = new Color[128 * 128];
    private byte[]? _mode7MapShown;
    private ushort[]? _bandShown;

    /// <summary>The mode-7 map row of video memory word $3800, where the band tilemap starts (<see cref="BandTilemap"/>).</summary>
    private const int BandRow = 112;
    private readonly SpriteLayer _sprites;
    private readonly GpuSpriteLayer _spriteGpu;
    private readonly HudLayer? _hud;
    private readonly Texture2D? _hudTex;
    private readonly Bg3File? _bg3;
    private readonly RenderTarget2D _reference;
    private readonly Color[] _paletteColours, _loadedColours;
    private readonly Color[] _chrBase, _chrTexels;
    private readonly Dictionary<int, TileLoadInfo> _loads;
    private readonly Dictionary<string, Axelay.Assets.Png.PngImage> _loadSheets = [];
    private IReadOnlyList<int>? _loadsShown;
    private int _loadsApplied;
    private IReadOnlyDictionary<int, ushort>? _colours;
    private int? _glow;
    private bool _hudShown;
    private float _brightness = 1f;

    public SideViewRenderer(GraphicsDevice device, StageSession session, string shaderPath)
    {
        _device = device;
        _session = session;
        _scroll = session.SideScroll ?? throw new InvalidOperationException($"{session.Name} is not a side-view stage");
        _effect = new Effect(device, File.ReadAllBytes(shaderPath));
        _batch = new SpriteBatch(device);
        var pack = session.Pack;
        var stage = session.Stage;

        _six = session.Run.Six != null;
        if (_six) (ChrHeight, _loadBase) = (128 * 8, 256);
        _bg1Map = _six ? new Texture2D(device, 64, 64) : MapTexture(session.Layers[0]);
        _bg2Map = _six ? new Texture2D(device, 64, 64) : MapTexture(session.Layers[1]);
        // BG tiles 0-1023: the stage's sheet (both layers use it), then what the script's tile loads replace
        var sheet = pack.ReadPng(stage.Chr[stage.Layers[0].Chr].File);
        _chrBase = new Color[ChrWidth * ChrHeight];
        int sheetAt = _six ? 512 / 16 * 8 * ChrWidth : 0;   // stage 6: the sheet is video memory word $2000 on
        for (int i = 0; i < sheet.Indices!.Length && sheetAt + i < _chrBase.Length; i++) _chrBase[sheetAt + i] = new Color((int)sheet.Indices[i], 0, 0, 255);
        _chrTexels = (Color[])_chrBase.Clone();
        _chr = new Texture2D(device, ChrWidth, ChrHeight);
        _chr.SetData(_chrTexels);
        _loads = (stage.TileLoads ?? []).ToDictionary(l => l.Argument);

        _bg3 = pack.Bg3(session.Name, stage);
        _bg3Map = _bg3 == null ? Texture1([Color.Transparent])
            : Texture(_bg3.Columns, _bg3.Rows, _bg3.Entries.Select(e => new Color(e & 0xFF, e >> 8 & 0xFF, 0, 255)).ToArray());
        _bg3Chr = _bg3 == null ? Texture1([Color.Transparent]) : IndexTexture(pack.ReadPng(stage.Chr[_bg3.Chr].File));
        _font = pack.Hud() is { } hudFile0 ? IndexTexture(pack.ReadPng(hudFile0.Chr)) : Texture1([Color.Transparent]);
        _mode7Chr = stage.Chr.TryGetValue(Mode7Sheet, out var m7) ? IndexTexture(pack.ReadPng(m7.File)) : Texture1([Color.Transparent]);
        _mode7Map = new Texture2D(device, 128, 128);

        _loadedColours = pack.ReadJson<PaletteFile>(stage.Palette).Raw.Select(StageRenderer.Bgr555).ToArray();
        _paletteColours = (Color[])_loadedColours.Clone();
        _palette = Texture1(_paletteColours);
        _white = Texture1([Color.White]);
        _lineScroll = new Texture2D(device, Lines, 1, false, SurfaceFormat.Vector4);
        _lineMode7 = new Texture2D(device, Lines, 1, false, SurfaceFormat.Vector4);
        _lineExtra = new Texture2D(device, Lines, 1, false, SurfaceFormat.Vector4);
        _columns = new Texture2D(device, 32, 1, false, SurfaceFormat.Vector4);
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
        p["FontTex"].SetValue(_font);
        p["Mode7MapTex"].SetValue(_mode7Map);
        p["Mode7ChrTex"].SetValue(_mode7Chr);
        p["LineScrollTex"].SetValue(_lineScroll);
        p["LineMode7Tex"].SetValue(_lineMode7);
        p["LineExtraTex"].SetValue(_lineExtra);
        p["ColumnTex"].SetValue(_columns);
        p["Bg1MapSize"].SetValue(new Vector2(_bg1Map.Width, _bg1Map.Height));
        p["Bg2MapSize"].SetValue(new Vector2(_bg2Map.Width, _bg2Map.Height));
        p["ChrSize"].SetValue(new Vector2(ChrWidth, ChrHeight));
        p["Bg3MapSize"].SetValue(new Vector2(_bg3Map.Width, _bg3Map.Height));
        p["Bg3FirstRow"].SetValue((float)(_bg3?.FirstRow ?? 0));
        p["Bg3FirstTile"].SetValue((float)(_bg3?.FirstTile ?? 0));
        p["Bg3ChrSize"].SetValue(new Vector2(_bg3Chr.Width, _bg3Chr.Height));
        p["FontSize"].SetValue(new Vector2(_font.Width, _font.Height));
        p["Mode7ChrSize"].SetValue(new Vector2(_mode7Chr.Width, _mode7Chr.Height));
        p["Mode7Tiles"].SetValue(m7 == null ? 0f : _mode7Chr.Width / 8 * (_mode7Chr.Height / 8));
        p["Bg2Shown"].SetValue(1f);
        p["Bg1Shown"].SetValue(1f);
        p["MapWrap"].SetValue(_six ? 1f : 0f);
        p["BandAdd"].SetValue(Vector3.Zero);
        p["BandSprites"].SetValue(0f);
        p["ChrBase"].SetValue(0f);
        p["MainMask"].SetValue(0f);
        p["BandXOffset"].SetValue(512f - _scroll.MapXOffset);
        p["GradientLayer"].SetValue((float)stage.Layers.FindIndex(l => l.Name == _scroll.GradientLayer));
    }

    /// <summary>Fills the line tables from a frame view (the rules of SideViewScreen: screen line L shows layer line V + 1 + L; a
    /// layer's map x = scroll + scroll.json `mapXOffset` - 512; mode 7 from the boss's split line, 48 or 24, to 199: Mode7View.OnLine).</summary>
    public void Update(StageFrameView view, ViewMotion? motion = null)
    {
        var frame = view.Side ?? throw new InvalidOperationException("a side-view picture needs the frame view's Side");
        var mode7 = frame.Mode7;
        var mo = motion ?? ViewMotion.None;
        static float At(float[]? table, int i) => table != null && i >= 0 && i < table.Length ? table[i] : 0;
        for (int line = 0; line < Lines; line++)
        {
            if (frame.Six is { } six6)   // stage 6: the registers as they are; BG3's star rows from line 24 (Stage6Stars)
            {
                int starX = six6.Stars is { } rows && line >= Axelay.Core.Stage.Stage6Stars.FirstLine ? rows[(line - Axelay.Core.Stage.Stage6Stars.FirstLine) % rows.Count] : 0;
                var band6 = frame.Band is { } b6 && line >= b6.FirstLine && line < b6.EndLine ? b6 : (Bg1Band?)null;
                _scrollRows[line] = new Vector4(band6?.HScroll ?? (six6.Bg1Wave is { } wave ? wave[line == 0 ? 0 : 1 + (line - 1) % 32] & 0x3FF : frame.Bg1HScroll), (band6?.VScroll ?? frame.Bg1VScroll) + 1 + line, starX, six6.Window != null ? 20 : 4);
                // M16: the blend offsets (0 when not blending)
                _scrollRows[line].X += band6 != null ? mo.Band.X : six6.Bg1Wave != null ? At(mo.Wave, line == 0 ? 0 : 1 + (line - 1) % 32) : mo.Bg1.X;
                _scrollRows[line].Y += band6 != null ? mo.Band.Y : mo.Bg1.Y;
                if (six6.Stars is { } starRows && line >= Axelay.Core.Stage.Stage6Stars.FirstLine) _scrollRows[line].Z += At(mo.Stars, (line - Axelay.Core.Stage.Stage6Stars.FirstLine) % starRows.Count);
                _extraRows[line] = six6.Window is { } t ? new Vector4(t[4 * line], t[4 * line + 1], t[4 * line + 2], t[4 * line + 3]) : Vector4.Zero;
                if (six6.Laser is { } laser && line >= laser.FirstLine && line < laser.FirstLine + laser.Lines)
                {
                    // the laser's band: window 1 only (window 2 empty), the fixed colour added on BG1, BG2 and the backdrop (BandAdd)
                    _scrollRows[line].W = 20;
                    _extraRows[line] = new Vector4(laser.Left, laser.Right, 1, 0);
                }
                if (six6.Flash is { } flash && flash.Lines[line] is var fw && (fw & 0xFF) <= fw >> 8)
                {
                    // the flash's band: window 1 from the line's word (window 2 empty), the fixed colour added on BG1, BG2, the sprites and the backdrop
                    _scrollRows[line].W = 20;
                    _extraRows[line] = new Vector4(fw & 0xFF, fw >> 8, 1, 0);
                }
                continue;
            }
            var band = frame.Band is { } b && line >= b.FirstLine && line < b.EndLine ? b : (Bg1Band?)null;
            bool mode2 = band is { OffsetPerTile: true };
            int bg1H = band?.HScroll ?? frame.Bg1HScroll, bg1V = band?.VScroll ?? frame.Bg1VScroll;
            int bg3H = frame.Stars is { } stars && line >= _scroll.StarsFirstLine ? stars[(line - _scroll.StarsFirstLine) % _scroll.StarLines] : 0;
            bool mode7Line = mode7 != null && mode7.OnLine(line);
            bool bg1Only = frame.ArenaScreen && line >= SideViewFrame.ArenaFirstLine;   // the arena's main screen $11
            int flags = (mode2 ? 1 : 0) | (mode7Line ? 2 : 0) | (_bg3 != null && !mode2 && !bg1Only ? 4 : 0) | (bg1Only ? 8 : 0);
            _scrollRows[line] = new Vector4(bg1H + _scroll.MapXOffset - 512, bg1V + 1 + line, bg3H, flags);
            _scrollRows[line].X += band != null ? mo.Band.X : mo.Bg1.X;   // M16: the blend offsets (0 when not blending)
            _scrollRows[line].Y += band != null ? mo.Band.Y : mo.Bg1.Y;
            if (frame.Stars != null && line >= _scroll.StarsFirstLine) _scrollRows[line].Z += At(mo.Stars, (line - _scroll.StarsFirstLine) % _scroll.StarLines);
            if (mode7Line)
            {
                // the map position at screen x 0: M (sx - cx, line + 1 + sy - cy) / 256 + centre, split so the shader's floats
                // stay exact (A x + part < 2^24)
                var m = mode7!.Matrix;
                int dx = mode7.ScrollX - mode7.CentreX, dy = line + 1 + mode7.ScrollY - mode7.CentreY;
                int u = m.A * dx + m.B * dy, w = m.C * dx + m.D * dy;
                _mode7Rows[line] = new Vector4((u >> 8) + mode7.CentreX, u & 0xFF, (w >> 8) + mode7.CentreY, w & 0xFF);
                if (!mo.Mode7.IsZero)
                {
                    var (du, dw) = ViewMotion.Mode7Shift(mode7, mo.Mode7, line);   // M16: in 1/256 pixels, onto the parts
                    _mode7Rows[line].Y += (float)du;
                    _mode7Rows[line].W += (float)dw;
                }
            }
            int g = frame.Gradient ? _scroll.Gradient[line] : 0;
            // the boss arena: the colour window's edges instead (flag 16), lit by the fixed colour (Mode7View.Window, Glow)
            if (mode7 is { Window.Length: > 0 } && frame.ArenaScreen)
            {
                int w = 4 * line;
                _scrollRows[line].W += 16;
                _extraRows[line] = new Vector4(mode7.Window[w], mode7.Window[w + 1], mode7.Window[w + 2], mode7.Window[w + 3]);
                continue;
            }
            _extraRows[line] = new Vector4(g & 31, g >> 5 & 31, g >> 10 & 31, bg1H & 7);
            _extraRows[line].W += band != null ? mo.Band.X : mo.Bg1.X;   // M16: the mode-2 band picks its column offset where BG1 is sampled, fraction included
        }
        TextureUpload.Set(_lineScroll, _scrollRows);
        TextureUpload.Set(_lineMode7, _mode7Rows);
        TextureUpload.Set(_lineExtra, _extraRows);
        if (frame.ColumnOffsets is { } offsets)
        {
            for (int c = 0; c < 32; c++) _columnTexels[c] = new Vector4((offsets[c] & 0x2000) != 0 ? 1 : 0, (offsets[c] & 0x3FF) + At(mo.Columns, c), 0, 0);
            TextureUpload.Set(_columns, _columnTexels);
        }
        // the mode-7 map texture holds video memory words 0-$3FFF: the boss's map in rows 0-111, the band tilemap ($3800, which BG1
        // shows on the mode-2 band's lines) in rows 112-127 with both bytes
        bool mapChanged = false;
        if (mode7 != null && !ReferenceEquals(mode7.Map, _mode7MapShown))
        {
            for (int i = 0; i < BandRow * 128; i++) _mode7Texels[i] = new Color((int)mode7.Map[i], 0, 0, 255);
            (_mode7MapShown, mapChanged) = (mode7.Map, true);
        }
        if (frame.BandTilemap is { } bandMap && !ReferenceEquals(bandMap, _bandShown))
        {
            for (int w = 0; w < bandMap.Length; w++) _mode7Texels[BandRow * 128 + w] = new Color(bandMap[w] & 0xFF, bandMap[w] >> 8, 0, 255);
            (_bandShown, mapChanged) = (bandMap, true);
        }
        if (mapChanged) TextureUpload.Set(_mode7Map, _mode7Texels);
        var p = _effect.Parameters;
        if (mode7 != null)
        {
            p["Mode7AC"].SetValue(new Vector2(mode7.Matrix.A + mo.Mode7.A, mode7.Matrix.C + mo.Mode7.C));
            p["Dissolved"].SetValue((float)mode7.Dissolved);
        }
        p["White"].SetValue((float)(mode7?.White ?? 0));
        int fixedColour = mode7?.Glow ?? 0;
        p["Glow"].SetValue(new Vector3(fixedColour & 31, fixedColour >> 5 & 31, fixedColour >> 10 & 31));
        p["Bg2Pos"].SetValue(new Vector2(frame.Bg2HScroll + _scroll.MapXOffset - 512, frame.Bg2VScroll + 1) + mo.Bg2);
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
        if (frame.Six is { } six) UpdateSix(frame, six, mo.Bg2);
        _brightness = view.Brightness / 15f;
        p["Brightness"].SetValue(_brightness);
        _hudShown = _hud != null && view.Hud != null;
        if (_hudShown)
        {
            _hud!.Paint(view.Hud!, _paletteColours);
            TextureUpload.Set(_hudTex!, _hud.Texels);
        }
        p["HudShown"].SetValue(_hudShown ? 1f : 0f);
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

    /// <summary>The script's BG tile loads so far (as <see cref="StageRenderer"/>): applied in order; a shorter or different list
    /// (a restart) starts again from the stage's own tiles.</summary>
    private void ApplyTileLoads(IReadOnlyList<int>? loads)
    {
        loads ??= [];
        if (!ReferenceEquals(loads, _loadsShown) || loads.Count < _loadsApplied)
        {
            if (_loadsApplied > 0) Array.Copy(_chrBase, _chrTexels, _chrBase.Length);
            ShowBg2Map(null);
            _loadsShown = loads;
            _loadsApplied = 0;
            if (loads.Count == 0) { _chr.SetData(_chrTexels); return; }
        }
        if (loads.Count == _loadsApplied) return;
        for (; _loadsApplied < loads.Count; _loadsApplied++)
        {
            if (!_loads.TryGetValue(loads[_loadsApplied], out var load)) continue;
            if (load.Target == TileLoadInfo.Bg2Map) { ShowBg2Map(load); continue; }
            if (load.Target != TileLoadInfo.Bg) continue;
            var png = _loadSheets.TryGetValue(load.Chr, out var s) ? s : _loadSheets[load.Chr] = _session.Pack.ReadPng(_session.Stage.Chr[load.Chr].File);
            for (int i = 0; i < load.TileCount; i++)
            {
                int to = _loadBase + load.FirstTile + i;
                for (int y = 0; y < 8; y++)
                    for (int x = 0; x < 8; x++)
                        _chrTexels[(to / 16 * 8 + y) * ChrWidth + to % 16 * 8 + x] =
                            new Color((int)png.Indices![(i / 16 * 8 + y) * png.Width + i % 16 * 8 + x], 0, 0, 255);
            }
        }
        _chr.SetData(_chrTexels);
    }

    /// <summary>BG2 shown (null: a restart) or hidden after a "bg2map" load: stage 2's load 60 copies the HUD font over BG2's tilemap
    /// (Verified, video-memory dumps 31,200 on), and the screenshots 30,000-31,800 show the backdrop there, not those bytes as tiles
    /// (Hypothesis: how the original hides BG2 is not checked; docs/stage2-findings.md section 17).</summary>
    private void ShowBg2Map(TileLoadInfo? load) => _effect.Parameters["Bg2Shown"].SetValue(load == null ? 1f : 0f);

    // stage 6: the RAM tilemaps into the 64 x 64 map textures (a 32-row map repeated: the wrap at 256 lines), the tile base, the main screen's layers
    private void UpdateSix(SideViewFrame frame, Stage6View six, Vector2 bg2Motion)
    {
        var p = _effect.Parameters;
        p["Bg2Pos"].SetValue(new Vector2(frame.Bg2HScroll, frame.Bg2VScroll + 1) + bg2Motion);
        p["ChrBase"].SetValue((float)six.ChrBase);
        p["Subtract"].SetValue(new Vector3(six.Subtract & 31, six.Subtract >> 5 & 31, six.Subtract >> 10 & 31));
        int band = six.Laser?.Colour ?? six.Flash?.Colour ?? 0;
        p["BandSprites"].SetValue(six.Laser == null && six.Flash != null ? 1f : 0f);   // the flash adds on the sprites too ($2131 = $33), the laser not ($23)
        p["BandAdd"].SetValue(new Vector3(band & 31, band >> 5 & 31, band >> 10 & 31));
        p["Glow"].SetValue(Vector3.Zero);
        p["Bg1Shown"].SetValue(1f);   // the masks decide (MainMask, SubMask)
        p["Bg2Shown"].SetValue(six.Bg2Map != null ? 1f : 0f);
        p["MainMask"].SetValue((float)six.Main);
        p["SubMask"].SetValue((float)six.Sub);
        p["MathMask"].SetValue((float)six.Maths);
        if (!ReferenceEquals(six.Bg1Map, _six1Shown)) { Upload(_bg1Map, six.Bg1Map, six.Bg1Rows); _six1Shown = six.Bg1Map; }
        if (six.Bg2Map != null && !ReferenceEquals(six.Bg2Map, _six2Shown)) { Upload(_bg2Map, six.Bg2Map, six.Bg2Rows); _six2Shown = six.Bg2Map; }
    }

    private void Upload(Texture2D texture, ushort[] map, int rows)
    {
        for (int i = 0; i < _sixTexels.Length; i++)
        {
            int e = map[(i / 64 % rows) * 64 + i % 64];
            _sixTexels[i] = new Color(e & 0xFF, e >> 8, 0, 255);
        }
        texture.SetData(_sixTexels);
    }

    private Texture2D MapTexture(StageGrid grid) => Texture(grid.WidthInTiles, grid.HeightInTiles, StageRenderer.MapTexels(grid));

    private Texture2D IndexTexture(Axelay.Assets.Png.PngImage png) =>
        Texture(png.Width, png.Height, png.Indices!.Select(i => new Color((int)i, 0, 0, 255)).ToArray());

    private Texture2D Texture(int width, int height, Color[] texels)
    {
        var texture = new Texture2D(_device, width, height);
        texture.SetData(texels);
        return texture;
    }

    private Texture2D Texture1(Color[] texels) => Texture(texels.Length, 1, texels);

    public void Dispose()
    {
        foreach (var t in new Texture[] { _bg1Map, _bg2Map, _chr, _palette, _bg3Map, _bg3Chr, _font, _mode7Map, _mode7Chr, _white,
                     _lineScroll, _lineMode7, _lineExtra, _columns, _reference })
            t.Dispose();
        _hudTex?.Dispose();
        _spriteGpu.Dispose();
        _effect.Dispose();
        _batch.Dispose();
    }
}
