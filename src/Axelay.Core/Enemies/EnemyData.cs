namespace Axelay.Core.Enemies;

/// <summary>An enemy kind ($01:EE8B): hitbox half sizes, hit points before the difficulty scaling, placement mode.</summary>
public readonly record struct EnemyKind(int HalfWidth, int HalfHeight, int HitPoints, int Placement);

/// <summary>What an object type leaves when it dies ($04:B3AE): score (BCD), death sound entry, explosion byte.</summary>
public readonly record struct EnemyDeath(int Score, int Sound, int Explosion);

/// <summary>The enemy tables the host passes from the pack (enemies.json; the Core knows no packs).</summary>
public sealed record EnemyData(IReadOnlyList<EnemyKind> Kinds, int FirstType, IReadOnlyList<EnemyDeath> Deaths,
    IReadOnlyList<int> DeathSounds, IReadOnlyList<int> Angles, IReadOnlyDictionary<string, IReadOnlyList<int>>? Tables = null)
{
    /// <summary>A small table the enemy code reads (enemies.json `tables`, by name).</summary>
    public IReadOnlyList<int> Table(string name) =>
        Tables != null && Tables.TryGetValue(name, out var t) ? t : throw new KeyNotFoundException($"enemy table '{name}' is not in the pack");

    public EnemyDeath DeathOf(int type) => Deaths[type - FirstType];
}
