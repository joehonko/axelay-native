using Axelay.Assets.Pack;
using Axelay.Core.Flow;
using Axelay.Core.Objects;

namespace Axelay.Game;

/// <summary>The pack's screens/weapon/selection.json as the logic's <see cref="WeaponSelectTables"/>.</summary>
public static class WeaponSelectData
{
    public static WeaponSelectTables Tables(WeaponSelectionFile f) => new(
        [.. f.Options.Select(stage => (IReadOnlyList<IReadOnlyList<int>>)[.. stage.Select(slot => (IReadOnlyList<int>)slot)])],
        [.. f.Glow.Select(g => (IReadOnlyList<int>)g)], f.SlotColours, f.FirstSlotColour, Pieces(f.Frame), Pieces(f.Ring));

    public static IReadOnlyList<SpritePiece> Pieces(List<int[]> pieces) => [.. pieces.Select(p => new SpritePiece((sbyte)p[0], (sbyte)p[1], (ushort)p[2]))];
}

/// <summary>The pack's screens/continue/countdown.json as the logic's <see cref="ContinueTables"/>.</summary>
public static class ContinueData
{
    public static ContinueTables Tables(ContinueCountdownFile f) => new(
        [.. f.RingRows.Select(r => (IReadOnlyList<int>)r)], [.. f.Sparks.Select(s => (s[0], s[1], s[2], s[3]))],
        [.. f.SparkFrames.Select(WeaponSelectData.Pieces)]);
}
