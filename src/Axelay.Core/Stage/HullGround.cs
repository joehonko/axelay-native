using Axelay.Core.Objects;

namespace Axelay.Core.Stage;

/// <summary>
/// Stage 6's opening ($0600 = $95, docs/stage6-findings.md section 13): the two hulls are BG1 and BG2, drawn at the heights $0602 and
/// $0604, so the ground checks read both layers' RAM tilemaps ($7E:4000 and $7E:6000, 64 x 64 entries, written by the scroll's fetches)
/// with those heights instead of the scenery offsets $B8/$B9, and the ground table $7E:FC00.
/// <list type="bullet">
/// <item><see cref="FlagAt"/>: the shots ($02:9971, hit byte $FF on BG1, $FE on BG2) and the ship ($00:E57D, hit 2): tile column
/// (X high x 2 + the layer's scroll) / 8, row (Y high + the height) / 8, any non-zero byte of the table (entry 0 too);</item>
/// <item><see cref="Holds"/>: enemy shots ($04:B7B6): Y as the nine-bit height halved, rows only up to 24 (2-pixel units below $60),
/// entry 0 is no ground, bit 0 of the table's byte.</item>
/// </list>
/// </summary>
public sealed class HullGround(IGroundTiles bg1, IGroundTiles bg2, IReadOnlyList<byte> table,
    Func<ushort> bg1Scroll, Func<ushort> bg1Height, Func<ushort> bg2Scroll, Func<ushort> bg2Height)
{
    /// <summary>Tile columns between BG2's fetch's map column 0 and the pack's <c>bg2</c> layer: the fetch ($00:EB34 -> $00:F893 -> $00:F76D)
    /// reads BG1's map with $082C = $0D80, 13.5 pages of 8 x 16 metatiles further on ($7E:8D80), the layer starts at $7E:8F80: 16 metatile columns later.</summary>
    public const int Bg2LayerOffsetInTiles = 64;

    /// <summary>BG2's map as its fetch reads it, from the pack's <c>bg2</c> layer (<paramref name="layerEntry"/>) and its metatile 0
    /// (<paramref name="blankEntry"/>: the first 16 columns, which the layer does not hold, are metatile 0 there: Verified at frame 98,725).</summary>
    public static Func<int, int, ushort> Bg2Map(Func<int, int, int> layerEntry, Func<int, int, int> blankEntry) =>
        (x, y) => (ushort)(x >= Bg2LayerOffsetInTiles ? layerEntry(x - Bg2LayerOffsetInTiles, y) : blankEntry(x, y));

    /// <summary>The table byte under (X high byte, Y high byte) on BG1's hull, else on BG2's: (byte, layer 1 or 2), (0, 0) for none.</summary>
    public (int Flag, int Layer) FlagAt(int xHigh, int yHigh)
    {
        int flag = Flag(bg1, xHigh, yHigh, bg1Scroll(), bg1Height());
        if (flag != 0) return (flag, 1);
        flag = Flag(bg2, xHigh, yHigh, bg2Scroll(), bg2Height());
        return flag != 0 ? (flag, 2) : (0, 0);
    }

    private int Flag(IGroundTiles map, int xHigh, int yHigh, ushort scroll, ushort height)
    {
        int column = ((xHigh * 2 + scroll) & 0xFFFF) >> 3 & 63;
        int row = ((yHigh + height) & 0xFFFF) >> 3 & 63;
        return table[map.EntryAt(column, row) & 0x3FF];
    }

    /// <summary>$04:B7B6: is the record over a hull's ground (bit 0 of the table byte; BG1 first, then BG2)?</summary>
    public bool Holds(ObjectRecord r)
    {
        int half = ((r.E & 1) << 7 | r.Y >> 9) & 0xFF;   // $91: the nine-bit height halved, high byte
        return Bit0(bg1, r, half, bg1Scroll(), bg1Height()) || Bit0(bg2, r, half, bg2Scroll(), bg2Height());
    }

    // $04:B7EB
    private bool Bit0(IGroundTiles map, ObjectRecord r, int half, ushort scroll, ushort height)
    {
        int y = ((height >> 1) + half) & 0xFF;
        if (y >= 0x60) return false;
        int column = (((scroll >> 1) + (r.X >> 8)) & 0xFC) >> 2;
        int entry = map.EntryAt(column, y >> 2) & 0x3FF;
        return entry != 0 && (table[entry] & 1) != 0;
    }
}
