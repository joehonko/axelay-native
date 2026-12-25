namespace Axelay.Core.Flow;

/// <summary>A later palette program of the logo (pack logo.json): its number (<see cref="LogoView.Hdma"/>), the first colour and the colours it writes.</summary>
public sealed record LogoLoad(int Number, int FirstColour, ushort[] Colours);

/// <summary>What the Konami logo shows (the frame view; M6 step 5).</summary>
/// <param name="State">$0E60: the animation's state (0-10).</param>
/// <param name="Frame">The tilemap frame state 1 drew last (0-3; $02:FE57 by $0E64), -1 before the first.</param>
/// <param name="Palette">The 256 colours as the step left them (rotations in rows 0-3, the white rising in colours 0 and 1).</param>
/// <param name="Scroll">$1E20, $1E22, $1E24 (BG1 horizontal and vertical, BG2 horizontal).</param>
/// <param name="Hdma">The HDMA list last set (0 $ECE5 at the set-up, 1 $ED03, 2 $ED0C, 3 $ECFA).</param>
/// <param name="Brightness">$1E00.</param>
public sealed record LogoView(int State, int Frame, IReadOnlyList<ushort> Palette, (ushort Bg1H, ushort Bg1V, ushort Bg2H) Scroll, int Hdma, int Brightness);

/// <summary>
/// The Konami logo (mode 0 sub-state 1: $02:FD7B, its state $0E60 through the table $02:FD8F; docs/flow-findings.md section 8). Start or
/// Select ends it at once (mode 0 checks before the animation runs). States: 0 the set-up (scrolls $100, $400, $100, brightness 15,
/// $0E66 = 3); 1 every other step the next of four tilemap frames, BG1's horizontal scroll - 8 a step until 0 (32 steps, then BG2's
/// to 0); 2 every fourth step row 3's entries 2-15 rotate, three times; 3 BG1's vertical scroll - 2 a step for 128 steps; 4 one step;
/// 5 the second HDMA list (waits for the sound driver: one step in the captures); 6 rows 1 and 2 rotate ten times (entries 6-15), a
/// three-step pause, then row 0 (entries 5-15) every other step eleven times; 7 one step; 8 colours 0 and 1 rise to white by
/// $0421 a step; 9 256 steps (Start ends them); 10 the brightness down by one a step, then the logo is over ($0E62).
/// </summary>
public sealed class LogoScreen(IReadOnlyList<ushort>? palette = null, IReadOnlyList<LogoLoad>? loads = null)
{
    private readonly ushort[] _palette = palette != null ? [.. palette] : new ushort[256];
    private int _frame = -1, _hdma, _pending;

    public int State { get; private set; }
    public bool Done { get; private set; }

    /// <summary>(M7) Where the logo's sound requests go (the flow's queue).</summary>
    public Axelay.Core.Sound.SoundQueue Sound { get; set; } = new();

    /// <summary>$0E64, $0E66, $0E68, $0E6A.</summary>
    public int Count64 { get; private set; }
    public int Count66 { get; private set; }
    public int Count68 { get; private set; }
    public int Count6A { get; private set; }

    public ushort Bg1H { get; private set; }
    public ushort Bg1V { get; private set; }
    public ushort Bg2H { get; private set; }
    public int Brightness { get; private set; }

    /// <summary>Mode 0 sub-state 0 ($00:9E45): $0E60 and $0E62 cleared. $0E64 is not cleared there, but every way back to the logo clears the work
    /// RAM $0000-$1DFF first ($00:A824 and $00:AB78 through $00:DAAE), so it is 0 here too: a logo skipped in state 6 left up to 10, and the next one's frame number ran past the four.</summary>
    public void Reset()
    {
        State = 0;
        Count64 = 0;
        Done = false;
        _frame = -1;
        _hdma = 0;
        _pending = 0;
        if (palette != null) Array.Copy(palette.ToArray(), _palette, 256);
    }

    /// <summary>$02:FD7B: one step of the animation (<paramref name="stepCount"/> is $36 after this step's count).</summary>
    public void Step(ushort stepCount, Player.Pad pressed)
    {
        switch (State)
        {
            case 0:   // $02:FDA5
                Sound.Load(0x8171);                                   // $02:FDAD: the title's sound set, at once
                if (palette != null) Array.Copy(palette.ToArray(), _palette, 256);
                (Bg1H, Bg1V, Bg2H) = (0x100, 0x400, 0x100);
                Brightness = 15;
                Count66 = 3;
                State++;
                break;
            case 1:   // $02:FE57
                if ((stepCount & 1) == 0)
                {
                    _frame = Count64;
                    Count64 = (Count64 + 1) & 3;
                }
                Bg1H -= 8;
                if (Bg1H == 0) { Bg2H = 0; State++; }
                break;
            case 2:   // $02:FE96
                if ((stepCount & 3) != 0) break;
                Rotate(48 + 2);
                if (--Count66 == 0) State++;
                break;
            case 3:   // $02:FEAC
                Bg1V -= 2;
                if ((Bg1V & 0x100) == 0) { Count6A = 1; State++; }
                break;
            case 4:
            case 7:   // $02:FF6D
                if (--Count6A == 0) State++;
                break;
            case 5:   // $02:FEC5
                Sound.Push(0x67);                                     // $02:FEE0 (after the wait for the load, $40: none in the port)
                Count64 = Count66 = Count68 = 10;
                _hdma = 1;
                _pending = 1;
                State++;
                break;
            case 6:   // $02:FEEC
                if (Count64 != 0)
                {
                    if (Count64 == 10) { _hdma = 2; _pending = 2; }
                    Count64--;
                    Rotate(16 + 6);
                }
                if (Count66 >= 0)
                {
                    Rotate(32 + 6);
                    Count66--;
                    Count6A = 3;
                    break;
                }
                if (Count6A != 0)
                {
                    if (--Count6A == 0) { _hdma = 3; _pending = 3; }
                    break;
                }
                if (Count68 < 0) { Count6A = 1; State++; break; }
                if ((stepCount & 1) != 0) break;
                Count68--;
                Rotate(5);
                break;
            case 8:   // $02:FF42
                ushort c = (ushort)(_palette[0] + 0x0421);
                _palette[0] = _palette[1] = c;
                if (c == 0x7FFF) { Count6A = 0x100; State++; }
                break;
            case 9:   // $02:FF64
                if ((pressed & Player.Pad.Start) != 0 || --Count6A == 0) State++;
                break;
            default:  // $02:FF76
                if (--Brightness == 0) Done = true;
                break;
        }
        // the task interpreter ($00:8A3D) runs after the state: a program started in this step writes its colours now, over what the step rotated
        if (_pending != 0) { Load(_pending); _pending = 0; }
    }

    // the palette program the view's number names ($00:8A2A starts it; it writes its row of 16 colours)
    private void Load(int number)
    {
        var load = loads?.FirstOrDefault(l => l.Number == number);
        if (load != null) Array.Copy(load.Colours, 0, _palette, load.FirstColour, load.Colours.Length);
    }

    // $02:FF7F: the entries from <paramref name="first"/> to the end of its row of 16 move down one, the first to the end
    private void Rotate(int first)
    {
        int end = (first | 15) + 1;
        ushort a = _palette[first];
        Array.Copy(_palette, first + 1, _palette, first, end - first - 1);
        _palette[end - 1] = a;
    }

    public LogoView View() => new(State, _frame, [.. _palette], (Bg1H, Bg1V, Bg2H), _hdma, Brightness);
}
