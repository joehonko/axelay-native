namespace Axelay.Core.Stage;

/// <summary>
/// The rank ($0374, $02:B7F0, last of the per-step list; docs/enemy-findings.md section 4): how hard the enemies play, 0-255.
/// For 256 steps after each spawn of the ship ($0376 = $100, set by $00:BA07) it counts that timer down and the rank is 0;
/// otherwise it is the sum of 5 x the weapons not lost (as the code reads them: slots 0 and 1, plus 1), the stage position's high byte & $FC, 8 x (lives - 1),
/// 4 x the stage index, 8 x the rapid-fire setting ($1E38), 48 x the difficulty setting ($1E3A) and ($D6 high byte & $0C),
/// capped at 255 (a negative sum, with no lives left, counts as large).
/// </summary>
public sealed class Rank
{
    public const int GracePeriod = 0x100;

    /// <summary>$0374.</summary>
    public int Value { get; private set; }

    /// <summary>$0376: steps left with rank 0; negative ($FFFF, set by $05:CE57) keeps the rank at 255.</summary>
    public int Timer { get; set; }

    public void Step(Player.WeaponSlots slots, ushort stagePosition, int lives, int stageIndex, int rapidFire, int difficulty, ushort clock)
    {
        if (Timer != 0)
        {
            if (Timer < 0) { Value = 0xFF; return; }
            Timer--;
            Value = 0;
            return;
        }
        // meant as "weapons in slots 0-2 not lost", but the code reads the words at $0330, $0331 and $0332: slot 0, the high
        // byte of slot 0 (always 0: counts as kept) and slot 1. Slot 2 is never looked at.
        int kept = (slots.IsLost(0) ? 0 : 1) + 1 + (slots.IsLost(1) ? 0 : 1);
        int sum = 5 * kept + (stagePosition >> 8 & 0xFC) + 8 * (lives - 1) + 4 * stageIndex + 8 * rapidFire + 48 * difficulty
                  + (clock >> 8 & 0x0C);
        Value = (ushort)sum >= 0x100 ? 0xFF : sum;
    }
}
