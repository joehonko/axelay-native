namespace Axelay.Core.Stage;

/// <summary>
/// Stage 4's BG1 tilemap as the picture shows it (64 x 64 entries, four 32 x 32 screens): the columns the scroll's fetch writes and the walls
/// shots break (<see cref="SideViewGround.Changes"/>) copied from the RAM tilemap, and the words enemy code writes into video memory only
/// (<see cref="Enemies.EnemySystem.PictureWrites"/>: type $58's machines and the boss's body), which last until the fetch passes their column
/// again (docs/stage4-findings.md sections 12 and 14). Cells are by (row x 64 + column), as <see cref="SideViewGround"/>.
/// </summary>
public sealed class Bg1VideoMemory
{
    public const int Size = 64;

    private readonly ushort[] _entries = new ushort[Size * Size];
    private ushort[]? _shown;
    private bool _changed = true;

    public ushort EntryAt(int column, int row) => _entries[(row & 63) * Size + (column & 63)];

    /// <summary>Copies what changed in the RAM tilemap since the last call.</summary>
    public void Copy(SideViewGround ground)
    {
        if (ground.Changes is not { Count: > 0 } changes) return;
        foreach (var (column, row) in changes) _entries[row * Size + column] = ground.EntryAt(column, row);
        changes.Clear();
        _changed = true;
    }

    /// <summary>A write to video memory word <paramref name="word"/> (bits 0-4 the column in its screen, 5-9 the row, 10 the right screens,
    /// 11 the lower screens).</summary>
    public void Write(int word, ushort entry)
    {
        _entries[((word >> 5 & 31) + (word >> 11 & 1) * 32) * Size + (word & 31) + (word >> 10 & 1) * 32] = entry;
        _changed = true;
    }

    /// <summary>The entries now: a new array only when they changed (the views of earlier steps keep theirs).</summary>
    public ushort[] Snapshot()
    {
        if (_changed || _shown == null) (_shown, _changed) = ([.. _entries], false);
        return _shown;
    }
}
