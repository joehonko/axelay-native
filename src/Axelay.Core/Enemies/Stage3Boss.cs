using Axelay.Core.Objects;
using Axelay.Core.Stage;

namespace Axelay.Core.Enemies;

/// <summary>
/// Stage 3's boss (pool B type $41; docs/stage3-findings.md section 14): init $03:A336, step $03:A3C4. A machine drawn on BG1 that
/// moves by moving the layer: it writes the scroll ($1E20 from $0622-$0625, $1E22 from $061E-$0620) and its parts follow the
/// difference ($0616, $0618). Parent states (+0E): 0 the core $5D arrives and its pods $B1 fall, 1 fade-in ($0702 = $100),
/// 2 first form (eight rotating parts $48), 3 stops, 4 and 5 load the second form's art, 6 fade ($0702 = $180), 7 second form
/// (emitters $1F, $B5, $AA), 8 destroyed, 9 explosions, 10 sinks off to the end. The palette, tile and video work is the rendering
/// pass's (step 12i); none of it is record data, except the random draw of $05:DA17.
/// </summary>
/// <summary>Stage 3's boss picture for the renderer: BG1's tilemap as the console's words $0000-$0FFF, <see cref="Mode"/> $0700 (the IRQ's layers,
/// $00:8FDC-$902C: 0 BG2 and sprites; 1 BG1 and sprites, BG2 added; 2 BG1, BG2 and sprites, colour maths on BG2 only; 3, 4, 6 BG2 and sprites, BG1
/// added; 5 the same, sinking), the 32 per-line BG1 scrolls while the wave is on, and the mosaic's size.</summary>
public sealed record Stage3BossView(ushort[] Tilemap, int TilemapVersion, int Mode, int[]? Wave, int MosaicSize);

public sealed class Stage3Boss
{
    public const int Type = 0x41, Core = 0x5D, Pod = 0xB1, Part = 0x48, Spark = 0x45, Blast = 0xAB, Emitter = 0xB5, Gun = 0xAA, GunShot = 0xE0;
    public const ushort Debris = 0x15, Column = 0x1F, ColumnPiece = 0x1E, Shot = 0x13;

    private const int Boss = 0;

    /// <summary>Steps between the second-form art's two load entries, and from the last entry until the fade may start: the wait on
    /// $ED and $DB (a decompression, then 1 KB a frame in the interrupt). Taken from the capture (58,786 / 58,811 / 58,818): **Hypothesis**
    /// that they are constant.</summary>
    private const int LoadSteps = 24, CopyDoneSteps = 6;

    /// <summary>Replay seam (M6 step 9): the original body's +0E (state) and +10 (timer) after this step; when set, the two waits on the
    /// second form's art end where the original's did instead of after <see cref="LoadSteps"/> and <see cref="CopyDoneSteps"/> (easy waited
    /// 7 frames longer for the second load: the decompression's time, not the level).</summary>
    public Func<(int State, int Timer)?>? OriginalBody { get; set; }

    private readonly EnemySystem _e;
    private readonly IReadOnlyList<int> _table, _perspective, _partOrigins;

    private ushort _y061E, _x0622, _x0624;   // $061E, $0622, $0624: BG1 Y and X in 1/256 pixels
    private byte _b0620;                     // $0620: never changed by the adds, so $1E22's high byte stays
    private ushort _speedY, _speedX;         // $061A, $061C
    private ushort _lastPixels, _lastY;      // $0612, $0614
    private ushort _deltaX, _deltaY;         // $0616, $0618
    private ushort _originX, _originY;       // $0626, $0628
    private ushort _flatY;                   // $062E: the boss's Y before the perspective table $1B:F8D2
    private ushort _curve, _timer;           // $062A, $062C
    private int _partsLost;                  // $0630
    private int _move;                       // $0632
    private bool _columnsOut;                // $0636
    private ushort _extraY;                  // $063A
    private ushort _targetX, _targetY;       // $063C, $063E
    private bool _bounced;                   // $0640
    private readonly byte[] _columnFlags = new byte[6];   // $0646..: also the word counted down in state 10
    private int _blast;                      // $0654
    private bool _armed;                     // $0658
    private ushort _coreBox;                 // $065A
    private int _fade;                       // $0702
    private int _loads, _loadWait;           // $0610 and the wait on $ED, $DB
    private int _colourWeight;               // $0652: 255 stops it
    private int _colourMode;                 // $0656
    private int _hitFade = 0xFF;             // $0650
    private readonly int[] _shadow44 = new int[3], _shadow236 = new int[3];   // $7E:2058, $7E:21D8

    /// <summary>$0700: the interrupt's mode for the boss's fades (1 and 3 the wave, 2 the fight, 4, 5 and 6; stage3-findings.md section 15).</summary>
    public int PictureMode { get; private set; }

    /// <summary>$420C bit 7: BG1's per-line wave ($7E:F600) is on, with this amplitude ($00:AFD6).</summary>
    public bool WaveOn { get; private set; }
    public int WaveAmplitude { get; private set; }

    /// <summary>$0642: the mosaic's source; $05:DA21 writes its high nibble to the register $2106 (BG1) while it is not 0.</summary>
    private int _mosaic;

    /// <summary>The mosaic's size in pixels (1: none).</summary>
    public int MosaicSize { get; private set; } = 1;

    private void Mosaic(int value)
    {
        _mosaic = value & 0xFF;
        if (_mosaic != 0) MosaicSize = (_mosaic >> 4) + 1;   // $05:DA21
    }

    /// <summary>The picture after this step (the renderer's; null before the boss).</summary>
    public Stage3BossView? View() => Tilemap == null ? null : new Stage3BossView(Tilemap, TilemapVersion, PictureMode, WaveOn ? _wave : null, MosaicSize);

    private readonly int[] _wave = new int[32];   // $7E:F702: BG1's horizontal scroll per line, the 32 words repeating
    private ushort _wavePhase;                    // $7E:F7FE

    // $00:AFD6
    private void Wave(int amplitude)
    {
        WaveAmplitude = amplitude;
        _wavePhase += 0x10;
        for (int k = 0; k < 32; k++)
        {
            int sine = (short)_e.Tables.SineE329[_wavePhase + 8 * k & 0xFF];
            int value = (short)(sine << 4);
            int product = Math.Abs((int)value) * (amplitude & 0x7F);
            int high = (value < 0 ? -product : product) >> 16;   // $02:B886, the top byte of the 24-bit signed product
            _wave[k] = (ushort)((sbyte)high + _e.HScroll!.Pixels);
        }
    }

    private void DrawList(int list)
    {
        var writes = _e.Data.Table($"picture{list:X4}");
        for (int k = 0; k + 1 < writes.Count; k += 2) Tilemap![writes[k] & 0xFFF] = (ushort)writes[k + 1];
        TilemapVersion++;
    }

    public int TilemapVersion { get; private set; }

    // the lists of $01:ED5B, $01:EDB9 by the wait's count (every 16 steps: $50, $40, .. $10)
    private static readonly int[] FirstLists = [0xED9D, 0xED8F, 0xED81, 0xED73, 0xED65], SecondLists = [0xEDFB, 0xEDED, 0xEDDF, 0xEDD1, 0xEDC3];

    /// <summary>BG1's tilemap ($0000-$0FFF) while the boss shows: the tiles $04:B899 wrote; nothing else reaches it past the map's top. Null before the boss.</summary>
    public ushort[]? Tilemap { get; private set; }

    private int Colour(int address) => _e.Data.Table("colours3")[(address - 0xF9C7) / 2];

    public Stage3Boss(EnemySystem enemies)
    {
        _e = enemies;
        _table = _e.Data.Table("boss41");
        _perspective = _e.Data.Table("perspective41");
        _partOrigins = _e.Data.Table("partOrigins41");
        _e.RegisterInit(Type, Init);
        _e.RegisterEnemy(Type, Step);
        _e.RegisterEnemy(Core, StepCore);
        _e.RegisterEnemy(Pod, StepPod);
        _e.RegisterEnemy(Part, StepPart);
        _e.RegisterEnemy(Spark, StepSpark);
        _e.RegisterEnemy(Blast, StepBlast);
        _e.RegisterEnemy(Emitter, StepEmitter);
        _e.RegisterEnemy(Gun, StepGun);
        _e.RegisterEnemy(GunShot, StepGunShot);
        _e.RegisterBullet(Debris, StepDebris);
        _e.RegisterBullet(Column, StepColumn);
        _e.RegisterBullet(ColumnPiece, StepColumnPiece);
        _e.RegisterBullet(Shot, StepShot);
    }

    private StageScroll Scroll => _e.Scroll ?? throw new InvalidOperationException("the boss needs the stage scroll");
    private SpriteList? Sprites => _e.Sprites;
    private ObjectRecord Parent => _e.PoolB.Slots[Boss];
    private int ParentAddress => _e.PoolB.AddressOf(Boss);

    private int Tab(int address) => _table[address - 0xEE1B];
    private int TabWord(int address) => Tab(address) | Tab(address + 1) << 8;

    // the record a +16 points at
    private ObjectRecord PoolBAt(int address) => _e.PoolB.Slots[(address - _e.PoolB.FirstAddress) / ObjectPool.RecordSize];
    private ObjectRecord PoolAAt(int address) => _e.PoolA.Slots[(address - _e.PoolA.FirstAddress) / ObjectPool.RecordSize];

    // $03:AF1E: Y through the word table $1B:F8D2 (by the high byte), halved, bytes swapped
    private ushort Flat(ushort y)
    {
        int w = _perspective[y >> 8] >> 1;
        return (ushort)((w & 0xFF) << 8 | w >> 8);
    }

    private static ushort Abs(int v) { v = (short)v; return (ushort)(v < 0 ? -v : v); }
    private static ushort Neg(int v) => (ushort)-v;
    private static bool Below(int a, int b) => (short)(a - b) < 0;   // the original's CMP / BMI

    // $02:BBEF: the $01:E529 velocity ($90, $92)
    private (int Vx, int Vy) VelocityE529(int angle) =>
        ((short)_e.Tables.SineE529[angle & 0xFF], (short)(_e.Tables.SineE529[((angle ^ 0x80) + 0x40) & 0xFF] << 1));

    // $03:A336
    private void Init(ScriptRecord record)
    {
        var r = Parent;
        r.Kind = (ushort)record.Type;
        r.Mode = 0;
        r.Size = 0;
        r.Hit = 0;
        r.B = 0x52;
        r.A = 0;
        r.C = 0;
        r.D = 0;
        r.Y = 0xA400;
        r.X = 0x4000;
        _flatY = 0xA400;
        _e.SectionMode = Type;
        _e.Script!.PaletteRequest = 0x0D;
        _e.HScroll!.SetPixels(0);
        _y061E = _x0622 = _x0624 = _speedX = _speedY = _lastPixels = _lastY = _deltaX = _deltaY = _originX = _originY = 0;
        _b0620 = 0;
        _curve = _timer = _extraY = _targetX = _targetY = _coreBox = 0;
        _partsLost = _move = _blast = _fade = _loads = _loadWait = 0;
        _columnsOut = _bounced = _armed = false;
        Array.Clear(_columnFlags);
        _colourWeight = _colourMode = 0;
        _hitFade = 0xFF;
        PictureMode = 0;
        WaveOn = false;
        WaveAmplitude = 0;
        _mosaic = 0;
        MosaicSize = 1;
        Tilemap = new ushort[0x1000];
        TilemapVersion = 0;
        _e.Bg1Flat = true;   // $420C = $78: the boss scrolls BG1 as one
    }

    // $03:A3C4
    private After Step(int slot, ObjectRecord r)
    {
        r.X += _deltaX;
        _flatY += _deltaY;
        r.Y = Flat(_flatY);
        if (r.A is >= 4 and < 7) Sprites?.DrawShip(0xF37E, r.X, r.Y);
        return r.A switch
        {
            0 => Arrive(r),
            1 => FadeIn(r),
            2 => FirstForm(r),
            3 => Stopping(r),
            4 => LoadArt(r),
            5 => WaitFade(r),
            6 => FadeSecond(r),
            7 => SecondForm(r),
            8 => Destroyed(r),
            9 => Exploding(r),
            _ => Sinking(r),
        };
    }

    // $03:A413: waits for BG2 to stop, makes the core and waits for it; then $52 steps of palette work ($00:D44F starts the fade count)
    private After Arrive(ObjectRecord r)
    {
        if (Scroll.Bg2.Speed != 0) return After.Keep;
        if (r.D == 0)
        {
            MakeCore();
            r.D = 1;
        }
        if (r.C == 0) return After.Keep;
        if (r.B == 0x52) StartFirstFade();
        if (--r.B != 0)
        {
            if ((r.B & 0xF) == 0) DrawList(FirstLists[(r.B - 0x10) >> 4]);
            return After.Keep;
        }
        r.A++;
        r.C = 0;
        r.D = 0;
        r.B = 0x20;
        _colourWeight = 0;
        return After.Keep;
    }

    // $03:A476: $00:D495 counts the fade; then the eight parts
    private After FadeIn(ObjectRecord r)
    {
        if (!FirstFade()) return After.Keep;
        r.A++;
        for (int n = 0; n < 8; n++) MakePart(n);
        ushort y = Scroll.Bg1.Position;
        _y061E = (ushort)(_y061E & 0xFF | y << 8);   // $061F, a word
        _b0620 = (byte)(y >> 8);
        _lastY = y;
        _move = 0;
        r.B = 0x180;
        _blast = 0;
        return After.Keep;
    }

    // $03:A4CD
    private After FirstForm(ObjectRecord r)
    {
        Move(r);
        Layer();
        Differences();
        if (_partsLost < 8)
        {
            if (r.B == 0x120) return After.Keep;
            if (--r.B == 0x120) _armed = true;
            return After.Keep;
        }
        if (--r.B == 0)
        {
            DrawList(0xEDAB);
            r.A++;
            r.B = 0x10;
            _armed = false;
            return After.Keep;
        }
        if (r.B >= 0x60)
        {
            if ((r.B & 0xF) != 0) return After.Keep;
            _e.Sounds.Add(0x45);
        }
        else if ((r.B & 8) == 0) return After.Keep;
        _targetX = r.X;
        _targetY = (ushort)(_flatY + 0x3800);
        MakeBlast();
        return After.Keep;
    }

    // $03:A554
    private After Stopping(ObjectRecord r)
    {
        Move(r);
        Layer();
        Differences();
        if (_speedY == 0 && _speedX == 0)
        {
            r.A++;
            _colourWeight = 0;
        }
        return After.Keep;
    }

    // $03:A57B: two entries of $04:A863 (the first through a decompression), each when the last has finished
    private After LoadArt(ObjectRecord r)
    {
        bool running = _loadWait > 0;
        if (running) _loadWait--;
        if (_loads == 1 && OriginalBody?.Invoke() is { } o) running = o.State == r.A;
        if (running) return After.Keep;
        _e.Script!.AddTileLoad(_loads == 0 ? 0x1A : 0x4D);   // the entries at $01:EE23: the second form's BG tiles
        if (++_loads == 2)
        {
            r.A++;
            r.B = 0x52;
            _loadWait = CopyDoneSteps;
        }
        else _loadWait = LoadSteps;
        return After.Keep;
    }

    // $03:A615
    private After WaitFade(ObjectRecord r)
    {
        bool running = _loadWait > 0;
        if (running) _loadWait--;
        if (r.B == 0x52 && OriginalBody?.Invoke() is { } o) running = o.State == r.A && o.Timer == 0x52;
        if (running) return After.Keep;
        if (r.B == 0x52) StartSecondFade();
        if (--r.B == 0)
        {
            r.A++;
            _colourMode = 1;
        }
        else if ((r.B & 0xF) == 0) DrawList(SecondLists[(r.B - 0x10) >> 4]);
        return After.Keep;
    }

    // $03:A662: $00:D5AC counts the fade; then the second form
    private After FadeSecond(ObjectRecord r)
    {
        Colours();
        if (!SecondFade()) return After.Keep;
        r.A++;
        _move = 5;
        _curve = 0;
        _timer = 0x20;
        _flatY += 0x1000;
        for (int n = 0; n < 6; n++) MakeEmitter(n);
        r.B = 0x60;
        _hitFade = 0xFF;
        return After.Keep;
    }

    // $03:A6B1
    private After SecondForm(ObjectRecord r)
    {
        if (r.B != 0 && --r.B == 0)
        {
            _armed = true;
            r.Size = 0xFF;
            r.Hit = 0;
            r.Mode = 0x0C06;
        }
        Colours();
        Move(r);
        if (r.Hit != 0)
        {
            if (EnemySystem.TakeDamage(r))
            {
                r.A++;
                r.Mode = 0;
                return After.Keep;
            }
            _e.Sounds.Add(9);
            _mosaic = 0x20;
            _hitFade = 0xF0;
            if (_move == 6) _extraY = 0x200;
        }
        HitFade();
        Mosaic(_mosaic);
        if (_mosaic != 0) _mosaic -= 4;
        Layer();
        Differences();
        if (_extraY != 0) _extraY -= 0x80;
        if (_columnsOut) return After.Keep;
        int first = _e.Rng.Next() & 1;
        MakeColumn(first);
        int second;
        do second = _e.Rng.Next() & 3; while (second == first);
        MakeColumn(second);
        MakeGuns();
        _columnsOut = true;
        return After.Keep;
    }

    // $03:A760
    private After Destroyed(ObjectRecord r)
    {
        Mosaic(_e.Rng.Next() & 0x3F);   // $05:DA17: the flash's strength
        DrawList(0xEE09);
        r.A++;
        _e.Sounds.Add(0x60);
        _e.AddScore(0x3000);
        r.B = 0x60;
        _blast = 0;
        _targetX = r.X;
        _targetY = _flatY;
        _extraY = 0;
        _colourMode = 2;
        _colourWeight = 0xA0;
        return After.Keep;
    }

    // $03:A7A3
    private After Exploding(ObjectRecord r)
    {
        Colours();
        Mosaic(_e.Rng.Next() & 0x3F);   // $05:DA17
        if (--r.B == 0)
        {
            r.A++;
            PictureMode = 5;
            _columnFlags[0] = 0xFF;
            _columnFlags[1] = 0;
            _speedY = 0xFF80;
            _speedX = 0;
            _e.Ship.StartStageEnd();   // $00:B9C1
            return After.Keep;
        }
        if ((r.B & 8) != 0) MakeBlast();
        return After.Keep;
    }

    // $03:A7E3
    private After Sinking(ObjectRecord r)
    {
        Colours();
        FadeOut();
        ushort travelled = Neg(Scroll.Bg1.Position);
        if (travelled >= 0x27C8 && _columnFlags[0] == 0)
        {
            MosaicSize = 1;   // $2106 = 0
            return After.Free;
        }
        Layer();
        Differences();
        Mosaic(_e.Rng.Next() & 0x3F);   // $05:DA17
        if (Neg(Scroll.Bg1.Position) >= 0x27F0) _speedY = 0;
        return After.Keep;
    }

    // $00:D44F
    private void StartFirstFade()
    {
        WaveOn = true;
        WaveAmplitude = 0;
        PictureMode = 1;
        _fade = 0x100;
        for (int e = 81; e <= 86; e++) _e.Palette.Set(e, 0);
        for (int e = 92; e <= 94; e++) _e.Palette.Set(e, 0);
    }

    // $00:D495: true at the end
    private bool FirstFade()
    {
        if (--_fade == 0)
        {
            WaveOn = false;
            PictureMode = 2;
            return true;
        }
        Wave(_fade >> 1);
        int m = ~_fade & 0xFF;
        for (int k = 0; k < 6; k++) _e.Palette.Set(81 + k, PaletteBuffer.Scale(Colour(0xFA2B + 2 * k), m));
        for (int k = 0; k < 3; k++) _e.Palette.Set(92 + k, PaletteBuffer.Scale(Colour(0xFA41 + 2 * k), m));
        return false;
    }

    // $00:D573
    private void StartSecondFade()
    {
        WaveOn = true;
        WaveAmplitude = 0;
        PictureMode = 6;
        _fade = 0x180;
        for (int e = 87; e <= 89; e++) _e.Palette.Set(e, 0);
        for (int e = 95; e <= 127; e++) _e.Palette.Set(e, 0);
    }

    // $00:D5AC: true at the end
    private bool SecondFade()
    {
        PictureMode = 3;
        if (--_fade == 0)
        {
            WaveOn = false;
            for (int k = 0; k < 32; k++) _e.Palette.Set(208 + k, Colour(0xF9C7 + 2 * k));
            PictureMode = 2;
            return true;
        }
        if (_fade > 0x80)
        {
            Wave(_fade - 0x80 >> 1);
            int m = ~(_fade - 0x80) & 0xFF;
            for (int k = 0; k < 3; k++) _e.Palette.Set(87 + k, PaletteBuffer.Scale(Colour(0xFA37 + 2 * k), m));
            for (int k = 0; k < 33; k++) _e.Palette.Set(95 + k, PaletteBuffer.Scale(Colour(0xFA47 + 2 * k), m));
            return false;
        }
        if (_fade == 0x80) PictureMode = 4;
        int weight = _fade << 1 & 0xFF;
        for (int k = 0; k < 32; k++) _e.Palette.Set(208 + k, PaletteBuffer.Scale(Colour(0xF9C7 + 2 * k), weight));
        return false;
    }

    // $05:DAC6
    private void Colours()
    {
        if (_colourWeight == 0xFF) return;
        int m = _colourWeight;
        void Pair(int entry, int[] shadow, int k, int from, int to)
        {
            int c = PaletteBuffer.Mix(from, to, m);
            _e.Palette.Set(entry, c);
            shadow[k] = c;
        }
        if (_colourMode == 0)
        {
            Pair(236, _shadow236, 0, Colour(0xF9FF), 0x0180);
            Pair(237, _shadow236, 1, Colour(0xFA01), 0x0260);
            Pair(238, _shadow236, 2, Colour(0xFAC7), 0x3ACE);
        }
        else if (_colourMode == 1)
        {
            _e.Palette.Set(236, PaletteBuffer.Mix(_shadow236[0], 0x014D, m));
            _e.Palette.Set(237, PaletteBuffer.Mix(_shadow236[1], 0x0590, m));
            _e.Palette.Set(238, PaletteBuffer.Mix(_shadow236[2], 0x0ADF, m));
            Pair(44, _shadow44, 0, Colour(0xFAA3), 0x014D);
            Pair(45, _shadow44, 1, Colour(0xFAA5), 0x0599);
            Pair(46, _shadow44, 2, Colour(0xFAA7), 0x0ADF);
        }
        else
        {
            Pair(44, _shadow44, 0, _shadow44[0], 0x0012);
            Pair(45, _shadow44, 1, _shadow44[1], 0x001F);
            Pair(46, _shadow44, 2, _shadow44[2], 0x15FF);
        }
        _colourWeight++;
    }

    // $05:DBD9: a hit's colours fade back, three entries
    private void HitFade()
    {
        if (_hitFade == 0xFF) return;
        bool end = _hitFade == 0xFE;
        int m = end ? 0xFF : _hitFade;
        _e.Palette.Set(108, PaletteBuffer.Mix(Colour(0xFAC3), end ? 0 : 0x53FB, m));
        _e.Palette.Set(124, PaletteBuffer.Mix(Colour(0xFAE3), end ? 0 : 0x33D6, m));
        _e.Palette.Set(127, PaletteBuffer.Mix(Colour(0xFAE9), end ? 0 : 0x0D8F, m));
        if (!end) _hitFade++;
    }

    // $05:DC5F: the layers' colours go dark as it sinks; counts the word $0646
    private void FadeOut()
    {
        int m = _columnFlags[0];
        if (m == 0) return;
        for (int x = 0; x < 0x60; x += 2)
        {
            if (x < 0x20)
            {
                int source = x is >= 0x18 and < 0x1E ? _shadow44[(x - 0x18) / 2] : Colour(0xFA8B + x);
                _e.Palette.Set(32 + x / 2, PaletteBuffer.Scale(source, m));
            }
            _e.Palette.Set(80 + x / 2, PaletteBuffer.Scale(Colour(0xFA29 + x), m));
        }
        _columnFlags[0]--;
    }

    // $03:AAE7: the layer's position from the speeds. The subtract's high word is the original's: 0 - $0624 - borrow.
    private void Layer()
    {
        int a = (_speedY + _y061E) & 0xFFFF;
        ushort y = (ushort)(_y061E >> 8 | _b0620 << 8);
        if (Neg(y) >= 0x2780) a = (a + _extraY) & 0xFFFF;
        _y061E = (ushort)a;
        Scroll.Bg1.SetPosition((ushort)(_y061E >> 8 | _b0620 << 8));
        if ((_speedX & 0x8000) == 0)
        {
            int sum = _x0622 + _speedX;
            _x0622 = (ushort)sum;
            _x0624 = (ushort)(_x0624 + (sum >> 16));
        }
        else
        {
            int magnitude = Neg(_speedX);
            int borrow = _x0622 < magnitude ? 1 : 0;
            _x0622 = (ushort)(_x0622 - magnitude);
            _x0624 = (ushort)(0 - _x0624 - borrow);
        }
        _e.HScroll!.SetPixels((ushort)(_x0622 >> 8 | (_x0624 & 0xFF) << 8));
    }

    // $03:AB4B: what the parts follow
    private void Differences()
    {
        ushort pixels = _e.HScroll!.Pixels;
        _deltaX = (ushort)((short)(((_lastPixels - pixels) & 0xFF) << 8) >> 1);
        _originX += _deltaX;
        _lastPixels = pixels;
        ushort y = Scroll.Bg1.Position;
        _deltaY = (ushort)(((_lastY - y) & 0xFF) << 8);
        _originY += _deltaY;
        _lastY = y;
    }

    // $03:A889
    private void Move(ObjectRecord r)
    {
        switch (_move)
        {
            case 0: MoveDown(r); break;
            case 1: MoveAcross(r); break;
            case 2: MoveAtShip(r); break;
            case 3: Rest(); break;
            case 4: Centre(r); break;
            case 5: SecondDown(); break;
            default: SecondSway(); break;
        }
    }

    // $03:A8A7
    private void MoveDown(ObjectRecord r)
    {
        if (_partsLost == 8) { _move = 4; return; }
        if (_flatY >= 0x6000)
        {
            var (vx, _) = _e.Tables.VelocityBBAE(_curve & 0xFF);
            _speedY = (ushort)(vx << 1);
            if (_curve != 0x80)
            {
                _curve = (ushort)((_curve + 1) & 0xFF);
                return;
            }
        }
        _move++;
        _speedX = 0x100;
        if (!Below(r.X, 0x5B80)) _speedX = 0xFF00;
        _timer = 0x100;
        _bounced = false;
        _speedY = 0;
    }

    // $03:A8FF
    private void MoveAcross(ObjectRecord r)
    {
        if (_partsLost == 8) { _move = 4; return; }
        if (--_timer != 0)
        {
            if (!Below(r.X, 0x2280) && Below(r.X, 0x5B80))
            {
                _bounced = false;
                return;
            }
            if (_bounced) return;
            _speedX = Neg(_speedX);
            _bounced = true;
            return;
        }
        _move++;
        var (vx, vy) = _e.Tables.VelocityE129(_e.AngleToShip(r));   // $02:BADB, $02:BBC7
        _speedX = (ushort)(Neg(vx) << 1);
        ushort up = Neg(vy);
        _speedY = (up & 0x8000) != 0 ? up : (ushort)0;
        _targetX = _e.Ship.X;
        _targetY = _e.Ship.Y;
    }

    // $03:A971
    private void MoveAtShip(ObjectRecord r)
    {
        if (_partsLost == 8) { _move = 4; return; }
        bool stop = (_speedX & 0x8000) != 0 ? !Below(r.X, 0x7000) : Below(r.X, 0x1000);
        if (!stop) stop = !Below(_flatY, 0xA400);
        if (!stop)
        {
            if (Abs(r.X - _targetX) >= 0x3000) return;
            if (Abs(_flatY - _targetY) >= 0x1800) return;
        }
        _curve = 0;
        _speedX = 0;
        _speedY = 0;
        _move++;
        _timer = 0x40;
    }

    // $03:A9CF
    private void Rest()
    {
        if (_partsLost == 8) { _move = 4; return; }
        if (--_timer == 0) _move = 0;
    }

    // $03:A9E7: back to the middle
    private void Centre(ObjectRecord r)
    {
        var (vx, vy) = _e.Tables.VelocityBBAE(_e.Angle(r.X >> 8, _flatY >> 8, 0x40, 0xA8));
        _speedX = Neg(vx);
        _speedY = Neg(vy);
        if ((r.X & 0xFF00) != 0x4000) return;
        if (Abs((_flatY & 0xFF00) - 0xA800) >= 0x1000) return;
        _speedY = 0;
        _speedX = 0;
        _x0622 = 0;
        _x0624 = 0xD82C;
        _lastPixels = 0x2C00;
    }

    // $03:AA58
    private void SecondDown()
    {
        if (_flatY >= 0x6000)
        {
            var (vx, _) = _e.Tables.VelocityBBAE(_curve & 0xFF);
            _speedY = (ushort)(vx << 1);
            if (_curve != 0x80)
            {
                _curve = (ushort)((_curve + 1) & 0xFF);
                return;
            }
        }
        _move++;
        _curve = 0x40;
        _speedY = 0xFFC0;
    }

    // $03:AA91
    private void SecondSway()
    {
        var (vx, _) = _e.Tables.VelocityBBAE(_curve & 0xFF);
        _speedX = (ushort)(_e.Difficulty == 0 ? 3 * vx : 4 * vx);
        _curve = (ushort)((_curve + 1) & 0xFF);
        if (Below(_flatY, 0x9000)) return;
        if ((_curve & 0x7F) != 0x40) return;
        _curve = 0;
        _move = 5;
        _speedX = 0;
        _x0622 = 0;
        _x0624 = 0xD82C;
    }

    // $03:A82A: a blast among the six offsets round the target
    private void MakeBlast()
    {
        int s = _e.PoolB.Allocate();
        if (s < 0) return;
        var b = _e.PoolB.Slots[s];
        b.Kind = Blast;
        b.Mode = 0;
        b.Vx = 0x18;
        b.X = (ushort)(TabWord(0xEE25 + 4 * _blast) + _targetX);
        b.D = (ushort)(TabWord(0xEE27 + 4 * _blast) + _targetY);
        b.Y = Flat(b.D);
        if (++_blast == 6) _blast = 0;
    }

    // $03:A86C
    private After StepBlast(int slot, ObjectRecord r)
    {
        if (--r.Vx == 0) return After.Free;
        r.Y = Flat(r.D);
        Sprites?.DrawFlatAll(0x8C41, r.X, r.Y >> 8);
        return After.Keep;
    }

    // $03:AB86
    private void MakePart(int n)
    {
        int s = _e.PoolB.Allocate();
        if (s < 0) return;
        var p = _e.PoolB.Slots[s];
        p.Kind = Part;
        p.Mode = 0;
        p.Size = 0;
        p.Hit = 0;
        p.B = (ushort)n;
        p.Vx = (ushort)Tab(0xEE1B + n);
        p.X = (ushort)(_partOrigins[4 * n] | _partOrigins[4 * n + 1] << 8);
        p.D = (ushort)(_partOrigins[4 * n + 2] | _partOrigins[4 * n + 3] << 8);
        p.Y = Flat(p.D);
    }

    // $03:ABCB
    private After StepPart(int slot, ObjectRecord r)
    {
        if (_armed && r.Size == 0 && r.Hit == 0)
        {
            r.Size = (byte)_e.ScaleHitPoints(0x40);
            r.Hit = 0;
            r.Mode = 0x0804;
        }
        int halfX = (short)_deltaX >> 1, halfY = (short)_deltaY >> 1;
        for (int n = 0; n < 2; n++)
        {
            if (_move == 1) MakeDebris(r);
            if (r.Vx == 0x80)
            {
                r.X = (ushort)((_partOrigins[0] | _partOrigins[1] << 8) + _originX);
                r.D = (ushort)((_partOrigins[2] | _partOrigins[3] << 8) + _originY);
            }
            var (vx, vy) = VelocityE529(r.Vx);
            r.X = (ushort)((vx >> 3) + vx + r.X + halfX);
            int a = (short)(vy >> 3);
            a = (a >> 1) + a;
            r.D = (ushort)(vy - a + r.D + halfY);
            r.Y = Flat(r.D);
            r.Vx = (ushort)((r.Vx + 1) & 0xFF);
        }
        if (r.Hit != 0)
        {
            if (EnemySystem.TakeDamage(r))
            {
                _partsLost++;
                return _e.Die(slot, r);
            }
            _e.Sounds.Add(9);
        }
        Sprites?.DrawLarge(0xF3BA + (((r.Vx - 0x3E) & 0xF8) >> 1), r.X, r.Y);
        return After.Keep;
    }

    // $02:8CD1: a falling piece thrown off a part
    private void MakeDebris(ObjectRecord from)
    {
        int s = _e.PoolA.Allocate();
        if (s < 0) return;
        var d = _e.PoolA.Slots[s];
        d.Kind = Debris;
        d.Mode = 3;
        d.Size = 1;
        d.Hit = 0;
        d.X = from.X;
        d.Y = from.Y;
        var (vx, vy) = VelocityE529(from.Vx);
        d.Vx = (ushort)((_e.Rng.Next() & 0x7F) - 0x40 + vx);
        d.Vy = (ushort)((_e.Rng.Next() & 0x7F) - 0x40 + vy);
        d.A = 0;
        d.B = (ushort)((_e.Rng.Next() & 0xF) + 0x20);
    }

    // $02:8D27
    private After StepDebris(int slot, ObjectRecord r)
    {
        _e.MoveWithVelocity(r, 0);
        if (r.Y >= 0xD000 || r.X >= 0x9000) return After.Free;
        if (r.A == 0)
        {
            if (--r.B == 0)
            {
                r.A++;
                r.B = 0x10;
                _e.Sounds.Add(0x26);
            }
            Sprites?.DrawBullet(0xDFD5 + (r.B & 4), r.X, r.Y, 0);
            return After.Keep;
        }
        if (--r.B == 0) return After.Free;
        Sprites?.DrawShip(0xF39E - (r.B & 0xC), r.X, r.Y);
        return After.Keep;
    }

    // $03:ACAA
    private void MakeCore()
    {
        int s = _e.PoolB.Allocate();
        if (s < 0) return;
        var c = _e.PoolB.Slots[s];
        c.Kind = Core;
        c.Mode = 0;
        c.Size = 0;
        c.Hit = 0;
        c.Y = 0x6000;
        c.X = 0x4000;
        c.A = 0;
        c.D = 0;
        c.Vx = 0;
        c.Vy = 0;
        c.E = (ushort)ParentAddress;
        c.B = 0x40;
        c.C = 0x80;
    }

    // $03:AD45
    private After StepCore(int slot, ObjectRecord r)
    {
        if (_coreBox != 0) return CoreBarrier(r);
        if (r.A == 0)
        {
            if ((_e.Clock & 1) == 0) Sprites?.DrawLarge(0xF38A, r.X, r.Y);
            if (--r.B != 0) return After.Keep;
            r.A++;
            for (int n = 0; n < 4; n++) MakePod(slot, r, n);
            r.B = 0x10;
            return After.Keep;
        }
        if (r.D != 4)
        {
            _e.MoveWithVelocity(r, 0);
            Sprites?.DrawLarge(0xF38A, r.X, r.Y);
            if (--r.B != 0) return After.Keep;
            (r.Vx, r.Vy) = _e.Tables.VelocityBBAE(_e.AngleToShip(r));
            r.B = 0x20;
            return After.Keep;
        }
        if ((_e.Clock & 3) == 0) MakeSpark(r);
        var parent = PoolBAt(r.E);
        if (parent.A == 2)
        {
            _coreBox = 0x1A20;
            r.Y = 0x9000;
            r.B = parent.Y;
            return After.Keep;
        }
        if (Abs(r.X - 0x4000) < 0x200 && Abs(r.Y - 0xA400) < 0x200)
        {
            r.X = 0x4000;
            r.Y = 0xA400;
            int picture = 0xF382;
            if (r.C != 0)
            {
                r.C--;
                picture = 0xF38E;
            }
            Sprites?.DrawLarge(picture, r.X, r.Y);
            if (r.C == 0)
            {
                parent.C = 1;
                Colours();   // $03:AE3E
            }
            return After.Keep;
        }
        var (vx, vy) = _e.Tables.VelocityBBAE(_e.Angle(r.X >> 8, r.Y >> 8, 0x40, 0xA4));
        r.X += vx;
        r.Y += vy;
        Sprites?.DrawLarge(0xF38A, r.X, r.Y);
        return After.Keep;
    }

    // $03:ACE1: from the first form on the core is a hit box that grows with the boss
    private After CoreBarrier(ObjectRecord r)
    {
        var parent = PoolBAt(r.E);
        r.Size = 0;
        r.Hit = 0;
        r.Mode = 0;
        int change = (parent.Y - r.B) & 0xFF00;
        _coreBox = (ushort)(_coreBox - change);
        r.B = parent.Y;
        if (_armed)
        {
            r.Size = 1;
            r.Hit = 0;
            r.Mode = _coreBox;
        }
        if (parent.A == 8) return After.Free;
        if (parent.A == 7 && (_coreBox & 0xFF) == 0x20) _coreBox = 0x2430;
        r.X = parent.X;
        r.Y += _deltaY;
        return After.Keep;
    }

    // $03:AE7F
    private void MakePod(int coreSlot, ObjectRecord core, int n)
    {
        int s = _e.PoolB.Allocate();
        if (s < 0) return;
        var p = _e.PoolB.Slots[s];
        p.Kind = Pod;
        p.Mode = 0x0C06;
        p.Size = (byte)_e.ScaleHitPoints(0x10);
        p.Hit = 0;
        p.X = core.X;
        p.Y = core.Y;
        p.C = (ushort)Tab(0xEE3D + n);
        p.E = (ushort)_e.PoolB.AddressOf(coreSlot);
    }

    // $03:AEBA
    private After StepPod(int slot, ObjectRecord r)
    {
        var (vx, vy) = _e.Tables.VelocityE329(r.C);
        var core = PoolBAt(r.E);
        r.X = (ushort)(core.X + (vx << 1));
        r.Y = (ushort)(core.Y + vy);
        if (r.Hit != 0)
        {
            if (EnemySystem.TakeDamage(r))
            {
                core.D++;
                return _e.Die(slot, r);
            }
            _e.Sounds.Add(3);
        }
        Sprites?.DrawShip(0xF386, r.X, r.Y);
        r.C += 2;
        if ((_e.Clock & 0x1F) == 0 && (_e.Clock & 0x20) != 0) _e.Fire(r);
        return After.Keep;
    }

    // $05:DA95
    private void MakeSpark(ObjectRecord from)
    {
        int s = _e.PoolB.Allocate();
        if (s < 0) return;
        var p = _e.PoolB.Slots[s];
        p.Kind = Spark;
        p.Mode = 0;
        p.Size = 0;
        p.Hit = 0;
        p.X = from.X;
        p.Y = from.Y;
        p.Vx = (ushort)(_e.Rng.Next() & 0xFF);
        p.Vy = 0xFF00;
        p.A = 0x1C;
    }

    // $02:C6B7
    private After StepSpark(int slot, ObjectRecord r)
    {
        _e.MoveWithVelocity(r, 0);
        if (--r.A == 0) return After.Free;
        Sprites?.DrawFirstFlat(0x8C3D - (r.A & 0xFC), r.X, r.Y);
        return After.Keep;
    }

    // $03:AF2D: a column of light at one of four places. The flag is stored as a word: it clears the next one.
    private void MakeColumn(int place)
    {
        int s = _e.PoolA.Allocate();
        if (s < 0) return;
        var c = _e.PoolA.Slots[s];
        c.Kind = Column;
        c.Mode = 3;
        c.Size = 0;
        c.Hit = 0;
        c.E = (ushort)ParentAddress;
        c.Vx = (ushort)place;
        _columnFlags[place] = 1;
        _columnFlags[place + 1] = 0;
        c.X = (ushort)((Tab(0xEE41 + 2 * place) << 8) + _originX);
        c.D = (ushort)((Tab(0xEE42 + 2 * place) << 8) + _originY);
        c.Y = Flat(c.D);
        c.Vy = 0x0101;
        c.B = 0;
        c.C = 0x40;
    }

    // $03:AF95
    private After StepColumn(int slot, ObjectRecord r)
    {
        if (PoolBAt(r.E).A == 8) return After.Free;
        r.X += _deltaX;
        r.D += _deltaY;
        r.Y = Flat(r.D);
        if ((r.C & 0xFF) == 0)
        {
            _columnsOut = false;
            return After.Free;
        }
        if (r.B != 0x40)
        {
            Sprites?.DrawShip(0xF43A + ((r.B & 0xF0) >> 2), r.X, r.Y);
            r.B++;
            return After.Keep;
        }
        Sprites?.DrawLarge(0xF44A + ((_e.Clock & 1) << 2), r.X, r.Y);
        if ((r.C & 0x8000) != 0)
        {
            r.C = (ushort)(((r.C & 0xFF) - 1) & 0xFFFF | 0x8000);
            return After.Keep;
        }
        ushort top = r.D;
        for (int n = 0; n < 11; n++)
        {
            int s = _e.PoolA.Allocate();
            if (s < 0) break;
            var p = _e.PoolA.Slots[s];
            p.Kind = ColumnPiece;
            p.Mode = 3;
            p.Size = 0;
            p.Hit = 0;
            p.Y = r.D;
            r.D += 0x1000;
            p.X = r.X;
            p.E = (ushort)_e.PoolA.AddressOf(slot);
        }
        r.D = top;
        r.C = 0x8040;
        _e.Sounds.Add(0x34);
        return After.Keep;
    }

    // $05:DA33
    private After StepColumnPiece(int slot, ObjectRecord r)
    {
        var column = PoolAAt(r.E);
        if ((column.C & 0xFF) == 0 || column.Kind != Column) return After.Free;
        r.X += _deltaX;
        r.Y += _deltaY;
        if (r.Y >= 0xE000) return After.Keep;
        if ((r.Y & 0xFF00) < (column.D & 0xFF00)) return After.Keep;
        Sprites?.DrawFirstFlat(0xF452 + ((_e.Rng.Next() & 3) << 2), r.X, r.Y);
        return After.Keep;
    }

    // $03:B059
    private void MakeEmitter(int n)
    {
        int s = _e.PoolB.Allocate();
        if (s < 0) return;
        var p = _e.PoolB.Slots[s];
        p.Kind = Emitter;
        p.Mode = 0;
        p.Size = 0;
        p.Hit = 0;
        p.E = (ushort)ParentAddress;
        p.Vx = (ushort)n;
        p.X = (ushort)(TabWord(0xEE49 + 4 * n) + _originX);
        p.D = (ushort)(TabWord(0xEE4B + 4 * n) + _originY);
        p.Y = Flat(p.D);
        p.B = 0x100;
    }

    // $03:B098
    private After StepEmitter(int slot, ObjectRecord r)
    {
        if (PoolBAt(r.E).A == 8) return After.Free;
        r.X += _deltaX;
        r.D += _deltaY;
        r.Y = Flat(r.D);
        if (_move != 6) return After.Keep;
        if (--r.B == 0) r.B = 0x100;
        else if ((r.B & 0x1F) == 0) MakeShot(r);
        return After.Keep;
    }

    // $03:B0E6
    private void MakeShot(ObjectRecord from)
    {
        int s = _e.PoolA.Allocate();
        if (s < 0) return;
        var b = _e.PoolA.Slots[s];
        b.Kind = Shot;
        b.Mode = 3;
        b.Size = 0;
        b.Hit = 0;
        b.Y = from.D;
        b.X = from.X;
        int angle = Tab(0xEE61 + from.Vx);
        b.C = (ushort)angle;
        var (vx, vy) = _e.Tables.VelocityE129(angle);
        b.Vx = (ushort)(vx << 1);
        b.Vy = (ushort)(vy << 1);
        b.A = 0;
    }

    // $02:F956
    private After StepShot(int slot, ObjectRecord r)
    {
        _e.MoveWithVelocity(r, 0);
        if (r.Y >= 0xF000 || r.X >= 0x9000) return After.Free;
        int picture = 0xF3A2 + (r.C >= 0x40 ? 8 : 0) + (_e.Clock & 4);
        Sprites?.DrawFlatAll(picture, r.X, r.Y >> 8);
        return After.Keep;
    }

    // $03:B125: a gun at each of the four places without a column
    private void MakeGuns()
    {
        for (int place = 0; place < 4; place++)
        {
            if (_columnFlags[place] != 0) continue;
            int s = _e.PoolB.Allocate();
            if (s < 0) continue;
            var g = _e.PoolB.Slots[s];
            g.Kind = Gun;
            g.Mode = 0;
            g.Size = 0;
            g.Hit = 0;
            g.E = (ushort)ParentAddress;
            g.X = (ushort)((Tab(0xEE41 + 2 * place) << 8) + _originX);
            g.D = (ushort)((Tab(0xEE42 + 2 * place) << 8) + _originY);
            g.Y = Flat(g.D);
            g.Vy = 0x0101;
            g.B = 0x40;
        }
        Array.Clear(_columnFlags, 0, 4);
    }

    // $02:C8C6
    private After StepGun(int slot, ObjectRecord r)
    {
        if (PoolBAt(r.E).A == 8) return After.Free;
        r.X += _deltaX;
        r.D += _deltaY;
        r.Y = Flat(r.D);
        if (--r.B == 0) return After.Free;
        int mask = (_e.Difficulty & 2) != 0 ? 0xF : 0x1F;
        if ((r.B & mask) != 0) return After.Keep;
        _e.Sounds.Add(0x22);
        MakeGunShot(r);
        return After.Keep;
    }

    // $03:B196
    private void MakeGunShot(ObjectRecord from)
    {
        int s = _e.PoolB.Allocate();
        if (s < 0) return;
        var b = _e.PoolB.Slots[s];
        b.Kind = GunShot;
        b.Mode = 0x0804;
        b.Size = 2;
        b.Hit = 0;
        b.Y = from.D;
        b.X = from.X;
        b.A = 0;
        b.B = 0x20;
        b.E = from.E;
        var (vx, _) = _e.Tables.VelocityBBAE(_e.AngleToShip(b));
        b.Vx = vx;
        b.Vy = 0x200;
    }

    // $04:FC2D
    private After StepGunShot(int slot, ObjectRecord r)
    {
        if (PoolBAt(r.E).A == 8) return _e.Die(slot, r);
        if ((_e.Clock & 1) == 0) r.X += r.Vx;
        r.Y += r.Vy;
        if (r.Y >= 0xF000 || r.X >= 0x9000) return After.Free;
        if (r.Hit != 0 && EnemySystem.TakeDamage(r)) return _e.Die(slot, r);
        Sprites?.DrawFlatAll(0xF3B2 + (_e.Clock & 4), r.X, r.Y >> 8);
        return After.Keep;
    }
}
