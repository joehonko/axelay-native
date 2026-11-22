namespace Axelay.Core.Stage;

/// <summary>
/// Stage 2's picture state beside the scroll (docs/stage2-findings.md section 9): the BG3 starfield, BG2's vertical drift and
/// the picture sections the script switches (stars, the fixed-colour gradient, the mode-2 band). The values the original keeps
/// in work RAM are kept here as it keeps them; what the renderer makes of them is <see cref="SideViewFrame"/>.
/// </summary>
public sealed class SideViewPicture
{
    /// <summary>Star lines: 19 per-line horizontal scrolls ($7E:F702-$F726), repeated down the screen below the HUD lines.</summary>
    public const int StarLines = 19;

    /// <summary>Screen lines 0-23 read $7E:F700 (the HUD, 0); the star blocks start at line 24 (the HDMA table $7E:F600).</summary>
    public const int StarsFirstLine = 24;

    /// <summary>The mode-2 band starts at line 24 (the IRQ line of request $12, byte $00:9396).</summary>
    public const int BandFirstLine = 24;

    /// <summary>Request $0B's band: BG1 at ($0602, $0604) from line 32 to line 183 (IRQ lines $00:9388 and $B8, $00:90A4).</summary>
    public const int PlanetBandFirstLine = 32, PlanetBandEndLine = 184;

    /// <summary>Palette requests ($D2) with a band of their own: $12 (sub-command $11: the mode-2 band), $0B (set by enemy code).</summary>
    public const int Mode2Request = 0x12, PlanetRequest = 0x0B;

    private readonly ushort[] _starX = new ushort[StarLines];
    private readonly ushort[] _starFraction = new ushort[StarLines];
    private readonly ushort[] _starSpeed = new ushort[StarLines];

    /// <summary>The stars' horizontal scrolls ($7E:F702 + 2 x line).</summary>
    public IReadOnlyList<ushort> StarX => _starX;

    /// <summary>The stars' scroll fractions in 1/65536 px ($7E:F742 + 2 x line).</summary>
    public IReadOnlyList<ushort> StarFractions => _starFraction;

    /// <summary>The stars' speeds in 1/65536 px per step ($7E:F782 + 2 x line).</summary>
    public IReadOnlyList<ushort> StarSpeeds => _starSpeed;

    /// <summary>$00:B02A (stage setup $00:DDD7): the HDMA table, the HUD lines' scroll 0, and each star line a random speed
    /// (the generator's next value | $0100). Positions and fractions start at 0 (the capture's first table, frame 17,760).</summary>
    public void SetUp(Rng rng)
    {
        for (int i = 0; i < StarLines; i++)
        {
            _starX[i] = 0;
            _starFraction[i] = 0;
            _starSpeed[i] = (ushort)(rng.Next() | 0x0100);
        }
    }

    /// <summary>$C2: the counter BG2's vertical scroll is taken from.</summary>
    public ushort Bg2Counter { get; private set; }

    /// <summary>$1E26: BG2's vertical scroll (the NMI writes it to $2110).</summary>
    public ushort Bg2VScroll { get; private set; }

    /// <summary>
    /// Stage 2's per-stage routine $00:C9EC (runs while $0358 != 0, after the scroll), with its colour animation (below):
    /// $00:B087 moves each star line by its speed (16-bit fraction, carry into the scroll); while $0358 is not 1 the counter $C2 rises by 1 and BG2's vertical scroll is a quarter of it. While $0358 is 1 the
    /// colour animation draws one random number ($00:CA79, $02:BC15: 1 in 32 sets palette entry $6F to $1F, else 0):
    /// <see cref="Twinkle"/>. Between them $03:C758 builds the mode-2 band's column offsets while $D2 = $12 (from $063E, which
    /// type $A5 writes: <see cref="CopyBand"/>).
    /// The colours ($00:C9F4-$CAA1, written into <paramref name="palette"/> from the pack table <paramref name="colours"/>,
    /// $04:CBED on): $C0 rises by 2, t = 2 x ($C0, inverted when bit 7 is set) (8 bits); entry 63 = $04:CC17 scaled by t
    /// (<see cref="PaletteBuffer.Scale"/>); while $0358 is 1 entries 42-45 = $04:CBED-$CBF3 scaled by t, entry 104 = $0F while
    /// bit 1 of the clock <paramref name="clock"/> ($D6) is set, else 0, and the twinkle in entry 111; else entry 94 = $04:CC55
    /// scaled by t; last, entry 62 = $04:CC15 scaled by t / 2 + $80.
    /// </summary>
    public void StageRoutine(int gate, Rng rng, int request = 0, ushort[]? band = null, int vScroll = 0,
        PaletteBuffer? palette = null, IReadOnlyList<int>? colours = null, int clock = 0)
    {
        for (int i = 0; i < StarLines; i++)
        {
            int sum = _starFraction[i] + _starSpeed[i];
            _starFraction[i] = (ushort)sum;
            _starX[i] = (ushort)(_starX[i] + (sum >> 16));
        }
        if (band != null) CopyBand(request, band, vScroll);   // $03:C758
        ColourClock = (byte)(ColourClock + 2);
        int t = ColourClock >= 0x80 ? ColourClock ^ 0xFF : ColourClock;
        t = t << 1 & 0xFF;                                     // $96: a triangle 0-254 of $C0
        void Write(int entry, int colour, int multiplier) => palette?.Load(entry, [PaletteBuffer.Scale(colours![colour], multiplier)]);
        Write(63, ColourAt0x17, t);
        if (gate == 1)
        {
            for (int k = 0; k < 4; k++) Write(42 + k, k, t);    // $04:CBED-$CBF3 into entries 42-45
            palette?.Load(104, [(ushort)((clock & 2) != 0 ? 0x0F : 0)]);
            Twinkle = (rng.Next() & 0x1F) == 0;
            palette?.Load(111, [(ushort)(Twinkle ? 0x1F : 0)]);
        }
        else
        {
            Bg2Counter++;
            Bg2VScroll = (ushort)(Bg2Counter >> 2);
            Write(94, ColourAt0x55, t);
        }
        Write(62, ColourAt0x15, (t >> 1) + 0x80);
    }

    /// <summary>$C0: the colour animation's clock (+2 a step, 8 bits).</summary>
    public byte ColourClock { get; private set; }

    // the colour table's words (pack table colours2, from $04:CBED): $CC15, $CC17, $CC55
    private const int ColourAt0x15 = 20, ColourAt0x17 = 21, ColourAt0x55 = 52;

    /// <summary>The colour animation's random twinkle in the last step with $0358 = 1 ($7E:22DE, palette entry $6F = $1F, else 0;
    /// the palette is step 9).</summary>
    public bool Twinkle { get; private set; }

    /// <summary>$03:C758 (called by the per-stage routine after the stars): while the palette request is $12 (the mode-2 band)
    /// $0604 = the first word of the band table ($063E, as enemy code left it the step before), the table's words 1-32 are queued
    /// for BG3's offset row $5C20 (copied at the end of the step, after enemy code wrote them again: <see cref="EndOfStep"/>), and
    /// the table is reset to BG1's vertical scroll ($1E22 - 1) | $2000.</summary>
    public void CopyBand(int request, ushort[] band, int vScroll)
    {
        if (request != Mode2Request) return;
        BandVScroll = band[0];
        _bandQueued = true;
        Array.Fill(band, (ushort)((vScroll - 1) & 0x3FF | 0x2000));
    }

    private bool _bandQueued;

    /// <summary>The copy <see cref="CopyBand"/> queued: the band table's words 1-32 become the column offsets.</summary>
    public void EndOfStep(ushort[] band)
    {
        if (!_bandQueued) return;
        _bandQueued = false;
        ColumnOffsets = band[1..33];
    }

    /// <summary>HDMA channel 6 (the starfield, $420C bit 6): on at the start; sub-command $16 ($02:C188) turns it off,
    /// sub-command $12 with argument 0 ($02:C19B) on again.</summary>
    public bool StarsShown { get; internal set; } = true;

    /// <summary>The fixed-colour gradient on BG2 (HDMA channel 7 from $1E:FA78, colour maths $2131 = 2): sub-command $0C ($02:C0A5,
    /// NMI setup $3E = $8003) turns it on; on stage 2 it stays on to the boss.</summary>
    public bool Gradient { get; internal set; }

    /// <summary>$0602 as sub-command $11 ($02:C175) sets it: the line after which the mode-2 band ends (0: to the bottom); under
    /// request $0B enemy code sets it as BG1's horizontal scroll in the band.</summary>
    public int SplitWord { get; set; }

    /// <summary>$0604: BG1's vertical scroll in the band (requests $12 and $0B). Under $12 the band table's first word ($A5,
    /// <see cref="CopyBand"/>); under $0B enemy code not ported yet sets it (pictures take it from the capture).</summary>
    public int BandVScroll { get; set; }

    /// <summary>Row 1 of BG3's tilemap at $5C00 in the mode-2 band: 32 per-column vertical offsets for BG1 (bit 13 set: the
    /// column's vertical scroll is bits 0-9), from the band table type $A5 writes (<see cref="EndOfStep"/>); null = none yet.</summary>
    public IReadOnlyList<ushort>? ColumnOffsets { get; set; }

    /// <summary>The boss arena's picture set-up so far (script sub-commands $0F, $13, $15 before the boss at 7,296); the mode-7
    /// picture itself is step 8.</summary>
    public ArenaSetup Arena { get; set; }

    /// <summary>What the renderer needs for one picture, with the layers' positions and the palette request in force.</summary>
    public SideViewFrame Frame(StageScroll scroll, int paletteRequest)
    {
        Bg1Band? band = paletteRequest switch
        {
            Mode2Request => new Bg1Band(BandFirstLine, SplitWord == 0 ? 224 : SplitWord - 1, scroll.Bg1.Position, BandVScroll,
                OffsetPerTile: true),
            PlanetRequest => new Bg1Band(PlanetBandFirstLine, PlanetBandEndLine, SplitWord, BandVScroll, OffsetPerTile: false),
            _ => null,
        };
        return new SideViewFrame(scroll.Bg1.Position, 0x3FF, scroll.Bg2.Position, Bg2VScroll,
            StarsShown && paletteRequest != Mode2Request ? _starX.Select(x => (int)x).ToArray() : null, Gradient, band,
            band is { OffsetPerTile: true } ? ColumnOffsets : null) { ArenaScreen = Arena.HasFlag(ArenaSetup.Prepared) };
    }
}

/// <summary>
/// A side-view stage's picture for the renderer (M5): BG1 and BG2 scrolls (BG1's vertical scroll is $1E22 - 1 = $3FF outside the
/// band; positions in pixels, the renderer takes them modulo the tilemap), the star scrolls (null: no stars on BG3), the gradient
/// on BG2, and BG1's band (the mode-2 section or request $0B's) with the column offsets of the mode-2 band; <see cref="Mode7"/> the boss's mode-7 picture (M5 step 8).
/// </summary>
public sealed record SideViewFrame(
    int Bg1HScroll,
    int Bg1VScroll,
    int Bg2HScroll,
    int Bg2VScroll,
    IReadOnlyList<int>? Stars,
    bool Gradient,
    Bg1Band? Band,
    IReadOnlyList<ushort>? ColumnOffsets)
{
    /// <summary>Stage 4's water and camera (null on other stages).</summary>
    public WaterPicture? Water { get; init; }

    /// <summary>Stage 2's boss: BG1 is its mode-7 picture below the HUD (null: not).</summary>
    public Enemies.Mode7View? Mode7 { get; init; }

    /// <summary>The boss arena's main screen (from sub-command $0F, the NMI's HDMA set-up $3E = $8002: channel 5 writes $212C from
    /// ROM $01:82CC, 24 lines $17 then $11 to the bottom): lines from <see cref="ArenaFirstLine"/> on show BG1 and sprites only.</summary>
    public bool ArenaScreen { get; init; }

    public const int ArenaFirstLine = 24;

    /// <summary>The band tilemap ($3800-$3FFF, <see cref="Stage.BandTilemap"/>: words by column and row as <see cref="Stage.BandTilemap.WordOf"/>), what
    /// BG1 shows on the mode-2 band's lines and the mode-7 map's rows 112-127; a new array only when it changed (null: none).</summary>
    public ushort[]? BandTilemap { get; init; }

    /// <summary>Stage 6 (null on the other stages): the layers from the RAM tilemaps, the tile base, the main screen and the star rows.</summary>
    public Stage6View? Six { get; init; }
}

/// <summary>What the script did to prepare stage 2's boss arena (docs/stage2-findings.md section 11).</summary>
[Flags]
public enum ArenaSetup
{
    None = 0,

    /// <summary>Sub-command $0F ($02:C116, position 6,296): $0700/$0710 = 0, the NMI's set-up $3E = $8002, $03:B51F, entry 0 = $10C6.</summary>
    Prepared = 1,

    /// <summary>Sub-command $13 ($02:C1B8, 7,256): $1E10 = $38, $210C = $44, the HUD drawn into the tilemap at $3800 ($00:DAD3).</summary>
    HudMoved = 2,

    /// <summary>Sub-command $15 ($02:C1D5, 7,247): $7F:8000-$8FFF cleared.</summary>
    BufferCleared = 4,
}

/// <summary>Screen lines [<see cref="FirstLine"/>, <see cref="EndLine"/>) where BG1 has its own scrolls; with
/// <see cref="OffsetPerTile"/> BG mode 2 (BG1's tilemap $3800: the HUD rows 0-2 blank, no BG3).</summary>
public readonly record struct Bg1Band(int FirstLine, int EndLine, int HScroll, int VScroll, bool OffsetPerTile);

/// <summary>
/// Stage 6's picture for the renderer (M5 step 12am, docs/stage6-findings.md section 19): BG1's and BG2's tilemaps as the RAM tilemaps hold them (64 entries per
/// row; the space part 64 rows of a 64 x 64 tilemap, the base part 32 rows), the tile base in 8 x 8 tiles of video memory (512 = word $2000 in the space part,
/// 256 = word $1000 from command $10), which layers the main screen shows, and BG3's star rows (null: HDMA channel 6 off). The frame's scrolls are the registers.
/// </summary>
public sealed record Stage6View(ushort[] Bg1Map, int Bg1Rows, ushort[]? Bg2Map, int Bg2Rows, int ChrBase, bool Bg1On, bool Bg2On, IReadOnlyList<int>? Stars)
{
    /// <summary>The fixed colour (BGR555) subtracted from BG1, BG2 and the backdrop outside both colour windows (the base entry's fade, gate 5: $00:9A37 sets
    /// $2130 = $10, $2131 = $A3, $2125 = $F0, $212B = $04); 0: none.</summary>
    public int Subtract { get; init; }

    /// <summary>The colour window table ($0920-$0C9F, 4 bytes a line: window 1 left, right, window 2 left, right) while the fade runs; null: no window.</summary>
    public byte[]? Window { get; init; }

    /// <summary>The main and sub screens ($212C, $212D bits: 1 BG1, 2 BG2, 4 BG3, $10 sprites) and the layers whose pixels get the sub screen added ($2131 bits, $20 the
    /// backdrop; the final boss sets $2130 = 2): the stage's $17, 0, 0 outside the boss.</summary>
    public int Main { get; init; } = 0x17;
    public int Sub { get; init; }
    public int Maths { get; init; }

    /// <summary>The final boss's phase 3: BG1's horizontal scroll per line (word 0 for line 0, then words 1-32 over and over); null: none.</summary>
    public IReadOnlyList<ushort>? Bg1Wave { get; init; }

    /// <summary>The hull laser's beam ($CA, $3E = $8004: HDMA channel 7 writes the fixed colour $2132 from $0930, $2130 = $10 maths only inside the colour
    /// window, $2131 = $23 add on BG1, BG2 and the backdrop, $2125 = $20 the colour window = window 1, its edges $2126/$2127 from the laser): lines
    /// [FirstLine, FirstLine + Lines), x from Left to Right (inclusive), the fixed colour (BGR555) added; null: none.</summary>
    public (int FirstLine, int Lines, int Left, int Right, int Colour)? Laser { get; init; }

    /// <summary>The flash $C7's band ($3E = $800D: HDMA channel 7 writes window 1's edges $2126/$2127 for each line from $7E:FA00, $2130 = $10 maths only
    /// inside the colour window, $2131 = $33 add on BG1, BG2, the sprites and the backdrop, $2125 = $20): each picture line's window word (low byte left, high
    /// byte right, inclusive; left above right empty) and the fixed colour (BGR555) added; null: none.</summary>
    public (IReadOnlyList<ushort> Lines, int Colour)? Flash { get; init; }
}
