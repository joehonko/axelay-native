using Axelay.Core.Objects;
using Axelay.Core.Player;
using Axelay.Core.Stage;

namespace Axelay.Core.Flow;

/// <summary>The weapon select's tables the logic needs (from the pack's screens/weapon/selection.json; RomTools WeaponSelect).</summary>
/// <param name="Options">Per stage and slot the weapon ids offered ($05:9CD5).</param>
/// <param name="Glow">Per slot the blend list of its label's colours ($05:99D3/$99DD/$99E7: source address, buffer address, targets, 0).</param>
/// <param name="SlotColours">The six colours copied to entries <paramref name="FirstSlotColour"/>.. each step ($04:C30F).</param>
/// <param name="Frame">The cursor's and the chosen weapons' frame ($05:9E42).</param>
/// <param name="Ring">The rings beside the names ($05:9E4A).</param>
public sealed record WeaponSelectTables(IReadOnlyList<IReadOnlyList<IReadOnlyList<int>>> Options, IReadOnlyList<IReadOnlyList<int>> Glow,
    IReadOnlyList<int> SlotColours, int FirstSlotColour, IReadOnlyList<SpritePiece> Frame, IReadOnlyList<SpritePiece> Ring);

/// <summary>What the weapon select shows (the frame view; M6 step 4). The renderer draws the screen's pack layers and over them what the
/// selection wrote: each place's picture lit or not, the name rows, the preview and its label, the stage number, the sprites and the
/// slot labels' colours.</summary>
/// <param name="Stage">The stage (0-5): STAGE n and which pictures the panel holds.</param>
/// <param name="Brightness">The screen's brightness (0-15; $1E00).</param>
/// <param name="Lit">Per place (slot x 4 + option): its picture drawn with the cursor's palette.</param>
/// <param name="Names">Per slot the name row: -1 not drawn (empty), 0 cleared (Y/X went back), else the weapon id.</param>
/// <param name="Confirmed">Per slot: the name row drawn with the confirmed slot's small picture.</param>
/// <param name="Preview">The weapon whose preview the window shows (-1: the screen's own map).</param>
/// <param name="Label">The window's label: -1 the screen's own, 0 AIR, 1 GROUND.</param>
/// <param name="Sprites">The sprite buffer in the original's order.</param>
/// <param name="Colours">Palette entries the selection changed (the slot labels' glow).</param>
/// <param name="OptionsStage">The stage whose options are offered (-1: <paramref name="Stage"/>'s; New mode's boss rush).</param>
/// <param name="Band">The slot whose row is lightened (-1 none): the interrupt at line $0E04 = $78 + $20 x slot ($00:9655, $00:9268)
/// adds the fixed colour (7, 7, 7) inside the window for $1F lines; none once all three are chosen.</param>
public sealed record WeaponSelectView(int Stage, int Brightness, IReadOnlyList<bool> Lit, IReadOnlyList<int> Names, IReadOnlyList<bool> Confirmed,
    int Preview, int Label, IReadOnlyList<OamEntry> Sprites, IReadOnlyDictionary<int, ushort> Colours, int Band, int OptionsStage = -1)
{
    /// <summary>The stage whose options the panel shows: <see cref="Stage"/> unless New mode's boss rush offers another's (<see cref="BossRush.OptionsStage"/>).</summary>
    public int PanelStage => OptionsStage >= 0 ? OptionsStage : Stage;
}

/// <summary>
/// The weapon select's selection ($05:97A8 and $05:97CE set it up, $05:9865 runs each step of mode 4 sub-state 4; docs/flow-findings.md
/// section 7). Each slot in turn: Left/Right move the slot's cursor among the stage's options (wrapping), either fire button or Start
/// confirm it (the weapon id goes to the slot's word $0330 + 2 x slot), Y, X, B or A (when not a fire button) go back a slot (the slot
/// gone back to is cleared); the step after the third confirm ends the choice. What it draws, in the original's order per step: the
/// slot label colours back to their own and the current slot's pulsing with the clock, the rings and the chosen slots' frames, the
/// cursor's frame and lit picture, the current weapon's name and preview, then the input's effect (a move unlights the old picture
/// at once; the new one lights on the next step).
/// </summary>
public sealed class WeaponSelectScreen(WeaponSelectTables tables)
{
    public const int Slots = 3, Places = 12;

    private readonly bool[] _lit = new bool[Places];
    private readonly int[] _names = new int[Slots], _cursors = new int[Slots + 1];
    private readonly bool[] _confirmed = new bool[Slots];
    private readonly List<OamEntry> _sprites = [];
    private readonly PaletteBuffer _colours = new();
    private int _place;

    public int Stage { get; private set; }
    public int Slot { get; private set; }

    /// <summary>$0E00 while the selection runs: the current slot's cursor.</summary>
    public int Cursor { get; private set; }

    /// <summary>$0330-$0334: the weapon id chosen per slot (0 none).</summary>
    public ushort[] Chosen { get; } = new ushort[Slots];

    /// <summary>$0E12: 0 until the first step sets it from that step's presses; while not 0 the current slot's label pulses. Not cleared
    /// by the screen's set-up (it keeps what it had: Hypothesis, its other users are not read).</summary>
    public int GlowKey { get; set; }

    public int Preview { get; private set; } = -1;
    public int Label { get; private set; } = -1;

    private IReadOnlyList<int> Options(int slot) => tables.Options[_optionsStage][slot];

    private int _optionsStage;

    /// <summary>$05:97A8 and $05:97CE (sub-states 0 and 1): the slot and cursors to 0, BG3 cleared, STAGE n, the panel's pictures not lit.</summary>
    public void SetUp(int stage, int? optionsStage = null)
    {
        Stage = stage;
        _optionsStage = optionsStage ?? stage;
        Slot = Cursor = 0;
        Array.Clear(_cursors);
        Array.Clear(_lit);
        Array.Fill(_names, -1);
        Array.Clear(_confirmed);
        Array.Clear(Chosen);
        _sprites.Clear();
        Preview = Label = -1;
    }

    /// <summary>(M7) The sound commands the screen pushed in the step ($00:9C0E), in order; the flow takes them.</summary>
    public List<int> Sounds { get; } = [];

    /// <summary>One step of $05:9865 with the step's new presses and clock ($D6); true when the choice is done (carry set).</summary>
    public bool Step(Pad pressed, ushort clock, ButtonMap map)
    {
        // the labels' colours back to their own, the current slot's pulse ($03:E228), or the key's first setting
        _colours.Load(tables.FirstSlotColour, tables.SlotColours);
        if (GlowKey != 0)
        {
            if (Slot < Slots)
            {
                var list = tables.Glow[Slot];
                int t = clock << 1 & 0xFF;
                if (t >= 0x80) t ^= 0xFF;
                _colours.Blend(list, [.. tables.SlotColours.Skip((list[1] - PaletteBuffer.BufferAddress) / 2 - tables.FirstSlotColour)], t & 0x7F);
            }
        }
        else GlowKey = (int)((uint)pressed & 0xFFF0) - 0x40E0 & 0xFFFF;

        // the sprites: rings, the chosen slots' frames (last first), the cursor's frame ($05:9B38, $05:9A43)
        _sprites.Clear();
        for (int i = 0; i < Slots; i++) Draw(tables.Ring, 0x1E00, 0x37 + 0x18 * i);
        for (int k = Slot; k >= 1; k--) DrawFrame(k - 1, _cursors[k - 1]);
        if (Slot == Slots) { Sounds.Add(0x40); return true; }               // $05:99BF

        int id = Options(Slot)[Cursor];
        _place = Slot * 4 + Cursor;
        _lit[_place] = true;                                                  // $05:9A22
        DrawFrame(Slot, Cursor);
        _names[Slot] = id; _confirmed[Slot] = false;                          // $05:9B84
        Preview = id;                                                         // $05:98E4

        if ((pressed & (map.Fire | map.SecondFire | Pad.Start)) != 0)       // $05:9A9E
        {
            _confirmed[Slot] = true;
            Chosen[Slot] = (ushort)id;
            Slot++;
            if (Slot != Slots) Sounds.Add(0x3F);                              // $05:9AE9 (not for the third: $05:9AF3)
            Cursor = _cursors[Slot];
            return false;
        }
        if ((pressed & (Pad.B | Pad.Y | Pad.A | Pad.X)) != 0)               // $05:9B03
        {
            if (Slot == 0) return false;
            _names[Slot] = 0;
            Slot--;
            Chosen[Slot] = 0;
            Cursor = _cursors[Slot];
            _lit[_place] = false;                                             // $05:99F1
            return false;
        }
        int move = ((pressed & Pad.Right) != 0 ? 1 : 0) | ((pressed & Pad.Left) != 0 ? 2 : 0);
        if (move != 0)                                                        // $05:9967
        {
            Sounds.Add(0x3E);
            int next = Cursor + move switch { 1 => 1, 2 => -1, _ => 0 };
            int count = Options(Slot).Count;
            Cursor = next < 0 ? count - 1 : next >= count ? 0 : next;
            _cursors[Slot] = Cursor;
            _lit[_place] = false;
            return false;
        }
        Label = Ground(id) ? 1 : 0;                                           // $05:999F
        return false;
    }

    /// <summary>$05:99A3: the mask $0F80 shifted left by the id; the carry out picks GROUND.</summary>
    public static bool Ground(int id) => (0x0F80 << id & 0x10000) != 0;

    /// <summary>The loadout the choice leaves: the chosen ids in slots 0-2, the rest as before.</summary>
    public ushort[] Loadout(IReadOnlyList<ushort> before)
    {
        var l = before.ToArray();
        for (int s = 0; s < Slots; s++) l[s] = Chosen[s];
        return l;
    }

    public WeaponSelectView View(int brightness) =>
        new(Stage, brightness, [.. _lit], [.. _names], [.. _confirmed], Preview, Label, [.. _sprites], _colours.Snapshot(), Slot < Slots ? Slot : -1, _optionsStage == Stage ? -1 : _optionsStage);

    // $05:9A75: the frame at slot s, option o: X $1800 + o x $1400, Y high $84 + $20 x s
    private void DrawFrame(int s, int o) => Draw(tables.Frame, 0x1800 + 0x1400 * o, 0x84 + 0x20 * s);

    // $02:B143: each piece 16 x 16 at X = (x + dx x 128) / 128 (9 bits), Y = (Y high + dy) & $FF
    private void Draw(IReadOnlyList<SpritePiece> pieces, int x, int yHigh)
    {
        foreach (var p in pieces)
            _sprites.Add(new OamEntry((ushort)(x + (p.Dx << 7)) >> 7, (yHigh + p.Dy) & 0xFF, p.Word, true));
    }
}
