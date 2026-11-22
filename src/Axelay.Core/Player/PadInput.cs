namespace Axelay.Core.Player;

/// <summary>
/// The SNES pad as the original reads it ($4218-$4219 into one word, $00:9DDD): low byte A X L R (bits 7-4), high byte
/// B Y Select Start Up Down Left Right (bits 15-8).
/// </summary>
[Flags]
public enum Pad : ushort
{
    None = 0,
    R = 0x0010,
    L = 0x0020,
    X = 0x0040,
    A = 0x0080,
    Right = 0x0100,
    Left = 0x0200,
    Down = 0x0400,
    Up = 0x0800,
    Start = 0x1000,
    Select = 0x2000,
    Y = 0x4000,
    B = 0x8000,
}

/// <summary>Which pad buttons do what (the original's $0E74-$0E7A; defaults as in the save state and the demo setup $00:A1B4).</summary>
public sealed record ButtonMap(Pad Fire = Pad.B, Pad SecondFire = Pad.A, Pad NextWeapon = Pad.R, Pad PreviousWeapon = Pad.L);

/// <summary>
/// The game's input word for one step ($02:B8DC, docs/ship-findings.md section 3): directions count while held, buttons only
/// on the step they are newly pressed. Auto-fire: a counter runs down each step; when it reaches 0 the two fire buttons are
/// forgotten as held, so a held fire button counts as new on the next step; below 0 it restarts at (5 - rapid-fire setting) x 2.
/// </summary>
public sealed class PadInput
{
    private const ushort HeldBits = 0x0F0F;   // directions (and the pad's unused low bits) count while held

    public ButtonMap Map { get; }

    /// <summary>The rapid-fire setting ($1E38; 2 in the save state: a held fire button fires every 7 steps).</summary>
    public int RapidFire { get; }

    /// <summary>This step's word ($0E70).</summary>
    public Pad Word { get; private set; }

    /// <summary>The buttons taken as held for the next step's new-press test ($0E72).</summary>
    public Pad Held { get; private set; }

    /// <summary>The auto-fire counter ($0E7C, 16 bits).</summary>
    public ushort AutoFireCounter { get; private set; }

    public PadInput(ButtonMap? map = null, int rapidFire = 2)
    {
        Map = map ?? new ButtonMap();
        RapidFire = rapidFire;
    }

    /// <summary>What the screen before the stage left in $0E70/$0E72 (the weapon select after a continue left Left in both: it reads
    /// the pad through $02:B8DC too, Hypothesis, M6). The fly-in does not step the input, so the first play step sees them.</summary>
    public void Carry(Pad word, Pad held) => (Word, Held) = (word, held);

    /// <summary>The same with the auto-fire counter (a stage after another starts with what the last one left).</summary>
    public void Carry(Pad word, Pad held, ushort autoFireCounter)
    {
        Carry(word, held);
        AutoFireCounter = autoFireCounter;
    }

    public void Step(Pad pad)
    {
        Word = (Pad)((ushort)pad & ((ushort)~(ushort)Held | HeldBits));
        Held = pad;
        AutoFireCounter--;
        if (AutoFireCounter == 0)
            Held &= ~(Map.Fire | Map.SecondFire);
        else if ((short)AutoFireCounter < 0)
            AutoFireCounter = (ushort)((5 - RapidFire) * 2);
    }

    /// <summary>True if any of <paramref name="buttons"/> is in this step's word.</summary>
    public bool Has(Pad buttons) => (Word & buttons) != 0;
}
