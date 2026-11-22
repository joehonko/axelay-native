namespace Axelay.Core.Stage;

/// <summary>
/// The band tilemap of a side-view stage (stage 2): video memory words $3800-$3FFF, 64 x 32 entries in two 32-column screens, which
/// BG1 shows on the mode-2 band's lines (request $12's IRQ switches BG1 to it at line 24) and whose low bytes the boss's mode-7
/// map reads as rows 112-127 (docs/stage2-findings.md section 19). Video memory only: nothing the game logic reads.
/// <list type="bullet">
/// <item>$00:C455 (every scroll pass, after the BG1 fetch) queues RAM tilemap column ((P &gt;&gt; 3) + 36) &amp; 63 (P = $080C at the
/// fetch) for BG1's tilemap at $4800; while $0600 = $A5 ($00:C485) the same column also goes here, rows 3-31 from its rows 3-31 and
/// rows 0-2 from its rows 3-5 (two transfers from the buffer + 6).</item>
/// <item>Type $A3's shaft writes entries here (<see cref="Enemies.EnemySystem.BandTileWrites"/>).</item>
/// <item>Script tile loads $5A and $38 write tile bytes over it (<see cref="TileLoad"/>).</item>
/// <item>Sub-command $13 clears the first screen and draws the HUD into its rows 0-2 (<see cref="ClearForHud"/>; the HUD itself is not
/// kept: no picture shows those words, the band is off in the arena and the mode-7 view never reaches map rows 112-118).</item>
/// </list>
/// </summary>
public sealed class BandTilemap
{
    public const int Address = 0x3800, Columns = 64, Rows = 32, Words = Columns * Rows;

    /// <summary>The scroll pass's column ahead of the screen ($00:C455: ($B0 &gt;&gt; 3) + $24).</summary>
    public const int ColumnAhead = 36;

    /// <summary>The section mode ($0600) under which the stream copies BG1's columns here.</summary>
    public const int CopyingSection = 0xA5;

    private ushort[] _entries = new ushort[Words];

    /// <summary>Changes with every write, so a renderer can skip uploading an unchanged map.</summary>
    public int Version { get; private set; }

    /// <summary>The entry at word <paramref name="word"/> - $3800 (screen 0 columns 0-31, then screen 1).</summary>
    public ushort this[int word] => _entries[word & (Words - 1)];

    /// <summary>A copy of the 2,048 words.</summary>
    public ushort[] Snapshot() => (ushort[])_entries.Clone();

    /// <summary>The entry at tilemap column (0-63) and row (0-31).</summary>
    public ushort EntryAt(int column, int row) => _entries[WordOf(column, row)];

    public static int WordOf(int column, int row) => (column & 32) << 5 | (row & 31) << 5 | column & 31;

    /// <summary>A write to VRAM word <paramref name="address"/> (one of $3800-$3FFF; others are ignored).</summary>
    public void Write(int address, ushort entry)
    {
        if (address is < Address or >= Address + Words) return;
        (_entries[address - Address], _stale[address - Address]) = (entry, false);
        Version++;
    }

    /// <summary>$00:C485: the scroll pass's column (from the stage position at the fetch) out of BG1's RAM tilemap.</summary>
    public void CopyColumn(int fetchPosition, SideViewGround ground)
    {
        int column = (fetchPosition >> 3) + ColumnAhead & 63;
        for (int row = 0; row < Rows; row++) (_entries[WordOf(column, row)], _stale[WordOf(column, row)]) = (ground.EntryAt(column, row < 3 ? row + 3 : row), false);
        Version++;
    }

    /// <summary>The script's tile loads (sub-command 8, table $04:A863) whose transfer reaches these words: $5A ($0D:EDEC, $2000
    /// bytes to word $3000) and $38 ($07:AAE1, 171 tiles to word $3000), both at positions 3,712/3,776 (DMA from frame 24,512 in the
    /// stage capture). The port keeps no tile bytes here: the words read 0 and stay <see cref="IsStale"/> until the stream copies
    /// their column again; no picture shows them (the band is off until then).</summary>
    public static readonly IReadOnlyList<(int Argument, int First, int End)> TileLoadsOver = [(0x5A, 0x3000, 0x4000), (0x38, 0x3000, 0x3AB0)];

    private readonly bool[] _stale = new bool[Words];

    /// <summary>Holds tile bytes of a load (<see cref="TileLoadsOver"/>), not tilemap entries.</summary>
    public bool IsStale(int word) => _stale[word & (Words - 1)];

    /// <summary>A script tile load (its argument): the words it reaches become stale.</summary>
    public void TileLoad(int argument)
    {
        foreach (var (load, first, end) in TileLoadsOver)
            if (load == argument)
                for (int a = Math.Max(first, Address); a < Math.Min(end, Address + Words); a++) (_entries[a - Address], _stale[a - Address]) = (0, true);
        Version++;
    }

    /// <summary>The HUD's move (sub-command $13, $00:DAD3): the first screen (words $3800-$3BFF) cleared from $7F:8000 (cleared by
    /// $15) before the HUD is drawn into its rows 0-2 (DMA at 31,641-31,642, the HUD at 31,657 in the stage capture).</summary>
    public void ClearForHud()
    {
        Array.Clear(_entries, 0, 0x400);
        Array.Clear(_stale, 0, 0x400);
        Version++;
    }

    /// <summary>Replaces all 2,048 words (a replay starting from a capture's video memory).</summary>
    public void Load(ReadOnlySpan<ushort> words)
    {
        _entries = words[..Words].ToArray();
        Array.Clear(_stale);
        Version++;
    }
}
