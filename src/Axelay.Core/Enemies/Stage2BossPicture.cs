using Axelay.Core.Objects;

namespace Axelay.Core.Enemies;

/// <summary>
/// What stage 2's boss (<see cref="Stage2Boss"/>) asks of the picture each step (docs/stage2-findings.md section 14): BG1 in
/// mode 7 below the HUD, its tilemap pieces (bank $1B, rows of $80 entries), the rotation from the tilt, BG1's scroll from the
/// core's position, the windows, the hit flash and the destruction's effects. Video memory and registers only: nothing the
/// game logic reads.
/// </summary>
public sealed class Stage2BossPicture
{
    /// <summary>The first mode-7 line of the split tables ($0700/$0710, docs/stage2-findings.md section 19): 48 from $01:F11C/$F129
    /// while it lowers ($03:ECDE), 24 in the arena ($03:ED40).</summary>
    public const int OpeningSplit = 48, ArenaSplit = 24;

    /// <summary>The hit flash: the palette list $01:F1A0 (odd flash values) or the colours $01:F1A9 (even).</summary>
    public const int FlashA = 1, FlashB = 2;

    /// <summary>BG1 is the boss's mode-7 picture (from its state 6, $03:F905: centre (327, 41), large map).</summary>
    public bool Mode7 { get; set; }

    /// <summary>$0602/$0604: BG1's scroll in the arena ($03:F7D4: from the core's position).</summary>
    public int ScrollX { get; set; }
    public int ScrollY { get; set; }

    /// <summary>$0700/$0710: two HDMA tables (BG1's scroll $210D/$210E from $06F8, the stage's, or $06FC, the playfield's; the BG mode
    /// $2105 from $1E04, mode 1, or $0606, mode 7) whose first count is the line where mode 7 starts (one of the constants); lines
    /// 200 on are mode 1 again. Null: both tables empty (cleared by $03:F116 when it has sunk, or not set yet): no HDMA writes, so
    /// the whole picture stays in mode 1 (the last values written, the stage's).</summary>
    public int? Split { get; set; }

    /// <summary>Tilemap pieces ($03:EB46: source in bank $1B, destination word) asked for this step.</summary>
    public List<(int Source, int Destination)> Pieces { get; } = [];

    /// <summary>Video memory cleared up to (bytes, state 1) and the tiles uploaded up to ($03:F92E).</summary>
    public int Cleared { get; set; }
    public int Uploaded { get; set; }

    /// <summary>The hit flash asked for this step (0 = none).</summary>
    public int Flash { get; set; }

    /// <summary>The destruction: the sinking's random colours (0 or 4: $01:F1B9 + that), the dissolve and where it is, the
    /// $04:B962 value ($80 - timer), the white flash's fixed colour (0-31), the cannon's colour $7E:22CC set from $04:CD29.</summary>
    public int Sparkle { get; set; }
    public bool Dissolving { get; set; }
    public int DissolveAt { get; set; }
    public int Zoom { get; set; }
    public int White { get; set; }

    /// <summary>The colour window ($0920-$0C9F): the cannon's charge draws its wedge here.</summary>
    public ColourWindow Window { get; } = new();

    // the table as last shown (copied again after a change)
    private byte[]? _windowShown;
    private int _windowVersion;

    private byte[] WindowTable()
    {
        if (_windowShown == null || Window.Version != _windowVersion) (_windowShown, _windowVersion) = (Window.Table(), Window.Version);
        return _windowShown;
    }

    /// <summary>The fixed colour ($2132, BGR555) added inside the colour window.</summary>
    public int FixedColour { get; private set; } = ArenaFixedColour;

    /// <summary>The fixed colour in the arena before any write of the boss's: (15, 15, 15), as Mesen's state shows it from 29,736
    /// on (the arena set-up's frame; who writes it is not read).</summary>
    public const int ArenaFixedColour = 0x3DEF;

    /// <summary>A write to $2132: bits 5-7 pick red, green, blue, which take the intensity in bits 0-4; the others stay.</summary>
    public void WriteFixedColour(int value)
    {
        int i = value & 0x1F, c = FixedColour;
        if ((value & 0x20) != 0) c = c & ~0x1F | i;
        if ((value & 0x40) != 0) c = c & ~(0x1F << 5) | i << 5;
        if ((value & 0x80) != 0) c = c & ~(0x1F << 10) | i << 10;
        FixedColour = c;
    }
    public bool Colour22CC { get; set; }

    /// <summary>The tilt and scale the matrix comes from ($03:F923 -> $04:B9D7).</summary>
    public int Tilt { get; private set; }
    public int Scale { get; private set; }

    /// <summary>The mode-7 matrix ($06F0-$06F6, 8.8 fixed point) the last <see cref="SetMatrix"/> made.</summary>
    public Mode7Matrix Matrix { get; private set; } = new(0x100, 0, 0, 0x100);

    /// <summary>$04:B9D7 with A = scale &lt;&lt; 8 | tilt: m(v) = sign(v) x (((|v| &gt;&gt; 1) &amp; $FF) x scale) &gt;&gt; 1 (the 8 x 8
    /// multiplier $4202/$4203; the halving rotates the sign back in, so a negative sine at scale 0 gives $8000) on the sine table $01:E129; A = D = m(sin[tilt + $40]),
    /// B = m(sin[tilt]), C = -B.</summary>
    public void SetMatrix(int tilt, int scale, IReadOnlyList<int> sine)
    {
        (Tilt, Scale) = (tilt, scale);
        int M(int v)
        {
            int s = (short)(v & 0xFFFF), p = ((Math.Abs(s) >> 1) & 0xFF) * (scale & 0xFF);
            return s < 0 ? (short)(0x8000 | (-p & 0xFFFF) >> 1) : p >> 1;   // ROR with the sign in the carry: -0 gives $8000
        }
        int b = M(sine[tilt & 0xFF]), a = M(sine[tilt + 0x40 & 0xFF]);
        Matrix = new Mode7Matrix(a, b, (short)-b, a);   // EOR #$FFFF, INC: $8000 stays
    }

    /// <summary>The mode-7 map (the low bytes of VRAM words 0-$3FFF, 128 x 128 tile numbers) as the pieces left it; replaced, not
    /// changed, by each piece, so a view keeps the map it was made with.</summary>
    public byte[] Map { get; private set; } = new byte[0x4000];

    /// <summary>Tile bytes ($7F:C000) whose odd pixels the dissolve ($03:F155) has cleared: [0, <see cref="Dissolved"/>).</summary>
    public int Dissolved { get; private set; }

    /// <summary>A piece ($03:EB46) asked for and drawn into a new <see cref="Map"/>.</summary>
    public void Draw(EnemySystem enemies, int source, int destination)
    {
        Pieces.Add((source, destination));
        var map = (byte[])Map.Clone();
        enemies.DrawMode7Piece(map, source, destination);
        Map = map;
    }

    /// <summary>Boss state 1: video memory cleared up to <paramref name="bytes"/> (the map's words below half of it).</summary>
    public void Clear(int bytes)
    {
        Cleared = bytes;
        var map = (byte[])Map.Clone();
        Array.Clear(map, 0, Math.Min(bytes / 2, map.Length));
        Map = map;
    }

    /// <summary>The dissolve's pass over [<paramref name="from"/>, + <paramref name="size"/>).</summary>
    public void DissolveStep(int from, int size)
    {
        DissolveAt = from;
        Dissolved = Math.Max(Dissolved, from + size);
    }

    /// <summary>What the renderer needs (null while BG1 is not the boss's mode-7 picture).</summary>
    public Mode7View? View() => Mode7
        ? new Mode7View(Matrix, CentreX, CentreY, (short)(_shownScroll.X << 3) >> 3, (short)(_shownScroll.Y << 3) >> 3, Map, Dissolved, Split)
        {
            White = White,
            Glow = FixedColour,
            Window = WindowTable(),
        }
        : null;

    /// <summary>$03:F905: the matrix centre.</summary>
    public const int CentreX = 327, CentreY = 41;

    /// <summary>$03:F7D4: BG1's scroll from the core: X = $147 - the core's X in pixels (from $C000 on to the left of the
    /// screen), Y = the rows from $2900 to the core's Y (signed).</summary>
    public void ScrollTo(ObjectRecord core)
    {
        int high = core.X >= 0xC000 ? 0xFF : 0;
        int pixels = (high << 1 | core.X >> 15) << 8 | (core.X << 1 & 0xFFFF) >> 8;
        ScrollX = -pixels + 0x147 & 0xFFFF;
        int d = 0x2900 - core.Y;
        ScrollY = (d < 0 ? 0xFF00 : 0) | (d & 0xFFFF) >> 8;
    }

    public void Reset()
    {
        Mode7 = Dissolving = Colour22CC = false;
        Window.Reset();
        _windowShown = null;
        FixedColour = ArenaFixedColour;
        Split = null;
        ScrollX = ScrollY = Cleared = Uploaded = Flash = Sparkle = DissolveAt = Zoom = White = 0;
        _shownScroll = (0, 0);
        Pieces.Clear();
        Map = new byte[0x4000];
        Dissolved = 0;
        Matrix = new(0x100, 0, 0, 0x100);
    }

    /// <summary>The scroll the picture shows: the one before this step ($0602/$0604 reach the registers through $06FC and HDMA
    /// channel 6 a frame after the matrix, docs/stage2-findings.md section 15).</summary>
    private (int X, int Y) _shownScroll = (0, 0);

    /// <summary>The per-step requests start empty.</summary>
    public void BeginStep()
    {
        _shownScroll = (ScrollX, ScrollY);
        Pieces.Clear();
        Flash = 0;
    }
}

/// <summary>A mode-7 matrix in 8.8 fixed point (registers $211B-$211E).</summary>
public readonly record struct Mode7Matrix(int A, int B, int C, int D);

/// <summary>
/// Stage 2's boss picture for the renderer (docs/stage2-findings.md sections 15 and 19): BG1 in mode 7 on the lines from the split
/// (<see cref="Split"/>, <see cref="OnLine"/>) to <see cref="EndLine"/>, drawn from the pack's sheet `boss-mode7` (8 bits per pixel, palette
/// index) through <see cref="Map"/> (128 x 128 tile numbers; outside it, transparent). A screen pixel (x, line) shows map pixel
/// (u, v) = M (x + ScrollX - CentreX, line + ScrollY - CentreY) / 256 + (CentreX, CentreY) (scrolls 13-bit signed);
/// <see cref="Dissolved"/>: tile bytes [0, n) whose odd pixel values show as transparent; <see cref="Split"/> as
/// <see cref="Stage2BossPicture.Split"/>.
/// </summary>
public sealed record Mode7View(Mode7Matrix Matrix, int CentreX, int CentreY, int ScrollX, int ScrollY, byte[] Map, int Dissolved,
    int? Split)
{
    public const int EndLine = 200;

    /// <summary>Screen line <paramref name="line"/> shows BG1 in mode 7 (from the split to line 199).</summary>
    public bool OnLine(int line) => Split is { } first && line >= first && line < EndLine;

    /// <summary>The white flash's fixed colour (0-31, <see cref="Stage2BossPicture.White"/>), added by colour maths.</summary>
    public int White { get; init; }

    /// <summary>The colour window's edges, 4 bytes per screen line (<see cref="ColourWindow"/>): inside window 1 or 2 the fixed
    /// colour <see cref="Glow"/> is added (BG layers, the backdrop, sprites with palettes 4-7).</summary>
    public byte[] Window { get; init; } = [];

    /// <summary>The fixed colour (BGR555) inside the window.</summary>
    public int Glow { get; init; }
}
