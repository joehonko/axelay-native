using Axelay.Core.Objects;
using Axelay.Core.Player;

namespace Axelay.Core.Flow;

/// <summary>The title's tables the logic needs (the pack's screens/title).</summary>
/// <param name="Palette">The title's 256 colours ($04:C409).</param>
/// <param name="Sparkles">$01:8409: 32 bytes, the colour of row 2 a sparkle lights (random &amp; 31).</param>
/// <param name="Gold">The logo's gold texture: the sprite definition $05:91E7 draws from $F577 (bank $04).</param>
public sealed record TitleTables(IReadOnlyList<ushort> Palette, IReadOnlyList<byte> Sparkles, IReadOnlyList<SpritePiece> Gold);

/// <summary>What the title shows (the frame view; M6 step 5).</summary>
/// <param name="FlyIn">The fly-in's state ($0E04): 1 sparkles, 2 the logo from black to white, 3 from white to its colours, 4-5 the menu.</param>
/// <param name="Palette">The 256 colours as the step left them (rows 2 and 9 change in the fly-in; row 9 cycles at the menu).</param>
/// <param name="MenuShown">The texts are drawn (fly-in state 4 has run).</param>
/// <param name="Cursor">0 START, 1 SET UP.</param>
/// <param name="Credit">CREDIT's number ($1E60).</param>
/// <param name="Bg2Scroll">BG2's vertical scroll ($1E26: one line up a step).</param>
/// <param name="Brightness">$1E00.</param>
public sealed record TitleView(int FlyIn, IReadOnlyList<ushort> Palette, bool MenuShown, int Cursor, int Credit, ushort Bg2Scroll,
    IReadOnlyList<OamEntry> Sprites, int Brightness);

/// <summary>
/// The title's fly-in and menu ($00:B618, one call a step from title sub-state 0 on; docs/flow-findings.md section 8). Each call scrolls
/// BG2 one line; any press clears the idle count and, in fly-in states 1-4, jumps to state 4. States 1-3 last 128 steps each (the
/// step that reaches 128 only moves on): 1 sparkles (row 2 black, one random colour of it white), 2 the gold sprite and rows 2 and 9
/// grey rising from black (v = count / 4 in each channel) with a sparkle, 3 rows 2 and 9 (entries 1-15) from white to their colours
/// ($00:D2FF with factor 2 x count); 4 the whole palette back, the texts, the cursor on START; 5 the menu: row 9 cycles, Down or Select
/// move the cursor down, Up up (two lines, wrapping).
/// </summary>
public sealed class TitleScreen(TitleTables tables)
{
    private readonly ushort[] _palette = [.. tables.Palette];
    private readonly List<OamEntry> _sprites = [];
    private bool _menu;

    /// <summary>$0E04.</summary>
    public int FlyIn { get; private set; }

    /// <summary>$0E06.</summary>
    public int Count { get; private set; }

    /// <summary>$0E00.</summary>
    public int Cursor { get; private set; }

    /// <summary>(M7) The sound commands the title pushed in the step ($00:9C0E), in order; the flow takes them.</summary>
    public List<int> Sounds { get; } = [];

    /// <summary>$0E02: steps without a press (at $400 the demo).</summary>
    public int Idle { get; set; }

    /// <summary>$1E26.</summary>
    public ushort Bg2Scroll { get; private set; }

    /// <summary>Title sub-state 0 ($00:9EA5): $0E02-$0E08 cleared, the scrolls 0 ($00:9D93).</summary>
    public void Reset()
    {
        Idle = 0;
        FlyIn = Count = 0;
        Bg2Scroll = 0;
        _menu = false;
        _sprites.Clear();
    }

    /// <summary>Start was taken ($00:B9AB): row 9 back to the palette's.</summary>
    public void Chosen()
    {
        for (int i = 0; i < 16; i++) _palette[144 + i] = tables.Palette[144 + i];
    }

    /// <summary>$00:B618 with the step's new presses; <paramref name="stepCount"/> is $36 (row 9's cycle).</summary>
    public void Step(Pad pressed, ushort stepCount, Rng rng)
    {
        Bg2Scroll--;
        if (pressed != Pad.None)
        {
            Idle = 0;
            if (FlyIn is > 0 and < 5) { FlyIn = 4; Count = 0; }
        }
        _sprites.Clear();
        switch (FlyIn)
        {
            case 0:   // $00:B655: the screen's set-up, rows 2 and 9 black
                Array.Copy(tables.Palette.ToArray(), _palette, 256);
                Array.Clear(_palette, 32, 16);
                Array.Clear(_palette, 144, 16);
                Next();
                break;
            case 1:   // $00:B7C3
                if (++Count == 0x80) { Next(); break; }
                Array.Clear(_palette, 32, 16);
                Sparkle(rng);
                break;
            case 2:   // $00:B7F1
                DrawGold();
                if (++Count == 0x80) { Next(); break; }
                int v = Count >> 2;
                Array.Fill(_palette, (ushort)(v | v << 5 | v << 10), 32, 16);
                Array.Fill(_palette, (ushort)(v | v << 5 | v << 10), 144, 16);
                Sparkle(rng);
                break;
            case 3:   // $00:B845
                DrawGold();
                if (++Count == 0x80) { Next(); break; }
                int f = Count * 2 & 0xFF;
                for (int i = 1; i < 16; i++)
                {
                    _palette[32 + i] = TowardsWhite(tables.Palette[32 + i], f);
                    _palette[144 + i] = TowardsWhite(tables.Palette[144 + i], f);
                }
                break;
            case 4:   // $00:B866
                DrawGold();
                Array.Copy(tables.Palette.ToArray(), _palette, 256);
                _menu = true;
                Cursor = 0;
                Next();
                break;
            default:  // $00:B8C1
                DrawGold();
                CycleRow9(stepCount);
                if ((pressed & (Pad.Down | Pad.Select)) != 0) { Cursor = Cursor + 1 == 2 ? 0 : Cursor + 1; Sounds.Add(0x3E); }   // $00:B90F
                else if ((pressed & Pad.Up) != 0) { Cursor = Cursor - 1 < 0 ? 1 : Cursor - 1; Sounds.Add(0x3E); }
                break;
        }
    }

    private void Next() { FlyIn++; Count = 0; }

    // a random entry of row 2 ($01:8409 by random & 31) white
    private void Sparkle(Rng rng) => _palette[32 + tables.Sparkles[rng.Next() & 0x1F]] = 0x7FFF;

    // $00:B964: row 9 = the palette's row 9 (16 colours from $04:C529) rotated by $36 & $FF colours while that is below 15, else as it is
    // ($B9A6): a glint across the gold once every 256 steps
    private void CycleRow9(ushort stepCount)
    {
        int start = (stepCount & 0xFF) < 15 ? stepCount & 0xFF : 0;
        for (int i = 0; i < 16; i++) _palette[144 + i] = tables.Palette[144 + (start + i) % 16];
    }

    /// <summary>$00:D2FF: each channel 31 - (31 - c) x f / 256 (f = 0: white, 256: the colour).</summary>
    public static ushort TowardsWhite(ushort colour, int f)
    {
        int Ch(int c) => 31 - ((31 - c) * f >> 8);
        return (ushort)(Ch(colour & 31) | Ch(colour >> 5 & 31) << 5 | Ch(colour >> 10 & 31) << 10);
    }

    // $00:B94F: object $1000 at X $4000, Y $1F00 drawn by $05:91E7 with the definition $F577
    private void DrawGold()
    {
        const int x = 0x4000, y = 0x1F00;
        foreach (var p in tables.Gold)
        {
            if (((p.Dy >> 1) + (y >> 8) + 8 & 0xFF) >= 0x78) continue;
            _sprites.Add(new OamEntry((ushort)(x + (p.Dx << 7)) >> 7, ((y >> 7) + p.Dy) & 0xFF, p.Word, true));
        }
    }

    public TitleView View(int credit, int brightness) =>
        new(FlyIn, [.. _palette], _menu, Cursor, credit, Bg2Scroll, [.. _sprites], brightness);
}
