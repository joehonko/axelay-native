using Axelay.Core.Player;

namespace Axelay.Core.Stage;

/// <summary>
/// What the BG3 HUD shows (docs/enemy-findings.md section 13): the score and hi score (BCD), the lives as last drawn and the
/// lives row the drawings left (at the
/// stage start, each respawn and an extra life; <see cref="Ship.HudLives"/>) and the weapon icons of slots 0-2 (weapon id and
/// state: bit 0 the selected slot, bit 1 lost). The score and icons are redrawn whenever they change, so they follow the state.
/// </summary>
public sealed record StageHud(uint Score, uint HiScore, int Lives, IReadOnlyList<bool> LivesRow, IReadOnlyList<(int Id, int State)> Icons)
{
    public const int IconSlots = 3;

    /// <summary>The demo's PUSH START is shown ($00:A21D: while the clock's bit 5 is set; else blanks are drawn there).</summary>
    public bool PushStart { get; init; }

    public static StageHud From(StageRun run) =>
        new(run.Score.Value, run.Score.HiScore, run.Ship.HudLives, [.. run.Ship.HudLivesRow],
            [.. Enumerable.Range(0, IconSlots).Select(slot => ((int)(run.Weapons.Slots[slot] & 0x7F),
                run.Ship.HudIcons.Highlight(slot) | (run.Weapons.Slots.IsLost(slot) ? 2 : 0)))])
        { PushStart = run.Ship.Demo && (run.Clock & 0x20) != 0 };
}

/// <summary>A HUD number: six BCD digits from <paramref name="Column"/>, digit d as <paramref name="DigitBase"/> + d.</summary>
public readonly record struct HudNumber(int Row, int Column, int Digits, int DigitBase);

/// <summary>The HUD's layout as the host passes it from the pack (hud.json; the Core knows no packs): tilemap entries (SNES BG
/// words) of a 32-wide map.</summary>
public sealed record HudLayout(int Blank, IReadOnlyList<(int Row, int Column, int Entry)> Fixed, HudNumber Score, HudNumber HiScore,
    (int Row, int Column, int Entry, int Max) Lives, (int Row, int Column, int Width) Icons,
    IReadOnlyList<IReadOnlyList<IReadOnlyList<int>>> IconsById)
{
    public const int MapWidth = 32;

    /// <summary>The demo's PUSH START ($01:8379: characters, drawn with $2000 at row 2, column 11: the HUD's word + $4B).</summary>
    public IReadOnlyList<int> PushStartText { get; init; } = [];

    /// <summary>The map rows 0 to <paramref name="rows"/> - 1 as the HUD writers leave them for <paramref name="hud"/>
    /// (entries not written stay 0).</summary>
    public int[] Build(StageHud hud, int rows = 3)
    {
        var map = new int[MapWidth * rows];
        void Put(int row, int column, int entry) { if (row < rows && column < MapWidth) map[row * MapWidth + column] = entry; }
        foreach (var (row, column, entry) in Fixed) Put(row, column, entry);
        if (hud.PushStart) for (int k = 0; k < PushStartText.Count; k++) Put(2, 11 + k, PushStartText[k] | 0x2000);
        foreach (var (number, value) in new[] { (Score, hud.Score), (HiScore, hud.HiScore) })
        {
            bool started = false;
            for (int k = 0; k < number.Digits; k++)   // $02:B9B8: from the highest digit; leading zeros blank
            {
                int digit = (int)(value >> 4 * (number.Digits - 1 - k) & 0xF);
                started |= digit != 0;
                Put(number.Row, number.Column + k, started ? number.DigitBase + digit : Blank);
            }
        }
        for (int k = 0; k < hud.LivesRow.Count; k++)   // $00:BAAE, as the drawings left the row
            Put(Lives.Row, Lives.Column + k, hud.LivesRow[k] ? Lives.Entry : Blank);
        for (int slot = 0; slot < hud.Icons.Count; slot++)   // $02:90AA
        {
            var (id, state) = hud.Icons[slot];
            if (id >= IconsById.Count || IconsById[id][state].Count == 0) continue;
            var entries = IconsById[id][state];
            for (int k = 0; k < entries.Count; k++)
                Put(Icons.Row + k / Icons.Width, Icons.Column + slot * Icons.Width + k % Icons.Width, entries[k]);
        }
        return map;
    }
}

/// <summary>
/// The weapon icons' highlight as last drawn (docs/enemy-findings.md section 13): bit 0 of each shown slot's state. The
/// original redraws an icon only on events: the selection ($02:8FB0/$8FEE/$9025 draw the old slot plain, $02:904D the new
/// one highlighted and clears the blink counter $0360), every 16th step of that counter in the scroll step ($02:9082: the
/// selected slot, highlighted while bit 4 is clear), a weapon lost ($00:BF7E/$C2D7: highlighted) and the respawn ($00:BA78:
/// the selected slot highlighted, the others plain).
/// </summary>
public sealed class HudIcons
{
    private readonly int[] _drawn = new int[StageHud.IconSlots];

    /// <summary>$0360: steps since the last selection.</summary>
    public ushort Blink { get; private set; }

    public int Highlight(int slot) => _drawn[slot];

    public void Select(int oldSlot, int newSlot)
    {
        Draw(oldSlot, 0);
        Draw(newSlot, 1);
        Blink = 0;
    }

    public void Step(int selected)
    {
        Blink++;
        if ((Blink & 0xF) == 0) Draw(selected, (Blink & 0x10) == 0 ? 1 : 0);
    }

    public void Lost(int slot) => Draw(slot, 1);

    public void Redraw(int selected)
    {
        for (int slot = 0; slot < _drawn.Length; slot++) _drawn[slot] = slot == selected ? 1 : 0;
    }

    private void Draw(int slot, int highlight) { if (slot < _drawn.Length) _drawn[slot] = highlight; }
}
