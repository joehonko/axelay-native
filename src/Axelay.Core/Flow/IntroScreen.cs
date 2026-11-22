using Axelay.Core.Objects;
using Axelay.Core.Stage;

namespace Axelay.Core.Flow;

/// <summary>Colours a scene's palette program writes: into the shown palette ($7E:2200) or the fades' target ($7E:2000).</summary>
public sealed record IntroColours(bool Shown, int First, IReadOnlyList<ushort> Colours);

/// <summary>One intro scene's set-up: its palette loads, BG mode (1 or 7) and the PPU words it writes ($212C main, $212D sub, $2131 maths).</summary>
public sealed record IntroScene(string Name, IReadOnlyList<IntroColours> Loads, int Mode, int Main, int Sub, int Math);

/// <summary>The intro's tables (the pack's screens/intro/intro.json; RomTools IntroScreens). The sparks (places, frames, ring rows) are
/// the continue screen's (<see cref="ContinueTables"/>).</summary>
/// <param name="Frames">Sprite definitions by their bank-$04 address (the explosions $EBAF-$EBCB, the hand $EC97-$EC9F, the clouds'
/// objects, the ship and its beams $EE0B-$EE53).</param>
public sealed record IntroTables(IReadOnlyList<IntroScene> Scenes, IReadOnlyList<ushort> StartTarget, IReadOnlyList<IReadOnlyList<ushort>> CityLights,
    IReadOnlyList<ushort> PlanetBlue, IReadOnlyList<ushort> PlanetRed, IReadOnlyList<ushort> PlanetDark, IReadOnlyList<ushort> CloudFade,
    IReadOnlyList<IReadOnlyList<ushort>> CloudColours, IReadOnlyList<(int Step, int Value)> CloudScript,
    IReadOnlyDictionary<int, IReadOnlyList<SpritePiece>> Frames, ContinueTables Continue);

/// <summary>What the intro shows (the frame view; M6 step 7).</summary>
/// <param name="Scene">The scene whose set-up ran last (index into the tables' scenes; -1 before the first).</param>
/// <param name="Palette">The shown palette ($7E:2200) as the step left it.</param>
/// <param name="Bg1H">$1E20 (BG1's horizontal scroll; mode 7's too).</param>
/// <param name="Bg1V">$1E22 (BG1's vertical scroll is $1E22 - 1; mode 7's too).</param>
/// <param name="Bg2H">$1E24.</param>
/// <param name="Bg2V">$1E26 (BG2's vertical scroll as it is).</param>
/// <param name="Main">$212C: 1 BG1, 2 BG2, 16 sprites on the main screen.</param>
/// <param name="Sub">$212D: the same for the sub screen (colour maths adds or subtracts it).</param>
/// <param name="Math">$2131: bit 7 subtract, 6 halve, 5 the backdrop, 4 sprites (palettes 4-7), 0-1 BG1, BG2 take part (0: none).</param>
/// <param name="Mode7Scale">Mode 7's matrix A = D ($211B, $211E; B = C = 0), 8.8 fixed point, as the next picture shows it (the steps write it at once).</param>
public sealed record IntroView(int Scene, IReadOnlyList<ushort> Palette, int Bg1H, int Bg1V, int Bg2H, int Bg2V, int Main, int Sub, int Math,
    int Mode7Scale, IReadOnlyList<OamEntry> Sprites, int Brightness);

/// <summary>
/// The intro story (mode 2, $05:8000; docs/flow-findings.md section 9): seven scenes, each a set-up then steps that fade its palette in and out,
/// scroll its layers and draw its sprites. <see cref="GameFlow"/> calls <see cref="Step"/> once per logic step unless a button was newly pressed
/// (then <see cref="Skip"/>). Variables keep the original's names in comments: $0E00 <see cref="Timer"/>, $0E02 <see cref="Fade"/>, $0E04-$0E10.
/// </summary>
public sealed class IntroScreen(IntroTables tables)
{
    /// <summary>(M7) Where the intro's sound requests go (the flow's queue).</summary>
    public Axelay.Core.Sound.SoundQueue Sound { get; set; } = new();

    /// <summary>Sub-states that set a scene up (the screen is blanked while they load) and the scene they show.</summary>
    public static readonly IReadOnlyDictionary<int, int> SetUps = new Dictionary<int, int>
        { [0x00] = 0, [0x05] = 1, [0x09] = 2, [0x0B] = 3, [0x13] = 4, [0x17] = 5, [0x1C] = 6 };

    public const int LastSub = 0x21;

    private readonly ushort[] _target = [.. tables.StartTarget], _shown = new ushort[256];
    private readonly Slot[] _slots = [.. Enumerable.Range(0, 16).Select(_ => new Slot())];
    private readonly List<OamEntry> _sprites = [];
    private int _scene = -1, _main, _sub, _math, _bg1H, _bg1V, _bg2H, _bg2V, _mode7Scale;
    private int _e04, _e06, _e08, _e0A, _e0C, _e0E, _e10;

    private sealed class Slot { public int State, X, Y, Count, Set, Variant; }

    /// <summary>$34: the sub-state (0-$21).</summary>
    public int Sub { get; private set; }

    /// <summary>$0E00.</summary>
    public int Timer { get; private set; }

    /// <summary>$0E02: the fade ($8000 + n fading in, n fading out, 0 none).</summary>
    public int Fade { get; private set; }

    /// <summary>$0E04-$0E10 for the replays.</summary>
    public (int E04, int E06, int E08, int E0A, int E0C, int E0E, int E10) Counters => (_e04, _e06, _e08, _e0A, _e0C, _e0E, _e10);

    /// <summary>The fades' target ($7E:2000; for the replays).</summary>
    public IReadOnlyList<ushort> Target => _target;

    /// <summary>The intro has ended (sub-state $21 ran, or a press skipped it): the flow goes on to the title.</summary>
    public bool Done { get; private set; }

    /// <summary>The scene the last step set up (-1: none); the host blanks the screen while that step lasts.</summary>
    public int SetUpScene { get; private set; } = -1;

    /// <summary>The intro starts again (from the logo): sub-state 0, $0E00-$0E10 as the logo leaves them (0), the sprites cleared.</summary>
    public void Reset()
    {
        Sub = 0; Timer = 0; Fade = 0; Done = false; _scene = -1; SetUpScene = -1;
        (_e04, _e06, _e08, _e0A, _e0C, _e0E, _e10) = (0, 0, 0, 0, 0, 0, 0);
        (_bg1H, _bg1V, _bg2H, _bg2V, _main, _sub, _math, _mode7Scale) = (0, 0, 0, 0, 0, 0, 0, 0x100);
        Array.Copy(tables.StartTarget.ToArray(), _target, 256);
        foreach (var s in _slots) { s.State = s.X = s.Y = s.Count = s.Set = s.Variant = 0; }
        _sprites.Clear();
    }

    /// <summary>$05:82A1-$82C3 (a press, or sub-state $21): the main and sub screens off, brightness 0, the sprites cleared, the title next.</summary>
    public void Skip()
    {
        _main = _sub = 0;
        _sprites.Clear();
        Done = true;
    }

    /// <summary>One step ($05:800C): the fade, then the sub-state. <paramref name="clock"/> is $D6 as the step sees it.</summary>
    public void Step(int clock, Rng rng)
    {
        SetUpScene = -1;
        Clock = clock;
        StepFade(clock);
        switch (Sub)
        {
            case 0x00: SetUp(0); FadeIn(); Next(); break;
            case 0x02: Sound.LoadDeferred(0x80FC); Next(); break;          // $05:80EB -> $00:8115: the intro's sound set, by the idle loop
            case 0x03: Locket(); break;
            case 0x05: SetUp(1); FadeIn(); Sound.Push(0x6E); Sound.Push(0x63); Next(); break;   // $05:8122 (after the wait for the load, $40: it took no step)
            case 0x07: City(); break;
            case 0x09: SetUp(2); FadeIn(); Next(); break;
            case 0x0A: City2(); break;
            case 0x0B: SetUp(3); FadeIn(); Next(); break;
            case 0x0C or 0x10: if (--Timer == 0) Next(); break;            // $05:80DD
            case 0x0D: Sprites(() => PlanetToRed(rng)); break;
            case 0x0E:
                _sprites.Clear();                                          // $05:89A6
                if (Timer >= 0x40) StartExplosion(rng);
                RunSlots();
                if (--Timer == 0) Next();
                break;
            case 0x0F: Sprites(PlanetToDark); break;
            case 0x11: Sprites(() => Ring(rng), fadeOutAfter: true); break;
            case 0x12: _sprites.Clear(); RunSlots(); if (Fade == 0) Next(); break;
            case 0x13: _sprites.Clear(); SetUp(4); Draw(0xEC97, 0x4000, 0x7000 >> 1); FadeIn(); Next(); break;   // $05:8A7D: the hand drawn
            case 0x15: Sprites(Hand, fadeOutAfter: true); break;
            case 0x17: SetUp(5); Next(); break;
            case 0x18: Pilot(); break;
            case 0x19: if (--Timer == 0) Next(); break;                    // at 0 $05:904C builds the clouds' map (in the pack)
            case 0x1A: FadeOut(); Next(); break;
            case 0x1C: SetUp(6); Next(); break;
            case 0x1D: if (CloudsRise()) Next(); break;
            case 0x1E: if (CloudsHover()) Next(); break;
            case 0x1F: if (CloudsLeave()) { _e0A = 0x100; Next(); } break;
            case 0x20: if (CloudsFade()) Next(); break;
            case LastSub: Skip(); break;
            default: if (Fade == 0) Next(); break;                         // $05:80D3: 1, 4, 6, 8, $14, $16, $1B wait for the fade
        }
    }

    public IntroView View(int brightness) =>
        new(_scene, [.. _shown], _bg1H, _bg1V, _bg2H, _bg2V, _main, _sub, _math, Mode7Shown, [.. _sprites], brightness);

    // $05:8E1D and $8ECF write the matrix ($211B, $211E) at once, at the start of the step in the blank before the picture, while the scroll
    // goes through $1E22 and the NMI: the picture after a step shows its scroll and the matrix the next step writes (Verified: the dump at
    // 6,480 holds the matrix of step 6,479 and the scroll of 6,478)
    private int Mode7Shown => _mode7Scale + (Sub == 0x1F || Sub == 0x20 && _e0A >= 4 ? 2 : 0);

    private void Next() => Sub++;
    private void FadeIn() => Fade = 0x8000;      // $05:80CC
    private void FadeOut() => Fade = 0x100;      // $05:80C5

    // $02:ACFF ... $02:ADF8 around a routine that answers "done" (carry): then the next sub-state (and a fade out where named)
    private void Sprites(Func<bool> routine, bool fadeOutAfter = false)
    {
        _sprites.Clear();
        if (!routine()) return;
        if (fadeOutAfter) FadeOut();
        Next();
    }

    private void Sprites(Action routine) { _sprites.Clear(); routine(); }

    // ---- the fade ($05:8064) ----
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

    private void Scale(int first, int factor, ushort[]? from = null)
    {
        from ??= _target;
        for (int i = first; i < first + 16; i++) _shown[i] = PaletteBuffer.Scale(from[i], factor);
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
            case 0:                                                        // $05:8311: the shown palette cleared, $0E00 = $140
                Array.Clear(_shown);
                Timer = 0x140;
                break;
            case 1: (_bg2H, _bg2V) = (0xE0, 0xA0); Timer = 0x200; break;   // $05:844B
            case 2: _bg2V = 0xA0; Timer = 0x400; _e04 = 0; break;          // $05:853D
            case 3: Timer = 0xC0; break;                                   // $05:86AA
            case 4: Timer = 0; _e04 = 0; break;                            // $05:89B5
            case 5: Timer = 0; break;                                      // $05:8AEA
            case 6:                                                        // $05:8C34: mode 7, matrix A = D = $80
                _bg1H = 0x40;
                _mode7Scale = 0x80;
                (Timer, _e04, _e06, _e08, _e0C, _e0E) = (0x180, 0xC0, 0x9000, 0x8000, 0, 0);
                break;
        }
    }

    // ---- locket ($05:840D) ----
    private void Locket()
    {
        Timer--;
        if (Timer == 0x13E) _sub = 2;                                      // the shine (BG2) on the sub screen
        int a = Timer - 0x40;
        if (a >= 0) Scale(32, (a ^ 0xFF) & 0xFF);
        if (Timer != 0) return;
        FadeOut();
        Next();
    }

    // ---- the city slides in ($05:84F6) ----
    private void City()
    {
        if (Timer == 0x70) FadeOut();
        if (--Timer == 0) { Next(); return; }
        int a = Timer >> 1 & 0xFF;
        _bg2H = a * 0xE0 >> 8;
        _bg2V = a * 0xA0 >> 8;
    }

    // ---- city2: scroll and the lights ($05:85EC) ----
    private void City2()
    {
        if (Timer == 0x70) FadeOut();
        if (--Timer == 0) { Next(); return; }
        int a = Timer >> 2 & 0xFF;
        _bg2H = (0xFF - (a * 0x80 * 2 >> 8 & 0xFF)) & 0xFFFF;
        _bg2V = (0x108 - (a * 0x40 * 2 >> 8 & 0xFF)) & 0xFFFF;
        if (Timer < 0x30) return;
        _e04 = (_e04 + 1) % 0x18;
        var row = tables.CityLights[(_e04 >> 1 & 0xFE) >> 1];
        var into = Fade != 0 ? _target : _shown;
        for (int i = 0; i < 16; i++) into[16 + i] = row[i];
    }

    // ---- the planet ----
    // $05:87CB: explosions start and run; colours 0-15 from blue to red over 128 steps; then colours 48-63 black
    private bool PlanetToRed(Rng rng)
    {
        StartExplosion(rng);
        RunSlots();
        if (++Timer == 0x80)
        {
            Timer = 0xC0;
            for (int i = 48; i < 64; i++) _shown[i] = 0;
            return true;
        }
        for (int i = 0; i < 16; i++) _shown[i] = PaletteBuffer.Mix(tables.PlanetBlue[i], tables.PlanetRed[i], Timer * 2);
        return false;
    }

    // $05:8815: colours 0-15 from dark to red as the weight falls; at 128 steps the ring's set-up ($05:884E)
    private bool PlanetToDark()
    {
        RunSlots();
        if (++Timer == 0x80)
        {
            Timer = 0x40;
            (_e06, _e04) = (0, 0);
            (_main, _sub) = (0x01, 0x12);
            for (int k = 0; k < 6; k++)                                    // $05:88A6: the sparks placed (the count +0E stays)
            {
                var (x, y, set, variant) = tables.Continue.Sparks[k];
                var s = _slots[k];
                (s.State, s.X, s.Y, s.Set, s.Variant) = (0, x, y, set, variant);
            }
            return true;
        }
        for (int i = 0; i < 16; i++) _shown[i] = PaletteBuffer.Mix(tables.PlanetDark[i], tables.PlanetRed[i], 0xFE - Timer * 2);
        return false;
    }

    // $05:88E1: the ring's colours fade in and out twice (BG2 moves to its second picture between), its colour rows cycle, sparks start
    private bool Ring(Rng rng)
    {
        RunSlots();
        int n = ++_e06;
        int? factor = null;
        if (n < 0x100) factor = n & 0xFF;
        else if (n < 0x120) { }
        else if (n < 0x220) factor = ((n - 0x220) ^ 0xFF) & 0xFF;
        else if (n == 0x220) { _bg2H = 0x100; factor = 0; }
        else if (n < 0x320) factor = (n - 0x220) & 0xFF;
        else if (n < 0x340) { }
        else if (n < 0x440) factor = ((n - 0x440) ^ 0xFF) & 0xFF;
        else
        {
            (_main, _sub, _math) = (0x11, 0, 0);                         // $05:898D (the BG2 tile base back to $2000: BG2 is off)
            return true;
        }
        if (factor is { } f) Scale(48, f);
        _bg1H = 0x100;
        Timer = (Timer + 1) % 0x4D;
        var row = tables.Continue.RingRows[(Timer & 0xF8) >> 3];
        for (int i = 0; i < 16; i++) _shown[16 + i] = (ushort)row[i];
        int r = rng.Next() & 0x1F;
        if (r < 6) _slots[r].State = 2;
        return false;
    }

    // $05:8FF7: every 16 steps an explosion starts in the first free slot at a random place; its colours start bright
    private void StartExplosion(Rng rng)
    {
        if (_e0A != 0) { _e0A--; return; }
        var s = _slots.FirstOrDefault(x => x.State == 0);
        if (s == null) return;
        s.State = 1;
        s.X = (rng.Next() & 0x1FFF) + 0x3000;
        s.Y = ((rng.Next() & 0x3FFF) + 0x4000) >> 1;
        s.Count = 0x80;
        _e0A = 0x10;
        for (int i = 0; i < 16; i++) _shown[224 + i] = _target[208 + i];
    }

    // $05:8F4C: each of the 16 slots: an explosion (state 1) counts down, a spark (state 2) up
    private void RunSlots()
    {
        foreach (var s in _slots)
        {
            if (s.State == 1)
            {
                if (--s.Count == 0) { s.State = 0; continue; }
                if (s.Count >= 0x1F) { Draw(0xEBAF + ((s.Count >> 1) & 0xC), s.X, s.Y); continue; }
                Draw(0xEBBF + ((s.Count >> 1) & 0xC), s.X, s.Y);
                for (int i = 0; i < 16; i++) _shown[224 + i] = PaletteBuffer.Scale(_shown[208 + i], s.Count << 3 & 0xFF);   // from $7E:23A0
            }
            else if (s.State == 2)
            {
                if (++s.Count == 0x3C) { s.State = 0; s.Count = 0; continue; }
                var frame = tables.Continue.SparkFrames[15 * s.Set + ((s.Count & 0x3C) >> 2)];
                DefinitionSprites.Draw(_sprites, frame, s.X, s.Y, s.Variant);
            }
        }
    }

    // ---- the hand ($05:8A7F) ----
    private bool Hand()
    {
        int t = ++Timer;
        if (t < 0x20) Draw(0xEC97, 0x4000, 0x7000 >> 1);
        else if (t < 0x30) Draw(0xEC9B, 0x4000, 0x7000 >> 1);
        else if (t < 0x80) Draw(0xEC9F, 0x4000, 0x7000 >> 1);
        else if (t < 0x100)
        {
            _e04 = (_e04 + (t - 0x80) * 4) & 0xFFFF;
            Draw(0xEC9F, 0x4000, ((_e04 + 0x7000) & 0xFFFF) >> 1);
        }
        else return true;
        return false;
    }

    // ---- the pilot ($05:8BED): slides in, then the text fades in ----
    private void Pilot()
    {
        int t = ++Timer;
        if (t < 0x101) { _bg1H = t; return; }
        if (t == 0x200) { Timer = 0x100; Next(); return; }
        if (t == 0x102) _sub = 2;
        Scale(48, t & 0xFF);
    }

    // ---- the clouds ----
    private static readonly int[] CloudRows = [0, 16, 128, 144, 192];

    // $05:8D0C: colours 128-143 of the target from $04:DCFD, the fade in of five rows, the scroll, the script, the ship rising to rest
    private bool CloudsRise()
    {
        for (int i = 0; i < 16; i++) _target[128 + i] = tables.CloudFade[i];
        if (_e08 != 0)
        {
            _e08 += 2;
            if (_e08 == 0x8100) _e08 = 0;
            else foreach (int row in CloudRows) Scale(row, _e08 & 0xFF);
        }
        Scroll();
        _sprites.Clear();
        Script();
        _e04--;
        _e06 = (_e06 - _e04) & 0xFFFF;
        Draw(0xEE23 + (Clock & 4), 0x4000, _e06);
        if (_e04 != 0) return false;
        (_e08, _e10) = (0x100, 0);
        return true;
    }

    // $05:8DAE: the ship at rest; below $30 steps left its frames change (the engines light), at $30 the sound $42
    private bool CloudsHover()
    {
        Scroll();
        _sprites.Clear();
        Script();
        if (_e08 == 0x30) Sound.Push(0x42);                                // $05:8DDD
        int frame;
        if (_e08 <= 0x30)
        {
            _e10 = (_e10 + 1) % 12;
            frame = 0xEE2B + (_e10 & 0xC);
        }
        else frame = 0xEE23 + (Clock & 4);
        Draw(frame, 0x4000, _e06);
        if (--_e08 >= 0) return false;
        _e08 = 0x80;
        return true;
    }

    // $05:8E1D: the clouds recede (matrix + 2 a step), the ship flies off with two columns of beam below it
    private bool CloudsLeave()
    {
        _e08 += 2;
        _mode7Scale = _e08 & 0xFFFF;
        Scroll();
        _sprites.Clear();
        Script();
        _e04 += 4;
        _e06 = (_e06 - _e04) & 0xFFFF;
        int ship = 0xEE37 + (Clock & 4);
        Draw(ship, 0x4000, _e06);
        Beams(ship + 8, 0x4000 - 0x480, (_e06 + 0x1400) & 0xFFFF);
        return ((_e06 + 0x1000) & 0x8000) != 0;
    }

    // $05:8267 with $05:8ECF: five rows fade out, the matrix and scroll go on, only the beams are drawn
    private bool CloudsFade()
    {
        if (_e0A - 4 < 0) return true;
        _e0A -= 4;
        foreach (int row in CloudRows) Scale(row, _e0A & 0xFF);
        _e08 += 2;
        _mode7Scale = _e08 & 0xFFFF;
        Scroll();
        _sprites.Clear();
        Beams(0xEE53 - ((_e0A >> 4) & 0xC), 0x3B80, 0);
        return false;
    }

    // two columns $900 apart, a piece every $800 down from Y + $800 while Y is below $9000 ($05:8E93, $8F1C)
    private void Beams(int frame, int x, int y)
    {
        do
        {
            y = (y + 0x800) & 0xFFFF;
            Draw(frame, x, y);
            Draw(frame, x + 0x900, y);
        } while (y < 0x9000);
    }

    private void Scroll() { Timer++; _bg1V = (-Timer) & 0xFFFF; }

    // $05:9133: the script's entries due by the step count $0E0C (colours or an object), then the six objects slide down
    private void Script()
    {
        _e0C++;
        while (_e0C >= tables.CloudScript[_e0E].Step)
        {
            int value = tables.CloudScript[_e0E++].Value;
            if ((value & 0x8000) != 0)
            {
                var set = tables.CloudColours[value & 0xF];
                for (int i = 0; i < 16; i++) _shown[128 + i] = set[i];
                continue;
            }
            int o = value >> 8;
            var s = _slots[o / 0x18];
            s.X = ((((o + 0x15B8) & 8) ^ 8) << 11) + 0x2000;              // by the slot's address $15B8 + o: left or right
            s.State = 1;
            s.Y = 0xE000;
            s.Count = 0xEE0B + 4 * (value & 0xF);
        }
        for (int k = 0; k < 6; k++)
        {
            var s = _slots[k];
            if (s.State == 0) continue;
            s.Y = (s.Y + 0x400) & 0xFFFF;
            if ((s.Y & 0xF000) == 0xC000) { s.State = 0; continue; }
            Draw(s.Count, s.X, s.Y);
        }
    }

    /// <summary>$D6 as the clouds' steps read it (set by <see cref="Step"/>).</summary>
    private int Clock { get; set; }

    private void Draw(int definition, int x, int y) => DefinitionSprites.Draw(_sprites, tables.Frames[definition], x, y, 0);
}

/// <summary>
/// $05:91E7 and its mirrored variants $02:B661 (left-right), $02:B6CE (upside down), $02:B738 (both): a sprite definition's pieces at an
/// object's X and Y (1/128 pixels), all 16 x 16. Variant 0 reads Y in 1/128 pixels and skips a piece whose dy / 2 + Y's high byte + 8 is
/// $78 or more; the mirroring routines read Y's high byte in pixels (docs/flow-findings.md sections 7, 9). $05:9260 draws the same with
/// 8 x 8 pieces (<c>large: false</c>; the ending).
/// </summary>
public static class DefinitionSprites
{
    public static void Draw(List<OamEntry> sprites, IReadOnlyList<SpritePiece> definition, int x, int y, int variant, bool large = true)
    {
        foreach (var p in definition)
        {
            int sx = (variant & 1) != 0 ? (ushort)(x - (p.Dx << 7) - 16) >> 7 : (ushort)(x + (p.Dx << 7)) >> 7;
            if (variant == 0 && ((p.Dy >> 1) + (y >> 8) + 8 & 0xFF) >= 0x78) continue;
            int sy = variant == 0 ? ((y >> 7) + p.Dy) & 0xFF : ((y >> 8) + ((variant & 2) != 0 ? -p.Dy - 16 : p.Dy)) & 0xFF;
            int word = p.Word | ((variant & 1) != 0 ? 0x4000 : 0) | ((variant & 2) != 0 ? 0x8000 : 0);
            sprites.Add(new OamEntry(sx, sy, (ushort)word, large));
        }
    }
}
