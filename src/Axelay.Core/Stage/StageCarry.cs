using Axelay.Core.Player;

namespace Axelay.Core.Stage;

/// <summary>What the game carries from one stage into the next (M5 step 9d; the game window's StageSession and
/// <see cref="Flow.GameFlow"/>): the loadout (lost slots restored), clock ($D6), random state ($56), pad word, held buttons and
/// auto-fire counter ($0E70, $0E72, $0E7C), the enemies' tile cycle ($62) and the ship record's fields a spawn keeps (+16, +10,
/// +11, $0322). The screens between the stages count the clock on and may draw random numbers (<see cref="Flow.GameFlow"/>
/// replaces <see cref="Clock"/> and <see cref="Random"/> with its own).</summary>
public sealed record StageCarry(IReadOnlyList<ushort> Loadout, ushort Clock, ushort Random, Pad PadWord, Pad PadHeld, ushort AutoFireCounter,
    int EnemyTileFrame, ushort ShipAnim, byte ExplosionStep, byte ExplosionRound, ushort RecoilTimer)
{
    /// <summary>What a run leaves for the next stage.</summary>
    public static StageCarry From(StageRun run) => new(
        [.. Enumerable.Range(0, WeaponSlots.Count).Select(k => (ushort)(run.Weapons.Slots[k] & 0x7F))], run.Clock, run.Rng.State,
        run.Input.Word, run.Input.Held, run.Input.AutoFireCounter, run.EnemyTileFrame,
        run.Ship.Anim, run.Ship.ExplosionStep, run.Ship.ExplosionRound, run.Ship.RecoilTimer);
}
