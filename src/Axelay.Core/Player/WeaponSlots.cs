namespace Axelay.Core.Player;

/// <summary>
/// The five weapon slots ($7E:0330-$0339, one word each; docs/ship-findings.md section 6): a weapon id per slot, 0 = empty,
/// bit $80 = lost (destroyed by a hit; the slot then fires as weapon 0 until the ship respawns).
/// </summary>
public sealed class WeaponSlots
{
    public const int Count = 5;
    public const ushort LostBit = 0x80;

    /// <summary>Stage 1's loadout in the save state the captures start from (weapon ids 2, 3, 7). Chosen on a menu before the stage.</summary>
    public static readonly IReadOnlyList<ushort> Stage1Loadout = [2, 3, 7, 0, 0];

    private readonly ushort[] _slots = new ushort[Count];

    public WeaponSlots(IReadOnlyList<ushort>? loadout = null)
    {
        var l = loadout ?? Stage1Loadout;
        for (int i = 0; i < Count; i++) _slots[i] = l[i];
    }

    public ushort this[int slot] => _slots[slot];

    public bool IsLost(int slot) => (_slots[slot] & LostBit) != 0;

    /// <summary>A hit destroyed the weapon in <paramref name="slot"/> ($00:C2C6).</summary>
    public void Lose(int slot) => _slots[slot] |= LostBit;

    /// <summary>The ship respawned: every lost weapon is back ($00:BA65).</summary>
    public void RestoreAll()
    {
        for (int i = 0; i < Count; i++) _slots[i] &= unchecked((ushort)~LostBit);
    }
}
