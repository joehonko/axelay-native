using Axelay.Core.Objects;
using Axelay.Core.Stage;

namespace Axelay.Core.Flow;

/// <summary>The ending's tables (the pack's screens/ending/ending.json; RomTools EndingScreens; Assets PackModel EndingFile for the fields).</summary>
/// <param name="Scenes">ship, pilot, staff, earth (palette loads and PPU words as <see cref="IntroScene"/>).</param>
/// <param name="Frames">Large-piece definitions by bank-$04 address ($F207, $F20B, $F20F, $F387).</param>
/// <param name="SmallFrames">8 x 8 piece definitions ($05:9260) by bank-$04 address.</param>
public sealed record EndingTables(IReadOnlyList<IntroScene> Scenes, IReadOnlyList<ushort> ShipColours, IReadOnlyList<(int Word, int Tile)> PilotText,
    IReadOnlyList<IReadOnlyList<int>> StaffPages, IReadOnlyList<int> HardText, IReadOnlyList<int> EasyText, IReadOnlyList<ushort> StaffColours,
    IReadOnlyList<ushort> StaffColours2, IReadOnlyList<ushort> StarColours, IReadOnlyList<ushort> EarthColours, IReadOnlyList<int> MatrixAngles,
    IReadOnlyList<int> MatrixIndices, IReadOnlyList<int> MatrixTable, IReadOnlyDictionary<int, IReadOnlyList<SpritePiece>> Frames,
    IReadOnlyDictionary<int, IReadOnlyList<SpritePiece>> SmallFrames, MotionTables Motion);

/// <summary>What the ending shows (the frame view; M6 step 8).</summary>
/// <param name="Scene">The scene whose set-up ran last (index into the tables' scenes: 0 ship, 1 pilot, 2 staff, 3 earth; -1 before).</param>
/// <param name="Palette">The shown palette ($7E:2200).</param>
/// <param name="Bg1H">$1E20 (BG1's or mode 7's horizontal scroll).</param>
/// <param name="Bg1V">$1E22 (the vertical scroll is $1E22 - 1).</param>
/// <param name="Matrix">Mode 7's A, B, C, D ($0E1A-$0E20, 8.8 signed; the NMI writes them).</param>
/// <param name="CentreX">$0E10 (mode 7's centre X, $211F).</param>
/// <param name="CentreY">$0E12 (mode 7's centre Y, $2120).</param>
/// <param name="Bg1Map">The earth's BG1 map (0-4: $2107 = 8 + 4 n).</param>
/// <param name="Text">The pilot's text: BG1 map words written ([VRAM word, entry]) in order.</param>
/// <param name="ShipPatch">The ship's animated map rows: the last variant written by $04:A575 (0, 1) and by $04:A5CC (2, 3), -1 for none.</param>
public sealed record EndingView(int Scene, IReadOnlyList<ushort> Palette, int Bg1H, int Bg1V, int Bg2H, int Bg2V, int Main, int Sub, int Math,
    (int A, int B, int C, int D) Matrix, int CentreX, int CentreY, int Bg1Map, IReadOnlyList<(int Word, int Value)> Text,
    (int A575, int A5CC) ShipPatch, IReadOnlyList<OamEntry> Sprites, int Brightness);

/// <summary>
/// The ending (mode $0C, $04:9589; docs/flow-findings.md section 10): the ship flies off the exploding base in mode 7 among debris, the pilot's
/// text, the staff roll over the ship, the ship flies to the earth; then by the level ($1E3A): easy "CHALLENGE NORMAL MODE." blinks, normal
/// "CHALLENGE HARD MODE", hard a longer text over the turning earth; beyond hard (3) stays on it for good. Then <see cref="HandOver"/>: the next
/// loop one level harder. <see cref="GameFlow"/> calls <see cref="Step"/> once per logic step (no button skips it). Variables keep the
/// original's names in comments: $0E00 <see cref="Timer"/>, $0E02 <see cref="Fade"/>, $0E04-$0E0A.
/// </summary>
public sealed class EndingScreen(EndingTables tables)
{
    /// <summary>(M7) Where the ending's sound requests go (the flow's queue).</summary>
    public Axelay.Core.Sound.SoundQueue Sound { get; set; } = new();

    /// <summary>Sub-states that set a scene up (one long step in forced blank) and the scene.</summary>
    public static readonly IReadOnlyDictionary<int, int> SetUps = new Dictionary<int, int> { [0x00] = 0, [0x05] = 1, [0x08] = 2, [0x0C] = 3 };

    /// <summary>Steps of sub-state 2 before the sound driver takes the sound $65 (it is busy with the upload of sub-state 1's end;
    /// **Hypothesis**: the same every time, as in all four captures).</summary>
    public const int SoundDriverBusySteps = 55;

    private readonly ushort[] _target = new ushort[256], _shown = new ushort[256];
    private readonly Debris[] _debris = [.. Enumerable.Range(0, 28).Select(_ => new Debris())];
    private readonly List<OamEntry> _sprites = [];
    private readonly List<(int, int)> _text = [];
    private int _scene = -1, _main, _sub, _math, _bg1H, _bg1V, _bg2H, _bg2V, _bg1Map, _patch575 = -1, _patch5CC = -1, _subSteps;
    private int _e04, _e06, _e08, _e0A, _e14, _e16, _e18, _centreX, _centreY;
    private readonly int[] _matrix = new int[4];
    private int _shipX, _shipY, _shipVx, _shipVy;   // the object at $15B8 (the planet's edges in sub-state 1, the ship to the earth in $0D)
    private int _edgeX;                             // $15BE = $15D6: both edges' X

    private sealed class Debris { public bool On; public int X, Y, Vx, Vy, Count, Kind; }

    /// <summary>$34: the sub-state (0-$15).</summary>
    public int Sub { get; private set; }

    /// <summary>$0E00.</summary>
    public int Timer { get; private set; }

    /// <summary>$0E02: the fade ($8000 + n fading in, n fading out, 0 none).</summary>
    public int Fade { get; private set; }

    /// <summary>$0E04-$0E0A and $0E14-$0E18 for the replays.</summary>
    public (int E04, int E06, int E08, int E0A, int E14, int E16, int E18) Counters => (_e04, _e06, _e08, _e0A, _e14, _e16, _e18);

    /// <summary>The fades' target ($7E:2000; for the replays).</summary>
    public IReadOnlyList<ushort> Target => _target;

    /// <summary>The level the ending reads ($1E3A).</summary>
    public int Level { get; private set; }

    /// <summary>The brightness $1E00 sub-state 1 sets (2 x BRIGHTNESS + 7), or null while it has not.</summary>
    public int? Brightness { get; private set; }

    /// <summary>The ending has handed over ($04:9A4A): the flow raises the level and goes on to the weapon select of the next loop.</summary>
    public bool Done { get; private set; }

    /// <summary>The scene the last step set up (-1: none); the host blanks the screen while that step lasts.</summary>
    public int SetUpScene { get; private set; } = -1;

    /// <summary>Starts the ending at sub-state 0. <paramref name="centreX"/>, <paramref name="centreY"/>: $0E10 and $0E12 as the last stage left
    /// them (the mode 7 centre before sub-state 2 sets it; the matrix is 0 then, so the picture is one point of the map:
    /// **Hypothesis** that the values do not matter, the point is blank map). The palettes start black: the colours the ending's loads do not
    /// reach keep the last stage's in the original (target 208-255; shown 49-127 and 208-255 until a fade: what the last stage's palette
    /// programs, which run in the NMI, leave once the long set-up step ends), which no picture of the ending shows (**Hypothesis**, the picture
    /// checks); <see cref="KeepColours"/> sets them for the replays.</summary>
    public void Start(int level, int topBrightness, int centreX = 0x000E, int centreY = 0xBF20)
    {
        Array.Clear(_target);
        Array.Clear(_shown);
        Sub = 0; Timer = 0; Fade = 0; Done = false; _scene = -1; SetUpScene = -1; Brightness = null;
        Level = level; _topBrightness = topBrightness;
        (_e04, _e06, _e08, _e0A, _e14, _e16, _e18) = (0, 0, 0, 0, 0, 0, 0);
        (_centreX, _centreY) = (centreX, centreY);
        Array.Clear(_matrix);
        (_bg1H, _bg1V, _bg2H, _bg2V, _main, _sub, _math, _bg1Map) = (0, 0, 0, 0, 0, 0, 0, 0);
        (_patch575, _patch5CC) = (-1, -1);
        _text.Clear();
        _sprites.Clear();
        ClearObjects();
    }

    private int _topBrightness;

    /// <summary>The colours the last stage leaves (shown 49-127 and 208-255, target 208-255) as the original has them after the set-up step
    /// (sub-state 0; the replays).</summary>
    public void KeepColours(IReadOnlyList<ushort> shown, IReadOnlyList<ushort> target)
    {
        for (int i = 208; i < 256; i++) (_shown[i], _target[i]) = (shown[i], target[i]);
        for (int i = 49; i < 128; i++) _shown[i] = shown[i];
    }

    /// <summary>One step ($04:9589): the fade, then the sub-state. <paramref name="clock"/> is $D6 as the step sees it.</summary>
    public void Step(int clock, Rng rng)
    {
        SetUpScene = -1;
        _clock = clock;
        StepFade(clock);
        int sub = Sub;
        switch (Sub)
        {
            case 0x00:                                                     // $04:95C8
                Timer = 0; Fade = 0;
                ClearObjects();
                _sprites.Clear();
                SetUp(0);
                Sound.Load(0x8117);                                        // $04:95E4: the ending's sound set, at once
                Sound.Push(0x6E);
                Sound.Push(0x64);
                Next();
                break;
            case 0x01: _sprites.Clear(); if (PlanetBursts(rng)) Next(); break;
            case 0x02:
                Patch575();
                _sprites.Clear();
                if (ShipNears(rng)) Next();
                break;
            case 0x03:
                Patch575();
                _sprites.Clear();
                if (ShipTurns(rng)) { _e04 = 0x200; Next(); }
                break;
            case 0x04: ShipSettles(rng); break;
            case 0x05: SetUp(1); FadeIn(); Next(); break;
            case 0x06: if (PilotText()) { Timer = 0x200; Sound.Push(0x76); Next(); } break;   // $04:96E5
            case 0x07:
                if (--Timer == 0) { Sound.Load(0x818C); Next(); }          // $04:9709: the staff roll's set, at once
                else if (Timer == 0x100) FadeOut();
                break;
            case 0x08: SetUp(2); (_e04, _e06, _e08, _e0A) = (0, 0, 0, 0); Sound.Push(0x66); Next(); break;   // $04:9723
            case 0x09: StaffRoll(rng); break;
            case 0x0A: ShipLeaves(rng); break;
            case 0x0B: ShipFrame(rng, () => { if (Fade == 0) Next(); }); break;
            case 0x0C: SetUp(3); FadeIn(); Timer = 0; Next(); break;
            case 0x0D: EarthNears(); break;
            case 0x0E: EarthFadesIn(); break;
            case 0x0F: EarthTurns(); break;
            case 0x10: HardTextFadesIn(); break;
            case 0x11: if (Level == 2) HandOver(); break;                  // beyond hard (3): the ending stays
            case 0x12: EasyText(rng); break;
            case 0x13: ShipFrame(rng, () => { if (Fade == 0) HandOver(); }); break;
            case 0x14: NormalText(); break;
            case 0x15: if (Fade == 0) HandOver(); break;
        }
        _subSteps = Sub == sub ? _subSteps + 1 : 0;
    }

    public EndingView View(int brightness) =>
        new(_scene, [.. _shown], _bg1H, _bg1V, _bg2H, _bg2V, _main, _sub, _math, (_matrix[0], _matrix[1], _matrix[2], _matrix[3]), _centreX, _centreY,
            _bg1Map, [.. _text], (_patch575, _patch5CC), [.. _sprites], brightness);

    private int _clock;

    private void Next() => Sub++;
    private void FadeIn() => Fade = 0x8000;      // $05:80CC
    private void FadeOut() => Fade = 0x100;      // $05:80C5

    // $04:9A4A: the next loop (the flow does the rest: $0320-$0371 cleared, the level raised, stage 1, mode 4 from sub-state 0)
    private void HandOver() => Done = true;

    // ---- the fade ($05:8064, as the intro's) ----
    private void StepFade(int clock)
    {
        if (Fade == 0) return;
        if ((Fade & 0x8000) != 0)
        {
            Fade += 4;
            if (Fade == 0x8100) { Fade = 0; Array.Copy(_target, _shown, 256); return; }
        }
        else Fade -= 4;
        int first = (clock & 1) != 0 ? 0 : 128;
        for (int i = first; i < first + 128; i++) _shown[i] = PaletteBuffer.Scale(_target[i], Fade);
    }

    // ---- set-ups ----
    private void SetUp(int scene)
    {
        var s = tables.Scenes[scene];
        _scene = scene;
        SetUpScene = scene;
        foreach (var load in s.Loads)
            for (int i = 0; i < load.Colours.Count; i++) (load.Shown ? _shown : _target)[load.First + i] = load.Colours[i];
        (_main, _sub, _math) = (s.Main, s.Sub, s.Math);
        (_bg1H, _bg1V, _bg2H, _bg2V) = (0, 0, 0, 0);
        switch (scene)
        {
            case 0:                                                        // $04:9C6C: the ship's colours, colours 1-48 white
                for (int i = 0; i < 80; i++) _shown[128 + i] = tables.ShipColours[i];
                for (int i = 1; i < 49; i++) _shown[i] = 0xFFFF;
                ClearObjects();
                _edgeX = 0x6000;
                (_shipX, _shipY) = (0x6000, 0x2000);
                break;
            case 1: Timer = 0x80; _e04 = 0; break;                         // $04:A01B
            case 2: _bg1H = 0x20; ClearObjects(); break;                   // $04:A097 (the matrix and centre stay as sub-state 4 left them)
            case 3:                                                        // $04:A392, $04:A486
                _bg1H = 0xFFC8;
                _bg1Map = 0;
                (_shipX, _shipY, _shipVx, _shipVy) = (0x2300, 0xA000, 0xA0, 0xFFE0);
                (_e04, _e06) = (0x2C, 0);
                break;
        }
    }

    private void ClearObjects()                                            // $00:DAFA: $1000-$19FF
    {
        foreach (var d in _debris) { d.On = false; d.X = d.Y = d.Vx = d.Vy = d.Count = d.Kind = 0; }
        _shipX = _shipY = _shipVx = _shipVy = 0;
    }

    // ---- sub-state 1 ($04:9D02): the planet's two edges slide right in white, debris, colour rows 128-143 cycle ----
    private bool PlanetBursts(Rng rng)
    {
        Brightness = _topBrightness;
        Draw(0xF207, _edgeX, 0x2000);
        Draw(0xF20B, _edgeX, 0x6000);
        _edgeX = (_edgeX + 0x10) & 0xFFFF;
        if (_edgeX >= 0x8800)
        {
            Timer = 0;
            (_main, _sub) = (0, 0x11);                                     // the main screen off, BG1 and sprites on the sub screen
            _e0A = 0;
            Sound.LoadDeferred(0x8183);                                    // $04:960E -> $00:8115: the next set, by the idle loop
            return true;
        }
        _shown[0] = 0xFFFF;
        RunDebris(0x0105, rng);
        Timer = Timer + 1 >= 0x18 ? 0 : Timer + 1;
        int from = 96 + (Timer & 0x18) * 2;
        for (int i = 0; i < 16; i++) _shown[128 + i] = _target[from + i];
        return false;
    }

    // ---- sub-state 2 ($04:9D89): the ship comes near, turning, as the white fades ----
    private bool ShipNears(Rng rng)
    {
        if (_e0A == 0 && _subSteps >= SoundDriverBusySteps) { _e0A = 1; Sound.Push(0x65); }   // $04:962B: once the driver is free ($40)
        RunDebris(0x0104, rng);
        (_centreX, _centreY) = (0x70, 0x80);
        Timer++;
        _e14 = (Timer & 0xFF) * 2;
        _e16 = _e18 = (0x180 - (Timer >> 2)) & 0xFFFF;
        _bg1H = (0x40 - (Timer >> 3)) & 0xFFFF;
        _bg1V = ((Timer >> 4) - 0x20) & 0xFFFF;
        Matrix();
        if (Timer == 0x200) { Timer = 0; return true; }
        int w = Timer >> 1 & 0xFF;
        for (int i = 1; i < 48; i++) _shown[i] = PaletteBuffer.Whiten(_target[i], w);
        return false;
    }

    // ---- sub-state 3 ($04:9E0C): it turns on as its colours come out of the white ----
    private bool ShipTurns(Rng rng)
    {
        RunDebris(0x0004, rng);
        if ((_clock & 1) != 0) Draw(0xF20F, 0x0C00, 0x5000);
        Timer++;
        _e16 = _e18 = (0x100 - (Timer >> 2)) & 0xFFFF;
        _e14 = Timer & 0x1FF;
        Matrix();
        if (Timer == 0x100) { Timer = 0; return true; }
        int w = Timer & 0xFF;
        for (int i = 0; i < 80; i++) _shown[128 + i] = PaletteBuffer.Whiten(_target[128 + i], w);
        _shown[0] = PaletteBuffer.Whiten(0, w);
        return false;
    }

    // ---- sub-state 4 ($04:9668): the turn eases to rest; fade out at $80 left ----
    private void ShipSettles(Rng rng)
    {
        _e16 = _e18 = (_e04 >> 3) + 0x80;
        _e14 = (0x200 - (_e04 >> 1)) & 0x1FF;
        Matrix();
        if (_e04 == 0) { Next(); return; }
        if (--_e04 == 0x80) FadeOut();
        _sprites.Clear();
        if ((_clock & 1) != 0) Draw(0xF20F, 0x0C00, 0x5000);
        RunDebris(0x0004, rng);
        Patch575();
    }

    // ---- sub-state 6 ($04:A025): a character every 8 steps ($13:8C00: map word, tile) ----
    private bool PilotText()
    {
        if (--Timer != 0) return false;
        Timer = 8;
        if (_e04 >= tables.PilotText.Count) return true;
        var (word, tile) = tables.PilotText[_e04++];
        // $04:A740: a 16 x 16 character as two map words over two (tile bit 15: one word, the next row's tile + $10)
        if ((tile & 0x8000) == 0)
        {
            _text.Add((word, tile)); _text.Add((word + 1, tile + 1));
            _text.Add((word + 0x20, tile + 0x10)); _text.Add((word + 0x21, tile + 0x11));
        }
        else
        {
            _text.Add((word, tile & 0x7FFF));
            _text.Add((word + 0x20, (tile + 0x10) & 0x7FFF));
        }
        return false;
    }

    // ---- sub-state 9 ($04:972E): the staff roll ($04:A0AF) over the ship; the picture shakes ----
    private void StaffRoll(Rng rng)
    {
        _sprites.Clear();
        Staff();
        Patch575();
        RunDebris(0x0202, rng);
        Draw(0xF387, 0x4000, 0x4000);
        int v = tables.Motion.SineE129[_clock & 0xFF] & 0xFFFF;
        if (v != 0) v--;
        _bg1V = ((short)v >> 6) & 0xFFFF;
    }

    // ---- sub-state $0A ($04:9780): the ship shrinks and moves off; easy goes to its text ----
    private void ShipLeaves(Rng rng)
    {
        ShipFrame(rng, null, patch: true);
        Timer++;
        if (Timer == 0x40 && Level == 0) Sound.Push(0x76);                 // $04:97B1: on easy
        if (Timer == 0x100)
        {
            if (Level != 0)
            {
                FadeOut();
                _main = 0x10;
                Next();
                return;
            }
            for (int i = 0; i < 32; i++) _shown[128 + i] = tables.StaffColours[i];
            Timer = 0;
            Sub = 0x12;
            return;
        }
        int t = Timer;
        _e16 = _e18 = (0x80 - ((t >> 2) + (t >> 3))) & 0xFFFF;
        Matrix();
        _bg1H = (0x20 - 2 * t) & 0xFFFF;
    }

    // $04:981E and the like: the sprites cleared, debris, the ship's flame ($F387) at the centre
    private void ShipFrame(Rng rng, Action? then, bool patch = false)
    {
        _sprites.Clear();
        if (patch) Patch5CC();
        RunDebris(0x0202, rng);
        Draw(0xF387, 0x4000, 0x4000);
        then?.Invoke();
    }

    // ---- sub-state $0D ($04:9858): the earth's colours black (the fade's own), it rises; the stars twinkle; the ship flies to it ----
    private void EarthNears()
    {
        EarthColours(0);
        Timer++;
        if (Timer < 0x1C0)
        {
            _bg2H = Timer >> 3;
            _bg1H = (_bg2H - 0x38) & 0xFFFF;
        }
        bool odd = (_clock & 1) != 0;
        for (int i = 0; i < 16; i++)
        {
            _shown[128 + i] = tables.StarColours[(odd ? 0 : 16) + i];
            _shown[144 + i] = tables.StarColours[(odd ? 16 : 0) + i];
        }
        _sprites.Clear();
        if (!ShipToEarth()) return;
        if (Level - 1 != 0)
        {
            EarthColours(0);
            Timer = 0;
            Next();
            return;
        }
        for (int i = 0; i < 16; i++) _shown[128 + i] = tables.StarColours[1 + i];
        Timer = 0;
        Sub = 0x14;
    }

    private void EarthColours(int factor)                                 // $04:9B8C: colours 0-31 = $04:C9D5 x factor / 256
    {
        for (int i = 0; i < 32; i++) _shown[i] = PaletteBuffer.Scale(tables.EarthColours[i], factor);
    }

    // $04:A4A7: the object at $15B8 moves (vx slows by one a step), every $2C steps (8 from the tenth) the next of 16 frames; drawn at half Y
    private bool ShipToEarth()
    {
        if (_shipVx != 0) _shipVx--;
        _shipX = (_shipX + _shipVx) & 0xFFFF;
        _shipY = (_shipY + _shipVy) & 0xFFFF;
        if (--_e04 == 0)
        {
            if (_e06 < 0x0A) _e04 = 0x2C;
            else { _shipVy = 0; _e04 = 8; }
            if (++_e06 == 0x10) return true;
        }
        DrawSmall(0xF49B + 4 * _e06, _shipX, _shipY >> 1);
        return false;
    }

    // ---- hard: sub-state $0E ($04:98EA): the earth's colours come up over 256 steps ----
    private void EarthFadesIn()
    {
        if (++Timer != 0x100) { EarthColours(Timer); return; }
        (_main, _sub) = (0x10, 0x03);
        Timer = 0;
        for (int i = 0; i < 16; i++) _target[128 + i] = _shown[128 + i] = 0;
        Next();
    }

    // ---- hard: sub-state $0F ($04:9921): the locket closes over the earth (BG1's map every 16 steps); at $50 the text ----
    private void EarthTurns()
    {
        if (++Timer != 0x50)
        {
            if ((Timer & 0xF) == 0) _bg1Map = (Timer >> 2) / 4;           // $2107 = $0E00 / 4 + 8
            return;
        }
        _sprites.Clear();
        Letters(tables.HardText, 0, 13, 0x2800, 0xC400);
        Letters(tables.HardText, 13, 20, 0x1C00, 0xD000);
        if (Level == 3)
        {
            Letters(tables.HardText, 33, 13, 0x4A00, 0x1000);
            Letters(tables.HardText, 46, 13, 0x4A00, 0x1C00);
        }
        Timer = 0;
        Next();
    }

    // ---- hard: sub-state $10 ($04:9A0B): the text's colours come up, then $300 steps in all ----
    private void HardTextFadesIn()
    {
        Timer++;
        if (Timer < 0x100)
            for (int i = 0; i < 16; i++) _shown[128 + i] = PaletteBuffer.Scale(tables.StarColours[1 + i], Timer);
        if (Timer == 0x300) Next();
    }

    // ---- easy: sub-state $12 ($04:9A7C): "CHALLENGE NORMAL MODE." blinks every 16 steps over the ship; at $200 fade out ----
    private void EasyText(Rng rng)
    {
        _sprites.Clear();
        if ((_clock & 0x10) != 0)
        {
            int x = 0x1400;
            foreach (int c in tables.EasyText)
            {
                if (c != ' ') Letter(Character(c) | 0x3200, x, 0xD000);
                x += 0x400;
            }
        }
        RunDebris(0x0202, rng);
        Draw(0xF387, 0x4000, 0x4000);
        if (++Timer != 0x200) return;
        FadeOut();
        Next();
    }

    // ---- normal: sub-state $14 ($04:9B1F): "CHALLENGE HARD MODE" blinks; at $200 colours 0-31 of the target black, fade out ----
    private void NormalText()
    {
        _sprites.Clear();
        if ((_clock & 0x10) != 0) Letters(tables.HardText, 0xF354 - 0xF319, 0xF367 - 0xF354, 0x2800, 0xC800);
        if (++Timer != 0x200) return;
        for (int i = 0; i < 32; i++) _target[i] = 0;
        FadeOut();
        Next();
    }

    // a row of tile codes (0: a gap) as 8 x 8 letters, $400 apart
    private void Letters(IReadOnlyList<int> codes, int first, int count, int x, int y)
    {
        for (int i = 0; i < count; i++, x += 0x400)
            if (codes[first + i] != 0) Letter(codes[first + i] | 0x3000, x, y);
    }

    // $04:A0E2: one 8 x 8 sprite at an object's X (1/128 pixel, from $200) and Y (its high byte - 4)
    private void Letter(int word, int x, int y) =>
        _sprites.Add(new OamEntry(((x - 0x200) & 0xFFFF) >> 7, ((y >> 8) - 4) & 0xFF, (ushort)word, false));

    /// <summary>$04:A2C7: a character's sprite tile in the font (staff roll, the easy text).</summary>
    public static int Character(int c) => c switch
    {
        '.' => 0xCB, 'o' => 0xCC, 'a' => 0xCD, ')' => 0xCE, '(' => 0xCF, '1' => 0xD0, '2' => 0xD1, '+' => 0xD2, '-' => 0xD3, '&' => 0xD4,
        '@' => 0xD5, 'r' => 0xD6, 'b' => 0xD7, 'c' => 0xD8, 'd' => 0xD9, 'e' => 0xDA, 'f' => 0xDB,
        < 0x41 => 0xCC,
        < 0x46 => c + 0x6A,
        < 0x50 => c + 0x70,
        < 0x5B => c + 0x70,
        _ => 0xCC,
    };

    // ---- the staff roll's script ($04:A0AF, step $0E04): 16 letter objects from $12B8 drawn, then by step ----
    private readonly int[] _letters = new int[32];   // the 32 letter objects' tile words ($12B8 + $18 k, +$0E; 0: none)

    private void Staff()
    {
        for (int k = 0; k < 32; k++)
            if (_letters[k] != 0) Letter(_letters[k], 0x3C00 + 0x400 * (k & 15), k < 16 ? 0x4000 : 0x5000);
        switch (_e04)
        {
            case 0:                                                        // $04:A117: the places (set once; only the words change)
                _e0A = 0x40; _e04++;
                break;
            case 1: StaffLine(0x3200, 0x10); break;                        // $04:A15A: the first line, a letter every 4 steps
            case 2: StaffLine(0x3000, 0x20); break;                       // $04:A1B0: the second line
            case 3:                                                        // $04:A1FC: the page's colours come up
                _e0A += 4;
                if (_e0A >= 0xFC) { LineDone(); break; }
                for (int i = 0; i < 16; i++)
                {
                    _shown[128 + i] = PaletteBuffer.Whiten(tables.StaffColours[i], _e0A);
                    _shown[144 + i] = PaletteBuffer.Whiten(tables.StaffColours2[i], _e0A);
                }
                break;
            case 4: if (++_e0A == 0x91) LineDone(); break;                 // $04:A23C: held
            case 5:                                                        // $04:A24D: the page fades to black
                _e0A += 4;
                if (_e0A >= 0xFC)
                {
                    Array.Clear(_letters);
                    LineDone();
                    break;
                }
                for (int i = 0; i < 32; i++) _shown[128 + i] = PaletteBuffer.Scale(tables.StaffColours[i], (0xFF - _e0A) & 0xFF);
                break;
            case 6:                                                        // $04:A296: the colours back, the next page
                for (int i = 0; i < 32; i++) _shown[128 + i] = tables.StaffColours[i];
                if (++_e06 == 0x10) { Timer = 0; Sub++; break; }
                (_e08, _e0A, _e04) = (0, 1, 1);
                break;
        }
    }

    // $04:A15A / $A1B0: every 4 steps the next character of the page's line (a space leaves its object as it is)
    private void StaffLine(int attributes, int end)
    {
        if (--_e0A != 0) return;
        int c = tables.StaffPages[_e06][_e08];
        if (c != ' ') _letters[_e08] = Character(c) | attributes;
        if (++_e08 == end) { _e0A = 1; _e04++; return; }
        _e0A = 4;
    }

    private void LineDone() { _e0A = 1; _e04++; }   // $04:A1A6

    // ---- the debris ($04:9E93): 28 objects at $1018; a free one starts with chance 1/8 ----
    private void RunDebris(int kindAndSpeed, Rng rng)
    {
        foreach (var d in _debris)
        {
            if (!d.On)
            {
                if ((rng.Next() & 7) != 0) continue;
                d.On = true;
                int a = rng.Next();
                var m = tables.Motion;
                int angle = (a + 0x80) & 0xFF;                             // $02:BBEF: the $01:E529 table
                int vx = m.SineE529[angle] & 0xFFFF, vy = m.SineE529[((angle ^ 0x80) + 0x40) & 0xFF] << 1 & 0xFFFF;
                int n = kindAndSpeed & 0xF;
                d.Vx = vx * n & 0xFFFF;
                d.Vy = ((short)(vy * n & 0xFFFF) >> 1) & 0xFFFF;
                var (px, py) = m.VelocityE129(a & 0xFF);                   // $02:BBC7: the start on a ring
                d.X = (px << 7) + 0x0C00 & 0xFFFF;
                d.Y = (py << 6) + 0x5000 & 0xFFFF;
                d.Count = 0;
                d.Kind = kindAndSpeed >> 8 & 3;
                continue;
            }
            d.X = (d.X + d.Vx) & 0xFFFF;
            d.Y = (d.Y + d.Vy) & 0xFFFF;
            d.Count++;
            switch (d.Kind)
            {
                case 0:
                    if (d.Count == 0x28) { d.On = false; continue; }
                    DrawSmall(0xF34F + ((d.Count >> 1) & 0x1C), d.X, d.Y);
                    break;
                case 2:
                    if (d.Count == 0x50) { d.On = false; continue; }
                    DrawSmall(0xF473 + ((d.Count >> 2) & 0x1C), d.X, d.Y);
                    break;
                default:
                    if (d.Count == 0x20) { d.On = false; continue; }
                    DrawSmall(0xF33F + ((d.Count >> 1) & 0xC), d.X, d.Y);
                    break;
            }
        }
    }

    // ---- the ship's animated map rows: the variant by the clock ($D6 odd: the first) ----
    private void Patch575() => _patch575 = (_clock & 1) != 0 ? 0 : 1;
    private void Patch5CC() => _patch5CC = (_clock & 1) != 0 ? 2 : 3;

    // ---- the mode 7 matrix ($04:A79D) from the angle $0E14 and the scales $0E16 (A, B) and $0E18 (C, D) ----
    private void Matrix()
    {
        for (int y = 3; y >= 0; y--)
        {
            int scale = y >= 2 ? _e18 : _e16;
            int sign = (_e14 + tables.MatrixAngles[y]) & 0x1FF;
            int index = ((_e14 & 0xFF) * 2 + tables.MatrixIndices[y]) & 0x1FF;
            int r = Divide(tables.MatrixTable[index >> 1], scale);
            if (sign >= 0x100) r = -r & 0xFFFF;
            _matrix[y] = r;
        }
    }

    /// <summary>$04:A7EF: <paramref name="value"/> x <paramref name="scale"/> / $8000 as the original reckons it with two 16 / 8-bit hardware
    /// divisions: $8000 / scale, then value / 2 by that (each divisor brought under 256 by shifting both numbers right; a zero divisor gives
    /// $FFFF), doubled.</summary>
    public static int Divide(int value, int scale)
    {
        static (int, int) Under256(int n, int d)
        {
            for (int bit = 15; bit >= 8; bit--)
                if ((d >> bit & 1) != 0) return (n >> (bit - 7), d >> (bit - 7));
            return (n, d);
        }
        static int Div(int n, int d) => d == 0 ? 0xFFFF : n / d;
        var (n1, d1) = Under256(0x8000, scale & 0xFFFF);
        int reciprocal = Div(n1, d1 & 0xFF);
        int half = (value & 0xFFFF) == 0xFFFF ? 0x8000 : (value & 0xFFFF) >> 1;
        var (n2, d2) = Under256(half, reciprocal);
        return Div(n2, d2 & 0xFF) << 1 & 0xFFFF;
    }

    private void Draw(int definition, int x, int y) => DefinitionSprites.Draw(_sprites, tables.Frames[definition], x, y, 0);

    // $05:9260: as $05:91E7 with 8 x 8 pieces
    private void DrawSmall(int definition, int x, int y) => DefinitionSprites.Draw(_sprites, tables.SmallFrames[definition], x, y, 0, large: false);
}
