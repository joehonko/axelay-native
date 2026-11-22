namespace Axelay.RomTools;

/// <summary>
/// The stage HUD on BG3 (docs/enemy-findings.md section 13). Its writes go through the video-memory queue $00:AC7B (an entry
/// to a VRAM word), $00:ACB3 (adds a word with priority, $2000 | value), $00:ACB6 (adds a word as it is), $00:ACC1 (closes it);
/// map words are relative to $0372 (BG3 map, VRAM word $5800):
/// <list type="bullet">
/// <item>score $02:B989: $0300 at $0372 + $23 and the hi score $1E4C at + $2D through $02:B9B8: six BCD digits, digit d as
/// d + 1, leading zeros blank ($02:BA4A);</item>
/// <item>lives $00:BAAE: at + $41, $5E - 1 entries $0060 (at most 9), then a blank;</item>
/// <item>weapon icons $02:90AA: slot n at + $35 + 3n, rows of three words; by weapon id ($0330 + 2n low 7 bits) and state
/// (bit 0: the selected slot $100E, bit 1: lost, $0330 bit 7) from the pointer table $01:DD31 + 2 x (4 x id + state).</item>
/// </list>
/// </summary>
public static class Hud
{
    public const int IconTable = 0x01DD31, IconIds = 12, IconStates = 4;

    public const int ScoreOffset = 0x23, HiScoreOffset = 0x2D, LivesOffset = 0x41, IconsOffset = 0x35;

    public const int LivesEntry = 0x2060, MaxLivesShown = 9, Priority = 0x2000;

    /// <summary>The icon entries by id and state: six words (top row, then bottom row), or none for a null pointer.</summary>
    public static List<List<List<int>>> ReadIcons(SnesRom rom) =>
        Enumerable.Range(0, IconIds).Select(id => Enumerable.Range(0, IconStates).Select(state =>
        {
            int pointer = rom.Word(0x01, (IconTable & 0xFFFF) + 2 * (IconStates * id + state));
            return pointer == 0 ? [] : Enumerable.Range(0, 6).Select(k => rom.Word(0x01, pointer + 2 * k)).ToList();
        }).ToList()).ToList();

    /// <summary>A text in the BG3 font as the HUD shows it: digits as value + 1, letters from $0B (A), others blank; with
    /// priority.</summary>
    public static int FontEntry(char c) => Priority | (c is >= '0' and <= '9' ? c - '0' + 1 : c is >= 'A' and <= 'Z' ? c - 'A' + 0x0B : 0);
}
