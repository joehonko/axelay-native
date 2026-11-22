using Axelay.Core.Player;

namespace Axelay.Core.Flow;

/// <summary>What the set-up screen shows (the frame view; M6 step 5).</summary>
/// <param name="Cursor">The cursor's line ($0E00: 0-3 the buttons, 4 TRIGGER SPEED, 5 LEVEL, 6 SOUND, 7 BRIGHTNESS, 8 EXIT, 9 the sound
/// test, which no input reaches).</param>
/// <param name="Values">$1E50-$1E5E.</param>
/// <param name="SoundTest">$0E02 (line 9's value).</param>
/// <param name="Brightness">$1E00.</param>
public sealed record SetupView(int Cursor, IReadOnlyList<int> Values, int SoundTest, int Brightness);

/// <summary>
/// The set-up screen's input (mode $0A sub-state 2, $00:D7CE; docs/flow-findings.md section 8), one step with the new presses of the pad
/// that opened it. In order: Start leaves (the continues become 7 - 2 x LEVEL, $00:D863); Up and Down (or Select) move the cursor over
/// lines 0-8, wrapping; Left and Right step the line's value, wrapping (lines 8: nothing; 9: the sound test, which plays nothing); else, on a button line
/// (0-3), A, B, X, Y, R or L (that order) becomes the line's button; on EXIT (8) any of the other buttons leaves too.
/// </summary>
public sealed class SetupScreen(GameOptions options)
{
    /// <summary>$0E00.</summary>
    public int Cursor { get; private set; }

    /// <summary>$0E02.</summary>
    public int SoundTest { get; private set; }

    /// <summary>$00:A95E and $00:D698: the cursor on line 0, the sound test 0.</summary>
    public void SetUp() => (Cursor, SoundTest) = (0, 0);

    /// <summary>(M7) The sound commands this screen pushed in the step ($00:9C0E), in order; the flow takes them.</summary>
    public List<int> Sounds { get; } = [];

    // the SOUND line (6): $72 for its first value, $73 for its second ($00:D863, $00:D8E6, $00:D943)
    private int SoundModeCommand => options.Values[6] != 0 ? 0x73 : 0x72;

    /// <summary>One step; true when the screen is left. Moves and changed values push $3E; a change of SOUND pushes its command
    /// first, and leaving pushes it too.</summary>
    public bool Step(Pad pressed)
    {
        if (pressed == Pad.None) return false;
        if ((pressed & Pad.Start) != 0) { Sounds.Add(SoundModeCommand); return true; }
        if ((pressed & Pad.Up) != 0) { Cursor = Cursor - 1 < 0 ? 8 : Cursor - 1; Sounds.Add(0x3E); return false; }
        if ((pressed & (Pad.Down | Pad.Select)) != 0) { Cursor = Cursor + 1 == 9 ? 0 : Cursor + 1; Sounds.Add(0x3E); return false; }
        if ((pressed & (Pad.Left | Pad.Right)) != 0)
        {
            int step = (pressed & Pad.Left) != 0 ? -1 : 1;
            if (Cursor == 8) return false;
            if (Cursor == 9) { SoundTest = (SoundTest + step + 0x79) % 0x79; return false; }   // $00:D910 / $00:D96D: no sound
            int n = GameOptions.LineValues[Cursor];
            options.Values[Cursor] = (options.Values[Cursor] + step + n) % n;
            if (Cursor == 6) Sounds.Add(SoundModeCommand);
            Sounds.Add(0x3E);
            return false;
        }
        if (Cursor < 4)
        {
            int code = GameOptions.ButtonCodes.ToList().FindIndex(b => (pressed & b) != 0);
            if (code >= 0 && options.Values[Cursor] != code) { options.Values[Cursor] = code; Sounds.Add(0x3E); }   // $00:D850: the same code: nothing
            return false;
        }
        if (Cursor != 8) return false;   // $00:D837: line 9 (the sound test) returns at once ($00:D7BA); lines 4-7 ignore the other buttons
        Sounds.Add(SoundModeCommand);    // on EXIT the other buttons leave ($00:D863)
        return true;
    }

    public SetupView View(int brightness) => new(Cursor, [.. options.Values], SoundTest, brightness);
}
