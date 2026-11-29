using Axelay.Assets.Pack;
using Axelay.Core.Stage;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Axelay.Game;

/// <summary>
/// Draws a stage's backdrop (sky gradient, BG1 ground, BG2 clouds, haze, the bend) from the pack and the Core's frame view
/// with one pixel shader (Shaders/Stage.fx). Reference mode: a 256x224 picture with one table entry per line, as the
/// console; native mode: drawn at the target's own size with the line tables interpolated (the smooth bend, roadmap
/// "Liberties in presentation").
/// </summary>
public sealed class StageRenderer : IStageRenderer
{
    public const int Width = 256, Lines = 224;
    private const int BossSplitRow = 64, Stage3SplitRow = 32;   // the second interrupt of request $0D, line $0320 + $20
    private const int ChrWidth = 16 * 8, ChrHeight = 64 * 8;

    private readonly GraphicsDevice _device;
    private readonly StageSession _session;
    private readonly Effect _effect;
    private readonly SpriteBatch _batch;
    private readonly bool _backdropMaths, _subtractMaths;
    private readonly Color[] _fixedBase, _fixedNow;   // the colour-maths constant per line: the pack's haze, and with stage 5's boss the dark ramp above the split
    private bool _fixedBoss;
    private readonly Texture2D _bg1Vram;   // the stage 3 boss's tilemap, 64x64 entries
    private readonly Color[] _bg1VramTexels = new Color[64 * 64];
    private int _bg1VramVersion = -1;
    private bool _bg1VramBound;
    private readonly Texture2D _lineBg2H;
    private readonly Color[] _bg2H = new Color[Lines];
    private readonly Texture2D _lineMotion;   // M16: per line the blend offsets of BG1 (x, y) and BG2 (x, y), original pixels
    private readonly Vector4[] _motionRows = new Vector4[Lines];
    private bool _motionShown;
    private readonly Texture2D _bg1Map, _bg2Map, _chr, _palette, _lineMapY, _lineMisc, _lineBackdrop, _lineFixed, _white;
    private readonly SpriteLayer _sprites;
    private readonly GpuSpriteLayer _spriteGpu;
    private readonly HudLayer? _hud;
    private readonly Texture2D? _hudTex;
    private bool _hudShown;
    private int _spriteFirstRow;
    private float _brightness = 1f;
    private readonly RenderTarget2D _reference;
    private readonly Color[] _mapY = new Color[Lines], _misc = new Color[Lines];
    private readonly int[] _firstRow;
    private readonly Color[] _paletteColours, _loadedColours;
    private int? _glow;
    private IReadOnlyDictionary<int, ushort>? _colours;
    private readonly Color[] _chrBase, _chrTexels, _bg1Texels;
    private readonly Dictionary<int, TileLoadInfo> _loads;
    private readonly Dictionary<string, Axelay.Assets.Png.PngImage> _loadSheets = [];
    private IReadOnlyList<int>? _loadsShown;
    private int _loadsApplied;
    private IReadOnlyDictionary<(int Column, int TileRow), ushort>? _clearedShown;
    private int _clearedApplied, _writtenVersion;
    private IReadOnlyDictionary<(int Column, int TileRow), ushort>? _writtenShown;

    public StageRenderer(GraphicsDevice device, StageSession session, string shaderPath)
    {
        _device = device;
        _session = session;
        _effect = new Effect(device, File.ReadAllBytes(shaderPath));
        _batch = new SpriteBatch(device);
        var pack = session.Pack;
        var stage = session.Stage;
        var data = session.ScrollData ?? throw new InvalidOperationException($"{session.Name} is not a top-view stage");

        _bg1Map = MapTexture(session.Layers[0]);
        _bg2Map = MapTexture(session.Layers[1]);
        _bg1Vram = new Texture2D(device, 64, 64);
        _firstRow = stage.Layers.Select(l => l.FirstRowRead).ToArray();

        // BG tiles 0-1023 (VRAM words $2000-$5FFF): the stage's sheet, then what the script's tile loads replace
        var sheet = pack.ReadPng(stage.Chr[stage.Layers[0].Chr].File);
        _chrBase = new Color[ChrWidth * ChrHeight];
        for (int i = 0; i < sheet.Indices!.Length && i < _chrBase.Length; i++) _chrBase[i] = new Color((int)sheet.Indices[i], 0, 0, 255);
        _chrTexels = (Color[])_chrBase.Clone();
        _chr = new Texture2D(device, ChrWidth, ChrHeight);
        _chr.SetData(_chrTexels);
        _loads = (stage.TileLoads ?? []).ToDictionary(l => l.Argument);
        _bg1Texels = MapTexels(session.Layers[0]);

        var colours = pack.ReadJson<PaletteFile>(stage.Palette).Raw;
        _loadedColours = colours.Select(Bgr555).ToArray();
        _paletteColours = (Color[])_loadedColours.Clone();
        _palette = Texture1(_paletteColours);
        _lineBackdrop = Texture1(data.Backdrop.Select(Bgr555).ToArray());
        _fixedBase = FixedColours(data.Haze);
        _fixedNow = (Color[])_fixedBase.Clone();
        _lineFixed = Texture1(_fixedBase);
        _backdropMaths = data.BackdropMaths;
        _subtractMaths = data.HazeSubtracts;
        _lineMapY = new Texture2D(device, Lines, 1);
        _lineMisc = new Texture2D(device, Lines, 1);
        _lineBg2H = new Texture2D(device, Lines, 1);
        _lineMotion = new Texture2D(device, Lines, 1, false, SurfaceFormat.Vector4);
        _lineMotion.SetData(_motionRows);
        Array.Fill(_bg2H, new Color(0, 0, 0, 255));
        _lineBg2H.SetData(_bg2H);
        _white = Texture1([Color.White]);
        _reference = new RenderTarget2D(device, Width, Lines);
        _sprites = new SpriteLayer(pack, stage, SpriteLayer.LoadoutOf(session.Run.Weapons.Slots));
        _spriteGpu = new GpuSpriteLayer(device, _sprites, Path.Combine(Path.GetDirectoryName(shaderPath) ?? "", "Sprites.mgfxo"));
        if (session.HudLayout != null && pack.Hud() is { } hudFile)
        {
            _hud = new HudLayer(pack, hudFile, session.HudLayout);
            _hudTex = new Texture2D(device, HudLayer.Width, HudLayer.Lines);
        }

        var p = _effect.Parameters;
        p["Bg1MapTex"].SetValue(_bg1Map);
        p["Bg2MapTex"].SetValue(_bg2Map);
        p["ChrTex"].SetValue(_chr);
        p["PaletteTex"].SetValue(_palette);
        p["LineMapYTex"].SetValue(_lineMapY);
        p["LineMiscTex"].SetValue(_lineMisc);
        p["LineBg2HTex"].SetValue(_lineBg2H);
        p["LineMotionTex"].SetValue(_lineMotion);
        p["LineBackdropTex"].SetValue(_lineBackdrop);
        p["LineFixedTex"].SetValue(_lineFixed);
        // above scanline 33 (picture row 32) the main screen holds only BG3 and the backdrop: the interrupt at line 32 switches
        // BG1 and the sprites on ($212C = $15), the one at line 36 adds BG2 ($17) (docs/ship-findings.md section 8)
        _spriteFirstRow = data.Bg2HiddenFirstLine - 1;
        p["SpriteFirstRow"].SetValue((float)_spriteFirstRow);
        p["Bg1MapSize"].SetValue(new Vector2(_bg1Map.Width, _bg1Map.Height));
        p["Bg2MapSize"].SetValue(new Vector2(_bg2Map.Width, _bg2Map.Height));
        p["ChrSize"].SetValue(new Vector2(ChrWidth, ChrHeight));
    }

    /// <summary>
    /// Fills the line tables from a frame view. Picture row r is scanline r + 1 (the console never shows scanline 0). The
    /// HDMA tables (scroll, backdrop, haze) are written in the gap after each scanline, so entry r lands on row r, and the
    /// hardware adds the scanline's own number to the vertical scroll: map row of row r (docs/scroll-findings.md section 0)
    /// Y = 32 x firstRowRead + 64 + (r + 1) + curve[r] + P, P = the (negative) position the table was built from. Changes
    /// made by the interrupt (BG2 hidden, the BG1 ground scroll) count real scanlines. BG2's entry 32 shows the row 512 px
    /// further back (a stale tilemap row on the console).
    /// </summary>
    public void Update(StageFrameView view, ViewMotion? motion = null)
    {
        var d = _session.ScrollData!;
        ApplyMotion(view, d, motion ?? ViewMotion.None);
        int Row(int layer, ushort tablePosition, int entry)
        {
            // table entry r is written in the gap after scanline r and shown on scanline r + 1, whose own number is added
            // (BG1 flat, the final boss: the register $1E22 - 1 on every line instead of the curve)
            int curve = layer == 0 && view.Bg1Flat ? -1 : d.Layers[layer].Curve[entry];
            int y = 32 * _firstRow[layer] + 64 + (entry + 1) + curve + (short)tablePosition;
            int fetched = layer == 0 ? view.Bg1Fetched : view.Bg2Fetched, perRow = layer == 0 ? 16 : 8;
            // each tilemap is a 512-pixel ring holding the 16 newest fetched map rows: a row outside them shows what the
            // ring holds there (the mid-boss moves BG1 and BG2 away from the rows fetched; normal play stays inside)
            if (fetched > 0)
            {
                int top = 32 * (_firstRow[layer] - (fetched - 1) / perRow);
                y = top + (((y - top) % 512) + 512) % 512;
                while (y < 0) y += 512;   // past the map's top nothing is fetched: the ring keeps the older row (StageGround.MapTileRow)
            }
            if (layer == 1 && entry == d.SkyLines) y -= 512;
            int height = _session.Layers[layer].HeightInTiles * 8;
            return ((y % height) + height) % height;
        }
        // a line that shows a row past the map's top
        bool PastTop(ushort tablePosition, int entry) => 32 * _firstRow[0] + 64 + (entry + 1) + d.Layers[0].Curve[entry] + (short)tablePosition < 0;
        var boss = view.Boss3;
        BindBossMap(boss);
        for (int row = 0; row < Lines; row++)
        {
            int line = Scanline(row);
            bool sky = row < d.SkyLines || !view.TablesBuilt;
            bool sky1 = view.Bg1Flat ? !view.TablesBuilt : sky;   // flat, BG1 shows on the top rows too (the boss reaches line 0)
            int y1 = sky1 ? 0 : Row(0, view.Bg1VLines is { } vLines ? (ushort)(vLines[row] + 1) : view.Bg1TablePosition, row), y2 = sky ? 0 : Row(1, view.Bg2TablePosition, row);
            if (!sky && view.Bg2Strip is { } strip)
            {
                // stage 5's boss: BG2's table as $05:BB19 builds it (Stage5Boss.Bg2Strip): above the strip BG2 at its position minus the shift, in the
                // strip one register value (the lines run on one for one), below it the position plus the shift
                int shift = strip.Shift, first = d.SkyLines + strip.Start, height2 = _session.Layers[1].HeightInTiles * 8;
                ushort p2 = view.Bg2TablePosition;
                y2 = row < first ? Row(1, (ushort)(p2 - shift), row)
                    : row >= first + strip.Length ? Row(1, (ushort)(p2 + shift), row)
                    : (Row(1, (ushort)(p2 - shift), first - 1) + (row - first + 1)) % height2;
            }
            if (boss != null) y1 = (view.Bg1TablePosition + row) & 0x1FF;   // the console's own tilemap, flat
            // stage 3: a row past the map's top reads empty (StageGround.BlankPastTop)
            bool blank = boss == null && view.MapBlankPastTop && !sky1 && PastTop(view.Bg1TablePosition, row);
            _mapY[row] = new Color(y1 & 0xFF, y1 >> 8, y2 & 0xFF, y2 >> 8);
            bool bg2 = !sky && (line < d.Bg2HiddenFirstLine || line > d.Bg2HiddenLastLine);
            int h1 = (line < d.Bg1GroundHScrollLine ? view.Bg1HScrollTop : view.Bg1HScrollGround) & 0xFFFF;
            if (boss?.Wave != null) h1 = boss.Wave[row % 32] & 0xFFFF;
            // the boss's IRQ: BG1 joins at line 64 in the fades (mode 2: all down the screen), never in mode 0 ($00:8FC1) nor in
            // mode 6 (the second fade's start: main $12, and the NMI's sub screen $212D = 0, $00:9582)
            bool split = view.Bg1HiddenLines > 0 && row >= Stage3SplitRow && row < Stage3SplitRow + view.Bg1HiddenLines;   // request $19
            bool bg1 = !sky1 && view.Bg1Shown && !blank && !split && (view.Bg1BottomRow < 0 || row < view.Bg1BottomRow) && boss?.Mode is not (0 or 6) && (boss == null || boss.Mode == 2 || row >= BossSplitRow);
            _misc[row] = new Color(bg1 ? 255 : 0, bg2 ? 255 : 0, h1 & 0xFF, h1 >> 8);
        }
        TextureUpload.Set(_lineMapY, _mapY);
        TextureUpload.Set(_lineMisc, _misc);
        if (view.Bg2Strip is { } ramp)
        {
            // stage 5's boss: the colour table $05:BC39 builds ($F404: $E0 + 0, 1, 2... on the last lines of the strip) subtracts a growing grey from BG2
            Array.Copy(_fixedBase, _fixedNow, _fixedBase.Length);
            int rise = (ramp.Length - 1) / 2, last = d.SkyLines + ramp.Start + ramp.Length - 1;
            for (int n = 0; n <= rise; n++)
                if (last - rise + n is >= 0 and var line && line < _fixedNow.Length) _fixedNow[line] = new Color(n * 255 / 31, n * 255 / 31, n * 255 / 31, 255);
            if (last + 1 < _fixedNow.Length) _fixedNow[last + 1] = new Color(2 * 255 / 31, 2 * 255 / 31, 2 * 255 / 31, 255);   // the table's last byte pair: $E2, then $E0
            if (last + 2 < _fixedNow.Length) _fixedNow[last + 2] = new Color(0, 0, 0, 255);
            TextureUpload.Set(_lineFixed, _fixedNow);
            _fixedBoss = true;
        }
        else if (_fixedBoss) { TextureUpload.Set(_lineFixed, _fixedBase); _fixedBoss = false; }
        ApplyTileLoads(view.TileLoads);
        ApplyClears(view.Bg1Cleared, view.Bg1Written, view.Bg1WrittenVersion);
        _spriteGpu.Update(view.Sprites, view.ShipFrame, view.EnemyTileFrame, view.TileLoads);
        _spriteGpu.Offsets = (motion ?? ViewMotion.None).Sprites;
        if (view.Colours != _colours || (view.GlowColour != _glow && view.GlowColour is not null))
        {
            // the pack's palette with the entries the logic changed (the mid-boss's blends) and the ship's engine glow
            Array.Copy(_loadedColours, _paletteColours, _loadedColours.Length);
            if (view.Colours != null) foreach (var (index, colour) in view.Colours) _paletteColours[index] = Bgr555(colour);
            if ((view.GlowColour ?? _glow) is { } glow) _paletteColours[Axelay.Core.Player.Ship.GlowColourIndex] = Bgr555(glow);
            TextureUpload.Set(_palette, _paletteColours);
            _colours = view.Colours;
            _glow = view.GlowColour ?? _glow;
        }
        for (int row = 0; row < Lines; row++) { int w = view.Bg2HLines is { } wave ? wave[row] : 0; _bg2H[row] = new Color(w & 0xFF, w >> 8, 0, 255); }
        TextureUpload.Set(_lineBg2H, _bg2H);
        _effect.Parameters["Bg2HScroll"].SetValue(view.Bg2HLines != null ? 0f : (float)view.Bg2HScroll);
        _effect.Parameters["Bg1Maths"].SetValue(view.Bg1Maths && view.Bg1BottomRow < 0 ? 1f : 0f);   // stage 5's boss: the maths ($2131 = $82) leave BG1 alone
        _effect.Parameters["BackdropMaths"].SetValue(_backdropMaths ? 1f : 0f);
        _effect.Parameters["SubtractMaths"].SetValue(_subtractMaths ? 1f : 0f);
        // the boss's layers by the IRQ's mode ($00:8FDC-$902C, stage3-findings.md section 15)
        int bossMode = boss?.Mode ?? -1;
        // $00:8F9D by $0700: 1 BG2 on the sub screen; 3, 4, 5 BG1 there ($212D = 1; 4 also keeps BG1 on the main screen, one
        // frame, drawn as 3); 6 none (the NMI's $212D = 0: the fixed colour is added, $2131 = $32 from line 64)
        bool bg1Added = bossMode is 3 or 4 or 5, bg2Added = bossMode == 1, fixedAdded = bossMode == 6;
        _effect.Parameters["Bg1Sub"].SetValue(view.Bg1Sub || bg1Added ? 1f : 0f);
        _effect.Parameters["Bg2Sub"].SetValue(bg2Added ? 1f : 0f);
        _effect.Parameters["MosaicSize"].SetValue((float)(boss?.MosaicSize ?? 1));
        _effect.Parameters["SubFirstRow"].SetValue(bg1Added || bg2Added || fixedAdded ? (float)BossSplitRow : 0f);
        _effect.Parameters["SubBackdrop"].SetValue(bg1Added || bg2Added || fixedAdded ? 1f : 0f);
        // stage 3's $2131: sprites of palettes 4-7 in the maths (not in the boss's mode 2, $2131 = 2); stage 1 is not changed: Hypothesis there
        _effect.Parameters["SpriteMaths"].SetValue(view.MapBlankPastTop && bossMode != 2 ? 1f : 0f);
        if (bossMode == 2) _effect.Parameters["Bg1Maths"].SetValue(0f);
        // the requests whose NMI keeps the sprites on the main screen above line 32 (stage 1's final boss, $0E; stage 3's 9, $19,
        // $0D; StageFrameView.SpritesAbove)
        _effect.Parameters["SpriteFirstRow"].SetValue(view.SpritesAbove ? 0f : (float)_spriteFirstRow);
        _effect.Parameters["Brightness"].SetValue(view.Brightness / 15f);   // matches Mesen: 31 at brightness 11 -> 22
        _brightness = view.Brightness / 15f;
        _hudShown = _hud != null && view.Hud != null;
        if (_hudShown)
        {
            _hud!.Paint(view.Hud!, _paletteColours);
            TextureUpload.Set(_hudTex!, _hud.Texels);
        }
    }

    /// <summary>M16 step 4: the blend offsets per picture row (<see cref="ViewMotion"/>), BG1 x by the ground line as the scrolls
    /// (the stage 3 boss's wave by its 32 entries), the per-line tables row by row; uploaded only while not all zero.</summary>
    private void ApplyMotion(StageFrameView view, ScrollFile d, ViewMotion motion)
    {
        bool zero = motion.IsZero;
        if (zero && !_motionShown) return;
        for (int row = 0; row < Lines; row++)
        {
            if (zero) { _motionRows[row] = Vector4.Zero; continue; }
            float x1 = view.Boss3?.Wave != null ? motion.Wave?[row % 32] ?? 0 : Scanline(row) < d.Bg1GroundHScrollLine ? motion.Bg1TopX : motion.Bg1.X;
            float y1 = motion.Bg1VLines is { } v1 && row < v1.Length ? v1[row] : motion.Bg1.Y;
            float x2 = motion.Bg2HLines is { } h2 && row < h2.Length ? h2[row] : motion.Bg2.X;
            _motionRows[row] = new Vector4(x1, y1, x2, motion.Bg2.Y);
        }
        TextureUpload.Set(_lineMotion, _motionRows);
        _motionShown = !zero;
    }

    // while the boss shows, BG1 is read from its own 64x64 tilemap (the console's four screens)
    private void BindBossMap(Axelay.Core.Enemies.Stage3BossView? boss)
    {
        bool want = boss != null;
        if (want != _bg1VramBound)
        {
            _effect.Parameters["Bg1MapTex"].SetValue(want ? _bg1Vram : _bg1Map);
            _effect.Parameters["Bg1MapSize"].SetValue(want ? new Vector2(64, 64) : new Vector2(_bg1Map.Width, _bg1Map.Height));
            _bg1VramBound = want;
        }
        if (boss == null || boss.TilemapVersion == _bg1VramVersion) return;
        _bg1VramVersion = boss.TilemapVersion;
        for (int word = 0; word < 0x1000; word++)
        {
            int column = (word & 0x1F) + ((word & 0x400) != 0 ? 32 : 0), row = (word >> 5 & 0x1F) + ((word & 0x800) != 0 ? 32 : 0);
            int e = boss.Tilemap[word];
            _bg1VramTexels[row * 64 + column] = new Color(e & 0xFF, e >> 8, 0, 255);
        }
        TextureUpload.Set(_bg1Vram, _bg1VramTexels);
    }

    /// <summary>Draws into <paramref name="area"/> of the current target: reference mode via the 256x224 picture scaled up
    /// with hard edges, native mode straight at the area's size.</summary>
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
        Compose(area, Smooth);
        DrawHud(area);
    }

    /// <summary>Native mode: the bend smooth at the window's size (true, default) or one table entry per original line (false; the
    /// F9 option). Picture checks render smooth.</summary>
    public bool Smooth { get; set; } = true;

    /// <summary>The reference picture (256x224, one entry per line).</summary>
    public RenderTarget2D RenderReference()
    {
        _device.SetRenderTarget(_reference);
        Compose(new Rectangle(0, 0, Width, Lines), smooth: false);
        DrawHud(new Rectangle(0, 0, Width, Lines));
        _device.SetRenderTarget(null);
        return _reference;
    }

    /// <summary>The native picture at <paramref name="width"/> x <paramref name="height"/> (what the window shows in native
    /// mode, for picture checks); the caller disposes it.</summary>
    public RenderTarget2D RenderNative(int width, int height)
    {
        var target = new RenderTarget2D(_device, width, height);
        _device.SetRenderTarget(target);
        _device.Clear(Color.Black);
        Compose(new Rectangle(0, 0, width, height), smooth: true);
        DrawHud(new Rectangle(0, 0, width, height));
        _device.SetRenderTarget(null);
        return target;
    }

    private void Compose(Rectangle area, bool smooth)
    {
        _effect.Parameters["SpriteTex"].SetValue(_spriteGpu.Prepare(area.Width, area.Height));
        _effect.Parameters["Smooth"].SetValue(smooth ? 1f : 0f);
        _batch.Begin(SpriteSortMode.Immediate, BlendState.Opaque, SamplerState.PointClamp, effect: _effect);
        _batch.Draw(_white, area, Color.White);
        _batch.End();
    }

    /// <summary>The HUD over the top 32 lines of <paramref name="area"/> (hard edges; dimmed by the brightness like the rest).</summary>
    private void DrawHud(Rectangle area)
    {
        if (!_hudShown) return;
        // stage 5's HUD sits one row higher than the other stages' (the screenshots: 90 % of the rows above line 36 at this shift, 79-85 % without; Hypothesis: its NMI sets the BG3 vertical scroll to 1)
        int up = _session.Name == "stage5" ? area.Height / Lines : 0;
        var top = new Rectangle(area.X, area.Y - up, area.Width, area.Height * HudLayer.Lines / Lines);
        _batch.Begin(blendState: BlendState.NonPremultiplied, samplerState: SamplerState.PointClamp);
        _batch.Draw(_hudTex, top, new Color(_brightness, _brightness, _brightness, 1f));
        _batch.End();
    }

    /// <summary>The scanline shown on picture row <paramref name="row"/>: the 224 visible lines are scanlines 1-224.</summary>
    private static int Scanline(int row) => row + 1;

    /// <summary>The script's BG tile loads so far (stage.json `tileLoads`): applied in order; a shorter or different list
    /// (a restart) starts again from the stage's own tiles. Sprite loads go to the sprite layer.</summary>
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
                int from = i, to = load.FirstTile + i;
                for (int y = 0; y < 8; y++)
                    for (int x = 0; x < 8; x++)
                        _chrTexels[(to / 16 * 8 + y) * ChrWidth + to % 16 * 8 + x] =
                            new Color((int)png.Indices![(from / 16 * 8 + y) * png.Width + from % 16 * 8 + x], 0, 0, 255);
            }
        }
        _chr.SetData(_chrTexels);
    }

    /// <summary>BG1 tiles cleared in video memory (the frame view's <c>Bg1Cleared</c>): the map texture shows the entry bits that
    /// remain; then the tiles enemy code wrote (the frame view's <c>Bg1Written</c>, the final boss's picture) over them, again
    /// whenever their version changes. A different or smaller set (a restart) starts again from the map.</summary>
    private void ApplyClears(IReadOnlyDictionary<(int Column, int TileRow), ushort>? cleared,
        IReadOnlyDictionary<(int Column, int TileRow), ushort>? written, int writtenVersion)
    {
        cleared ??= new Dictionary<(int, int), ushort>();
        written ??= new Dictionary<(int, int), ushort>();
        bool restart = !ReferenceEquals(cleared, _clearedShown) || cleared.Count < _clearedApplied ||
                       !ReferenceEquals(written, _writtenShown) || writtenVersion < _writtenVersion;
        if (restart)
        {
            bool dirty = _clearedApplied > 0 || _writtenVersion > 0;
            _clearedShown = cleared;
            _writtenShown = written;
            _clearedApplied = 0;
            _writtenVersion = 0;
            if (dirty) { var fresh = MapTexels(_session.Layers[0]); Array.Copy(fresh, _bg1Texels, fresh.Length); _bg1Map.SetData(_bg1Texels); }
        }
        if (cleared.Count == _clearedApplied && writtenVersion == _writtenVersion) return;
        int width = _session.Layers[0].WidthInTiles;
        foreach (var ((column, row), keep) in cleared)
        {
            int e = _session.Layers[0].EntryAt(column, row) & keep;
            _bg1Texels[row * width + column] = new Color(e & 0xFF, e >> 8, 0, 255);
        }
        foreach (var ((column, row), e) in written)
            _bg1Texels[row * width + column] = new Color(e & 0xFF, e >> 8, 0, 255);
        _clearedApplied = cleared.Count;
        _writtenVersion = writtenVersion;
        TextureUpload.Set(_bg1Map, _bg1Texels);
    }

    private Texture2D MapTexture(StageGrid grid)
    {
        var texture = new Texture2D(_device, grid.WidthInTiles, grid.HeightInTiles);
        texture.SetData(MapTexels(grid));
        return texture;
    }

    internal static Color[] MapTexels(StageGrid grid)
    {
        var texels = new Color[grid.WidthInTiles * grid.HeightInTiles];
        for (int y = 0; y < grid.HeightInTiles; y++)
            for (int x = 0; x < grid.WidthInTiles; x++)
            {
                int e = grid.EntryAt(x, y) & 0xFFFF;
                texels[y * grid.WidthInTiles + x] = new Color(e & 0xFF, e >> 8, 0, 255);
            }
        return texels;
    }

    private Texture2D Texture1(Color[] texels)
    {
        var texture = new Texture2D(_device, texels.Length, 1);
        texture.SetData(texels);
        return texture;
    }

    /// <summary>A 15-bit SNES colour with each 5-bit channel stored as v x 255 / 31, so the shader gets v back exactly.</summary>
    internal static Color Bgr555(int c) => new((c & 31) * 255 / 31, (c >> 5 & 31) * 255 / 31, (c >> 10 & 31) * 255 / 31, 255);

    /// <summary>
    /// The colour-maths constant per line from the $2132 bytes: bits 5/6/7 select red/green/blue, bits 0-4 the intensity;
    /// channels a write does not select keep their value (so the state carries over from the previous line, and from the
    /// end of the previous frame into line 0). Each 5-bit channel is stored as v x 255 / 31.
    /// </summary>
    private static Color[] FixedColours(IReadOnlyList<int> bytes)
    {
        var rgb = new int[3];
        var colours = new Color[bytes.Count];
        for (int pass = 0; pass < 2; pass++)          // the first pass only finds the state the frame ends with
            for (int line = 0; line < bytes.Count; line++)
            {
                int b = bytes[line];
                for (int c = 0; c < 3; c++) if ((b & 0x20 << c) != 0) rgb[c] = b & 31;
                colours[line] = new Color(rgb[0] * 255 / 31, rgb[1] * 255 / 31, rgb[2] * 255 / 31, 255);
            }
        return colours;
    }

    public void Dispose()
    {
        foreach (var t in new Texture[] { _bg1Vram, _bg1Map, _bg2Map, _chr, _palette, _lineMapY, _lineMisc, _lineBg2H, _lineMotion, _lineBackdrop, _lineFixed, _white, _reference })
            t.Dispose();
        _hudTex?.Dispose();
        _spriteGpu.Dispose();
        _effect.Dispose();
        _batch.Dispose();
    }
}
